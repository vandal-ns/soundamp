  // Match the personal stream card only. Other play buttons on the home page
  // belong to albums, radio or individual tracks.
  const waveName=/^(?:мой поток|моя волна|сила звука|ваш персональный поток музыки)$/i;
  const waveTag=/personal[-_ ]?(?:wave|stream|flow)|my[-_ ]?(?:wave|stream|flow)|sila[-_ ]?zvuka|сила звука|мой поток|моя волна/i;
  function waveControl(){
    const scope=document.querySelector('main,[role=main]')||document.body;
    if(!scope)return null;
    const button='button,[role=button],[data-testid*="play" i],[class*="PlayButton"]';
    const excluded='footer,nav,[class*="queue" i],[class*="player_" i],[aria-hidden=true]';
    const candidates=[...scope.querySelectorAll('h1,h2,h3,h4,h5,p,span,div,button,[role=button],[aria-label],[data-testid]')];
    const markers=candidates.filter(n=>
      (n.childElementCount<4 && n.textContent.length<65 && waveName.test(clean(n.textContent))) ||
      waveTag.test(tag(n))).filter(n=>visible(n) && !n.closest(excluded));
    for(const mark of markers){
      for(let node=mark,depth=0;node && node!==scope && depth<6;node=node.parentElement,depth++){
        if(node.querySelector(trackLinks+',a[href*="/playlist/"]'))break;
        const buttons=(node.matches(button)?[node]:[...node.querySelectorAll(button)])
          .filter(b=>visible(b) && !b.closest(excluded) && !b.matches(':disabled,[aria-disabled=true]') &&
            !/настро|поделить|добавить|сохранить|подпис|настроение|избранное|лайк|settings|change|shuffle|likebutton/i.test(describe(b)));
        const play=buttons.find(b=>/playbutton|play[_ -]|(?:^|\W)play(?:\W|$)|слушать|включить|запустить|воспроизвести|пауза|pause|▶/i.test(describe(b)));
        if(play)return play;
        if(buttons.length===1 && (buttons[0].contains(mark) || waveTag.test(tag(buttons[0])) ||
            (buttons[0].querySelector('svg') && !clean(buttons[0].textContent))))return buttons[0];
        if(node.matches('[onclick]') || (getComputedStyle(node).cursor==='pointer' && buttons.length===0 &&
            node.querySelector('svg') && node.textContent.length<200))return node;
      }
    }
    return null;
  }
  let waveAttempt=null;
  function flowLog(stage){
    window.chrome.webview.postMessage('flow:'+stage);
  }
  function leaveWave(){
    waveAttempt=null;
    setSiteAudio(false);
  }
  function siteStep(cmd){
    const handler=actions.get(cmd);
    if(handler){
      try{Promise.resolve(handler({action:cmd})).catch(()=>flowLog('step-error'));return true;}
      catch{return false;}
    }
    const b=buttons()[cmd] || [...(player()?.querySelectorAll('button,[role=button]') || [])]
      .find(b=>labels[cmd].test(describe(b).trim()));
    if(!b || b.matches(':disabled,[aria-disabled=true]'))return false;
    b.click();
    return true;
  }
  function waveError(){
    for(const button of document.querySelectorAll('button,[role=button]')){
      if(!/^открыть ещ[её] раз$/i.test(clean(button.textContent)) || !visible(button))continue;
      for(let n=button.parentElement;n && n!==document.body;n=n.parentElement){
        if(n.textContent.length>400)break;
        if(/не удалось запустить поток/i.test(n.textContent))return button;
      }
    }
    return null;
  }
  function beginWave(request){
    flowLog('start');
    setSiteAudio(true);
    waveAttempt={request,start:Date.now(),retried:0,done:false};
    if(request===null)selectedSource='wave';
  }
  function checkWave(){
    const w=waveAttempt;
    if(!w || w.done)return w?.result || 'wait';
    const finish=result=>{
      w.done=true;w.result=result;
      if(w.request===null)selectedSource=result==='playing'?'wave-playing':'wave-error';
      return result;
    };
    if(isPlaying())return finish('playing');
    const now=Date.now(),retry=waveError();
    if(retry && !w.retried && !retry.matches(':disabled,[aria-disabled=true]')){
      w.retried=now;
      retry.click();
      return 'wait';
    }
    if(retry && w.retried && now-w.retried>1800)return finish('failed');
    return now-w.start>11000?finish('failed'):'wait';
  }
  function startWave(request){
    if(location.hostname==='zvuk.com' && location.pathname!=='/')return 'home';
    if(waveAttempt?.request===request)return checkWave();
    const b=waveError() || waveControl();
    if(!b)return 'wait';
    if(/пауза|pause/i.test(describe(b)) && isPlaying()){
      if(!siteAudio)return 'wait';
      waveAttempt={request,done:true,result:'playing'};
      return 'playing';
    }
    beginWave(request);
    if(b===waveError())waveAttempt.retried=Date.now();
    b.click();
    return 'starting';
  }
  // Manual playback on the home page does not go through StartWave().
  window.addEventListener('click',e=>{
    const b=e.target.closest('button,[role=button],[data-testid*="play" i],[class*="PlayButton"]');
    if(b && !b.matches(':disabled,[aria-disabled=true]') && /^перезапустить поток$/i.test(clean(b.textContent))){
      if(!e.isTrusted && waveAttempt && !waveAttempt.done && waveAttempt.request!==null)return;
      flowLog('restart');
      beginWave(null);
      return;
    }
    if(!e.isTrusted)return;
    if(location.pathname!=='/' && !waveAttempt && location.href!=='about:blank')return;
    if(e.target.closest('footer,nav,[class*="queue" i]') || player()?.contains(e.target))return;
    const card=waveControl(),retry=waveError();
    const trigger=retry?.contains(e.target)?retry:card?.contains(e.target)?card:null;
    if(!trigger || (/пауза|pause/i.test(describe(trigger)) && isPlaying()))return;
    beginWave(null);
    if(trigger===retry)waveAttempt.retried=Date.now();
  },true);
