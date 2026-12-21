(() => {
  if (location.origin !== 'https://zvuk.com' && location.origin !== 'https://www.zvuk.com' && !/*FIXTURE*/false) return;
  const session=navigator.mediaSession;
  const actions=new Map();
  if (session) {
    const set=session.setActionHandler.bind(session);
    session.setActionHandler=(name,fn)=>{set(name,fn); if(fn) actions.set(name,fn); else actions.delete(name)};
  }
  let active,volume=null,notice=false;
  document.addEventListener('play',e=>{
    if (!(e.target instanceof HTMLMediaElement)) return;
    active=e.target;
    if (volume!==null) active.volume=volume;
  },true);
  // Only watch media elements. Do not fetch a stream or override its source.
  const nativePlay=HTMLMediaElement.prototype.play;
  HTMLMediaElement.prototype.play=function(...args) {
    active=this;
    if(volume!==null) active.volume=volume;
    return nativePlay.apply(this,args);
  };
  const labels={toggle:/пауза|играть|воспроизвести|play.?pause/i,nexttrack:/следующ|next/i,previoustrack:/предыдущ|previous/i,
    shuffle:/shuffle|перемеш|случайном/i,repeat:/repeat|повтор/i};
  function button(key) {
    const root=document.querySelector('footer,[data-testid*="player" i],[class*="playerbar" i],[class*="player-bar" i]');
    if (!root) return;
    return [...root.querySelectorAll('button,[role=button]')].find(b=>labels[key]?.test(
      [b.title,b.getAttribute('aria-label'),b.getAttribute('data-testid'),b.className].join(' ')));
  }
  const enabled=key=>button(key)?.getAttribute('aria-pressed')==='true';
  window.__soundAmp=(key,value)=>{
    const el=active||document.querySelector('audio,video');
    const playing=el?!el.paused:session?.playbackState==='playing';
    if(key==='state'){
      const m=session?.metadata;
      const state=JSON.stringify({title:m?.title||'',artist:m?.artist||'',playing,
        position:el?.currentTime||0,duration:Number.isFinite(el?.duration)?el.duration:0,
        shuffle:enabled('shuffle'),repeat:enabled('repeat'),notice});
      notice=false;
      return state;
    }
    if(key==='volume') {volume=value;if(el)el.volume=value;return;}
    if(key==='seek' && el && Number.isFinite(el.duration)){el.currentTime=el.duration*value;return;}
    const action=key==='toggle'?(playing?'pause':'play'):key;
    if(actions.has(action)){actions.get(action)({action});return;}
    const b=button(key);
    if(b && !b.disabled){b.click();return;}
    if(key==='toggle' && el){if(playing)el.pause();else el.play().catch(()=>notice=true);return;}
    notice=true;
  };
})();
