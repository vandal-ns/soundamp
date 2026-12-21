  // Shared browser EQ. Process only sources already loaded with access to samples.
  // Never set crossOrigin, replace src, fetch a probe, seek, mute or call play.
  const browserEq=(()=>{
    const frequencies=[31.25,62.5,125,250,500,1000,2000,4000,8000,16000];
    const sources=new WeakMap();
    let context,rack,levels=null,lastStatus='',revision=0;
    function status(value){
      if(value===lastStatus)return;
      lastStatus=value;
      if(value)flowLog('eq-'+value);
    }
    function tune(){
      if(!rack)return;
      const now=context.currentTime;
      const change=(param,target)=>param.setTargetAtTime(target,now,.012);
      change(rack.pre.gain,levels?Math.pow(10,levels[0]/20):1);
      rack.bands.forEach((b,i)=>change(b.gain,levels?levels[i+1]:0));
    }
    function createRack(){
      const pre=context.createGain();
      let tail=pre;
      const bands=frequencies.map(frequency=>{
        const band=context.createBiquadFilter();
        band.type='peaking';
        band.frequency.value=Math.min(frequency,context.sampleRate*.48);
        band.Q.value=Math.SQRT2;
        tail.connect(band);
        tail=band;
        return band;
      });
      tail.connect(context.destination);
      /*TEST_METER*/
      rack={pre,bands};
      tune();
    }
    async function attach(el){
      const n=++revision;
      if(!siteAudio || !levels || !el || el.paused || el.readyState<2)return;
      const url=el.currentSrc;
      // A MediaElementAudioSourceNode cannot be detached on the next song.
      // Only bind reusable elements where the page opted into CORS itself.
      if(!url || el.mediaKeys || el.srcObject || el.crossOrigin===null){
        status('bypass');return;
      }
      try{
        if(!context)context=new AudioContext();
        if(context.state!=='running'){
          await Promise.race([context.resume(),new Promise(resolve=>setTimeout(resolve,1000))]);
        }
        if(n!==revision || !siteAudio || !levels || el!==active || el.paused ||
            el.currentSrc!==url)return;
        if(context.state!=='running' || el.mediaKeys || el.crossOrigin===null){
          status('bypass');return;
        }
        if(!rack)createRack();
        if(!sources.has(el)){
          const source=context.createMediaElementSource(el);
          try{source.connect(rack.pre);}
          catch(err){source.connect(context.destination);throw err;}
          sources.set(el,source);
        }
        status('on');
      }catch{if(n===revision)status('bypass');}
    }
    function set(value){
      levels=value;
      ++revision;
      tune();
      if(!levels){status('');return;}
      attach(active);
    }
    window.chrome.webview.addEventListener('message',e=>{
      if(!siteAudio || !e.data?.soundAmpEq)return;
      set(e.data.levels);
    });
    return {attach,reset:()=>set(null)};
  })();
