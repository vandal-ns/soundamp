(() => {
  'use strict';
  if (window !== top || !(location.origin === 'https://music.yandex.ru' ||
      (/*TEST*/false && location.href === 'about:blank'))) return;

  // Keep the site's handlers intact. Use the same actions as OS media keys,
  // falling back to labelled controls inside the player, never to a search result.
  const session=navigator.mediaSession, actions=new Map();
  let timeline=null, active=null, requested=/*VOLUME*/null, restored=null;
  const siteAudio=true, watched=new WeakSet();
  function flowLog(stage){window.chrome.webview.postMessage('flow:'+stage);}
  // BROWSER_EQ
  if (session) {
    const register=session.setActionHandler.bind(session);
    session.setActionHandler=(name,handler)=>{
      register(name,handler);
      if (handler) actions.set(name,handler); else actions.delete(name);
    };
    if (session.setPositionState) {
      const set=session.setPositionState.bind(session);
      session.setPositionState=state=>{
        set(state);
        timeline=state && Number.isFinite(state.duration) ?
          {position:state.position||0,duration:state.duration,rate:state.playbackRate||1,at:performance.now()} : null;
      };
    }
  }
  const clean=text=>String(text||'').replace(/\s+/g,' ').trim().slice(0,480);
  const label=b=>clean(b.getAttribute('aria-label')||b.title||b.textContent);
  const visible=b=>b.getClientRects().length && !b.closest('[aria-hidden=true]') && getComputedStyle(b).visibility!=='hidden';
  const root=()=>[...document.querySelectorAll(
    '[aria-label="Плеер"],[aria-label="плеер"],[aria-label="Player" i],[data-test-id="PLAYERBAR" i],[class*="PlayerBar_root"],[class*="PlayerBarDesktop_root"],[class*="PlayerBarMobile_root"],[class*="FullscreenPlayer_root"]'
  )].find(r=>visible(r) && r.querySelector('button,[role=button]'));
  const patterns={
    Play:/^(воспроизвести|включить музыку|играть|продолжить|play|resume)(\b| |$)/i,
    Pause:/^(пауза|приостановить|поставить на паузу|pause)( |$)/i,
    Next:/^(следующ|вперёд|next)/i, Previous:/^(предыдущ|назад|previous)/i,
    Shuffle:/перемеш|случайном порядке|шаффл|shuffle/i, Repeat:/повтор|repeat/i,
    Like:/^(нравится|мне нравится|добавить в (избранное|понравившиеся)|убрать из (избранного|понравившихся)|like|unlike)([., ]|$)/i,
    Dislike:/^(не нравится|мне не нравится|больше не рекомендовать|dislike)([., ]|$)/i,
    Queue:/очередь воспроизведения|^очередь$|play queue|^queue$/i
  };
  function controls(r){
    const buttons={};
    if (!r) return buttons;
    for (const b of r.querySelectorAll('button,[role=button]')){
      if (!visible(b)) continue;
      const name=label(b);
      for (const key of Object.keys(patterns)) {
        if (!buttons[key] && patterns[key].test(name)) buttons[key]=b;
      }
    }
    return buttons;
  }
  function click(b){
    if (!b || b.disabled || b.getAttribute('aria-disabled')==='true')return false;
    b.click();return true;
  }
  function mode(b){
    if (!b)return -1;
    const value=b.getAttribute('aria-pressed')??b.getAttribute('aria-checked');
    if (value==='true')return 1;
    if (value==='false')return 0;
    if (/убрать из|^unlike|выключить|отключить/i.test(label(b)))return 1;
    return -1;
  }
  function setVolume(el,value){
    if(!el)return false;
    el.volume=value;
    restored=el;
    return true;
  }
  function observe(el){
    if (el instanceof HTMLMediaElement && el.tagName==='AUDIO') {
      active=el;
      if (el!==restored && requested!=null)setVolume(el,requested);
    }
  }
  function onPlaying(event){
    observe(event.target);
    if(event.target===active)browserEq.attach(active);
  }
  document.addEventListener('playing',onPlaying,true);
  // Audio elements created with new Audio() may never be attached to the DOM.
  const play=HTMLMediaElement.prototype.play;
  HTMLMediaElement.prototype.play=function(...args){
    const result=play.apply(this,args);
    if(this.tagName==='AUDIO'){
      observe(this);
      if(!watched.has(this)){
        watched.add(this);
        this.addEventListener('playing',e=>{if(!this.isConnected)onPlaying(e);});
      }
    }
    return result;
  };
  function media(){
    if (active && !active.paused && !active.ended)return active;
    const attached=[...document.querySelectorAll('audio')];
    return attached.find(a=>!a.paused && !a.ended)||active||attached[0];
  }
  const clamp=x=>Math.min(1,Math.max(0,x));
  function status(r,b,el){
    const meta=session?.metadata, link=r?.querySelector('a[href*="/track/"]');
    const title=clean(meta?.title||link?.textContent||r?.querySelector('[class*="Meta_title"]')?.textContent);
    const artist=clean(meta?.artist||[...r?.querySelectorAll('a[href*="/artist/"]')||[]].map(a=>clean(a.textContent)).join(', '));
    const playing=session?.playbackState==='playing' || (session?.playbackState!=='paused' && (el?!el.paused&&!el.ended:!!b.Pause));
    const timed=el && Number.isFinite(el.duration) && el.duration>0;
    const duration=timed?el.duration:timeline?.duration||0;
    const pos=timed?el.currentTime:timeline?timeline.position+(playing?(performance.now()-timeline.at)*timeline.rate/1000:0):0;
    const trackId=link?.getAttribute('href')?.match(/\/track\/([^/?#]+)/)?.[1]||r?.querySelector('[data-track-id]')?.dataset.trackId||
      selectedId(title,artist)||[artist,title].filter(Boolean).join(' — ');
    return {title,artist,trackId,playing,pos:Math.max(0,Math.min(duration,pos)),duration,
      volume:el?(el.muted?0:el.volume):requested??1,like:mode(b.Like),dislike:mode(b.Dislike),
      shuffle:mode(b.Shuffle),repeat:mode(b.Repeat)};
  }
  function invoke(action,extra){
    const handler=actions.get(action);
    if(!handler)return false;
    try{Promise.resolve(handler({action,...extra})).catch(()=>{});return true;}catch{return false;}
  }
  // LIBRARY
  window.soundAmpYandex=(cmd,value)=>{
    const el=media();
    if (cmd==='RestoreVolume'||cmd==='Volume') {
      requested=clamp(value);
      if(cmd==='Volume' && el && requested>0 && el.muted)el.muted=false;
      return setVolume(el,requested)||cmd==='RestoreVolume';
    }
    const r=root(),b=controls(r);
    const state=status(r,b,el);
    if (cmd==='state'){
      state.regionBlocked=!r && /(?:not available|unavailable) in your (region|country)|недоступна? в ваш(ем регионе|ей стране)/i
        .test((document.querySelector('h1,[role=heading]')?.textContent||document.body?.textContent||'').slice(0,512).replace(/\s+/g,' '));
      state.lyricRevision=documents.get(state.trackId)?.revision||0;
      return state;
    }
    if (cmd==='library')return libraryAction(value,state,r);
    if (cmd==='Collection') {
      const link=[...document.querySelectorAll('a[href]')].find(a=>
        a.origin==='https://music.yandex.ru' && /^\/collection(?:\/|$)/.test(a.pathname) && visible(a));
      if(link)return click(link);
      return false;
    }
    if (cmd==='Wave'){
      const wave=[...document.querySelectorAll('main button,main [role=button]')].find(x=>
        visible(x) && /^(включить |слушать |запустить )?мо(я|ю) волн(а|у)$/i.test(label(x)));
      return click(wave);
    }
    if (cmd==='Toggle')cmd=state.playing?'Pause':'Play';
    if (cmd==='Seek'){
      if(!state.duration)return false;
      const seekTime=clamp(value)*state.duration;
      if(invoke('seekto',{seekTime,fastSeek:false}))return true;
      if(!el || !Number.isFinite(el.duration))return false;
      try{el.currentTime=seekTime;return true;}catch{return false;}
    }
    const action={Play:'play',Pause:'pause',Next:'nexttrack',Previous:'previoustrack'}[cmd];
    if (action && invoke(action))return true;
    if (click(b[cmd]))return true;
    if (el && cmd==='Pause'){el.pause();return true;}
    if (el && cmd==='Play'){el.play().catch(()=>{});return true;}
    return false;
  };
})();
