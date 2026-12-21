(() => {
  if (window !== top || !(location.hostname === 'zvuk.com' || location.hostname.endsWith('.zvuk.com') || location.href === 'about:blank')) return;
  const actions = new Map(), session = navigator.mediaSession;
  if (session) {
    const register = session.setActionHandler.bind(session);
    session.setActionHandler = (name, fn) => {
      register(name, fn);
      actions.set(name, fn);
    };
  }
  let active;
  // SOUND
  // BROWSER_EQ
  const labels = {
    nexttrack: /следующ|next/i, previoustrack: /предыдущ|previous|prev-track/i,
    play: /воспроизвести|продолжить|^play$/i, pause: /пауза|приостановить|pause/i
  };
  // CONTROLS
  // CATALOG
  // WAVE
  window.soundAmp = (cmd, value) => {
    if(cmd==='catalog')return loadCatalog(value);
    if(cmd==='playingId')return playingId();
    if(cmd==='rowRatings')return rowRatings(value);
    if(cmd==='playFromPage')return playFromPage(value);
    if(cmd==='savedStep')return stepSavedPlaylist(value);
    if(cmd==='wave')return startWave(value);
    if(cmd==='queueSource')return queueSource();
    if (['shuffle','repeat','like','dislike','queue','list','track','hideQueue'].includes(cmd)) return extra(cmd,value);
    const el = media(), direct=!siteAudio && active && stateOf(active).direct;
    if (cmd === 'restoreVolume') return setVolume(el,value,false);
    const playing = !!el && !el.paused;
    if (cmd === 'state') {
      const meta=selectedItem() || session?.metadata;
      const trackId=playingId(), state=extra(cmd);
      if(direct && trackId!==siteTrackId())state.like=state.dislike=-1;
      applyRatings(state,trackId);
      return {
        ...state, trackId, sourceChange:sourceChange(), title: meta?.title || (el && document.title) || '',
        artist: meta?.artist || '', playing:isPlaying(),
        pos: el?.currentTime || 0, duration: Number.isFinite(el?.duration) ? el.duration : 0,
        ...soundState(el)
      };
    }
    if (cmd === 'toggle') cmd = playing ? 'pause' : 'play';
    if (cmd === 'pause' || cmd === 'nexttrack' || cmd === 'previoustrack')cancelSelection();
    if(siteAudio && (cmd==='nexttrack' || cmd==='previoustrack'))return siteStep(cmd);
    if (direct && (cmd==='nexttrack' || cmd==='previoustrack') && stepDirect(direct,cmd==='nexttrack'?1:-1))return true;
    if (cmd === 'volume') return setVolume(el,value,true);
    if (cmd === 'seekto' && el && Number.isFinite(el.duration)) {
      el.currentTime = value * el.duration;
      return true;
    }
    const handler = actions.get(cmd);
    if (handler && cmd !== 'seekto' && !direct) { handler({action:cmd}); return true; }
    if (el && (cmd === 'play' || cmd === 'pause')) {
      if(cmd==='play')el.play().catch(()=>{});else el.pause();
      return true;
    }
    if (!labels[cmd]) return false;
    const button = [...document.querySelectorAll('button,[role=button]')].reverse()
      .find(b => b.offsetWidth && !b.disabled && ['aria-label','title','data-testid'].some(k => labels[cmd].test(b.getAttribute(k) || '')));
    button?.click();
    return !!button;
  };
})();

