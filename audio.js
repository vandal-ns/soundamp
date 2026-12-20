  // A transport adapter only. The site assigns a source and drives its queue
  // as usual. No URL is assigned to the browser's native audio decoder.
  const ap=HTMLAudioElement.prototype;
  const browserProps=Object.getOwnPropertyDescriptors(ap);
  let elements=new WeakMap(),siteAudio=false;
  const nativeGet=Element.prototype.getAttribute;
  let savedVolume=/*VOLUME*/null, sequence=0;
  const docKey=crypto.randomUUID?.() || String(Date.now());
  function event(el,name){el.dispatchEvent(new Event(name));}
  function stateOf(el){
    let st=elements.get(el);
    if(!st){
      st={key:docKey+'/'+(++sequence),url:'',position:0,duration:NaN,paused:true,ended:false,
          playing:false,ready:0,version:0,requests:[],error:null,seeking:false,sent:false};
      elements.set(el,st);
      el.addEventListener('volumechange',()=>{
        if(siteAudio || el!==active || elements.get(el)!==st)return;
        if(!el.muted)savedVolume=el.volume;
        if(st.sent)send(el,'volume');
      });
      if(savedVolume!==null)el.volume=savedVolume;
    }
    return st;
  }
  function send(el,action){
    const st=stateOf(el);
    const msg={soundAmpAudio:action,key:st.key,version:++st.version,
      position:st.position,volume:el.muted?0:el.volume};
    if(action==='play'){
      const selected=!!selection || !!st.direct;
      if(selection && !st.direct){
        st.selected=selection.item;
        selection.key=st.key;
      }
      msg.url=st.direct?.url || (st.url.startsWith('https://')?st.url:'');
      msg.id=playingId();
      // On automatic advance, src can change before the footer track link.
      // Never resolve the previous song just because its ID is still visible.
      msg.checkId=!selected && !!msg.id && st.lastId===msg.id && st.lastUrl!==st.url;
      st.lastId=msg.id;st.lastUrl=st.url;
    }
    window.chrome.webview.postMessage(msg);
  }
  function settle(st,error){
    for(const request of st.requests.splice(0)){
      if(error)request.reject(error);else request.resolve();
    }
  }
  function schedulePlay(el,st){
    const key=st.key;
    const start=()=>{
      if(el!==active || st.key!==key || st.paused || st.sent)return;
      st.sent=true;
      send(el,'play');
    };
    // Let src/load settle first. Some players call play() before assigning
    // the URL. Do not query the catalog for the outgoing song in that gap.
    if(st.url || st.direct)queueMicrotask(start);
    else st.wait=setTimeout(start,600);
  }
  function replaceSource(el,value){
    const old=stateOf(el);
    const resume=el===active && !old.paused && !old.ended;
    clearTimeout(old.wait);
    if(el===active && old.sent)send(el,'release');
    let url='';
    if(value)try{url=new URL(value,document.baseURI).href;}catch{}
    Object.assign(old,{key:docKey+'/'+(++sequence),url,position:0,duration:NaN,paused:!resume,ended:false,
        playing:false,ready:0,version:0,error:null,seeking:false,sent:false,selected:null});
    const key=old.key;
    // Some clients wait for canplay before calling play(). Announce the
    // selected source, but defer opening any stream until an actual play.
    queueMicrotask(()=>{
      if(old.key!==key)return;
      if(!url){event(el,'emptied');return;}
      for(const [name,ready] of [['loadstart',0],['loadedmetadata',1],['loadeddata',2],['canplay',3],['canplaythrough',4]]){
        old.ready=ready;
        event(el,name);
        if(old.key!==key)return;
      }
      if(resume && !old.paused)schedulePlay(el,old);
      if(el.autoplay && old.paused)el.play().catch(()=>{});
    });
  }
  const descriptors={
    src:{get(){return stateOf(this).url;},set(v){replaceSource(this,v);}},
    currentSrc:{get(){return stateOf(this).url;}},
    currentTime:{get(){return stateOf(this).position;},set(value){
      if(!Number.isFinite(+value))return;
      const st=stateOf(this);
      st.position=Math.max(0,Math.min(+value,st.duration||Infinity));
      st.ended=false;
      const key=st.key;
      st.seeking=true;
      if(this===active && st.sent)send(this,'seek');
      else queueMicrotask(()=>{
        if(st.key!==key || !st.seeking)return;
        st.seeking=false;
        event(this,'seeked');
      });
      event(this,'seeking');
    }},
    duration:{get(){return stateOf(this).duration;}},
    paused:{get(){return stateOf(this).paused;}},
    ended:{get(){return stateOf(this).ended;}},
    seeking:{get(){return stateOf(this).seeking;}},
    error:{get(){return stateOf(this).error;}},
    readyState:{get(){return stateOf(this).ready;}},
    networkState:{get(){return stateOf(this).url?1:0;}}
  };
  for(const name of ['buffered','seekable']){
    descriptors[name]={get(){
      const length=stateOf(this).duration;
      return {length:length?1:0,start:()=>0,end:()=>length||0};
    }};
  }
  for(const d of Object.values(descriptors))d.configurable=true;
  Object.defineProperties(ap,descriptors);
  ap.setAttribute=function(k,v){
    if(String(k).toLowerCase()==='src'){replaceSource(this,v);return;}
    return Element.prototype.setAttribute.call(this,k,v);
  };
  ap.removeAttribute=function(k){
    if(String(k).toLowerCase()==='src')replaceSource(this,'');
    return Element.prototype.removeAttribute.call(this,k);
  };
  ap.getAttribute=function(k){
    if(String(k).toLowerCase()==='src' && elements.has(this))return stateOf(this).url||null;
    return nativeGet.call(this,k);
  };
  ap.hasAttribute=function(k){
    if(String(k).toLowerCase()==='src' && elements.has(this))return !!stateOf(this).url;
    return Element.prototype.hasAttribute.call(this,k);
  };
  const OriginalAudio=window.Audio;
  window.Audio=new Proxy(OriginalAudio,{construct(Type,args,target){
    if(siteAudio)return Reflect.construct(Type,args,target);
    const el=Reflect.construct(Type,[],target);
    if(args.length)replaceSource(el,args[0]);
    return el;
  }});
  function discover(el){
    const st=stateOf(el);
    if(!st.url){
      const url=nativeGet.call(el,'src') || el.querySelector('source[src]')?.src;
      if(url)replaceSource(el,url);
    }
    return st;
  }
  ap.load=function(){
    const st=discover(this);
    if(st.url && st.ready && (st.paused || st.playing))replaceSource(this,st.url);
  };
  ap.play=function(){
    if(siteAudio){
      observeSitePlayer(this);
      return HTMLMediaElement.prototype.play.call(this);
    }
    if(this.mediaKeys || this.srcObject)return Promise.reject(new DOMException('Unsupported audio source','NotSupportedError'));
    const st=discover(this);
    if(this===active && st.playing && !st.paused)return Promise.resolve();
    if(active && active!==this){
      const outgoing=stateOf(active);
      if(outgoing.paused)settle(outgoing,new DOMException('Track changed','AbortError'));
      active.pause();
    }
    const previous=active;
    active=this;
    if(previous!==this && savedVolume!==null && this.volume!==savedVolume)this.volume=savedVolume;
    if(st.ended)st.position=0;
    st.ended=false;st.error=null;
    const promise=new Promise((resolve,reject)=>st.requests.push({resolve,reject}));
    if(st.paused){
      st.paused=false;
      if(st.sent)send(this,'play');
      else schedulePlay(this,st);
      event(this,'play');
    }
    return promise;
  };
  ap.pause=function(){
    const st=stateOf(this);
    if(st.paused)return;
    st.paused=true;st.playing=false;
    clearTimeout(st.wait);
    if(this===active && st.sent)send(this,'pause');
    settle(st,new DOMException('Playback paused','AbortError'));
    event(this,'pause');
  };
  window.chrome.webview.addEventListener('message',e=>{
    const msg=e.data,el=active;
    if(siteAudio || !msg?.soundAmpClock || !el)return;
    const st=stateOf(el);
    if(msg.key!==st.key || msg.version!==st.version)return;
    if(msg.error){
      st.error={code:4,message:'SoundAmp could not open this track'};
      st.paused=true;st.playing=false;st.seeking=false;st.sent=false;
      settle(st,new DOMException(st.error.message,'NotSupportedError'));
      event(el,'error');return;
    }
    const changed=st.duration!==msg.duration;
    st.duration=msg.duration;st.position=msg.position;
    st.ready=4;
    if(changed)event(el,'durationchange');
    if(st.seeking){st.seeking=false;event(el,'seeked');}
    if(st.key!==msg.key || st.version!==msg.version)return;
    if(msg.ended){
      st.playing=false;st.ended=true;st.paused=true;
      event(el,'timeupdate');
      if(active!==el || st.key!==msg.key || st.version!==msg.version || !st.ended)return;
      // Exactly one owner advances the queue, even when the site handles ended.
      if(msg.saved && stepSavedPlaylist(msg.saved)!=='missing')return;
      if(el.loop){el.play().catch(()=>{});return;}
      event(el,'ended');return;
    }
    if(selection?.key===st.key && msg.playing)cancelSelection();
    if(msg.playing && !st.paused && !st.playing){
      st.lastId=playingId() || st.lastId;
      st.playing=true;
      settle(st);
      event(el,'playing');
    }
    event(el,'timeupdate');
  });
  // Give the site's recommendation player real src, load, pause, clock,
  // events and play promises. Only observe which detached Audio is playing.
  const localProps=Object.getOwnPropertyDescriptors(ap), localAudioCtor=window.Audio;
  const patched=[...Object.keys(descriptors),'play','pause','load','getAttribute','setAttribute','removeAttribute','hasAttribute'];
  const browserPlayers=new Set();
  function reportSitePlayback(e){
    if(!siteAudio || !browserPlayers.has(this))return;
    if(e.type==='playing'){active=this;browserEq.attach(this);}
    flowLog('media-'+e.type);
  }
  function stopObserving(el){
    browserPlayers.delete(el);
    el.removeEventListener('volumechange',rememberSiteVolume);
    el.removeEventListener('emptied',forgetSitePlayer);
    for(const name of ['playing','ended','error'])el.removeEventListener(name,reportSitePlayback);
  }
  function observeSitePlayer(el){
    if(!siteAudio || !(el instanceof HTMLAudioElement))return;
    if(!browserPlayers.has(el)){
      browserPlayers.add(el);
      if(savedVolume!==null)el.volume=savedVolume;
      el.addEventListener('volumechange',rememberSiteVolume);
      el.addEventListener('emptied',forgetSitePlayer);
      for(const name of ['playing','ended','error'])el.addEventListener(name,reportSitePlayback);
    }
    active=el;
  }
  function rememberSiteVolume(){
    if(siteAudio && this===active && !this.muted)savedVolume=this.volume;
  }
  function forgetSitePlayer(){
    if(!this.paused || this.getAttribute('src'))return;
    stopObserving(this);
    if(active===this)active=null;
  }
  document.addEventListener('play',e=>observeSitePlayer(e.target),true);
  function setSiteAudio(enable){
    if(siteAudio===enable)return;
    cancelSelection();
    pending=null;
    if(enable){
      if(active){
        const st=stateOf(active);
        clearTimeout(st.wait);
        st.sent=false;st.paused=true;st.playing=false;
        settle(st,new DOMException('Track changed','AbortError'));
      }
      flowLog('browser');
    }else{
      browserEq.reset();
      for(const el of browserPlayers){
        stopObserving(el);
        el.pause();
        el.removeAttribute('src');
        el.load();
      }
      flowLog('local');
    }
    active=null;
    elements=new WeakMap();
    siteAudio=enable;
    window.Audio=enable?OriginalAudio:localAudioCtor;
    for(const key of patched){
      const prop=(enable?browserProps:localProps)[key];
      if(prop)Object.defineProperty(ap,key,prop);
      else delete ap[key];
    }
    if(enable){
      const play=ap.play;
      ap.play=function(){observeSitePlayer(this);return play.call(this);};
    }
  }
  function media(){
    return active || document.querySelector('audio');
  }
  function selectedItem(){
    if(siteAudio || !active)return null;
    const st=stateOf(active);
    if(st.direct)return st.direct.item;
    if(st.selected && st.selected.id===siteTrackId())st.selected=null;
    return st.selected;
  }
  function setVolume(el,value,unmute){
    if(!Number.isFinite(value) || value<0 || value>1)return false;
    savedVolume=value;
    if(el){el.volume=value;if(unmute)el.muted=false;}
    return true;
  }
  function soundState(el){
    return {volume:el?.muted?0:(el?.volume ?? savedVolume ?? 1),savedVolume};
  }
