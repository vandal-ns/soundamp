  const trackLinks='a[href*="/track/"],a[href*="/song/"]';
  const trackItems=trackLinks+',[data-track-id]';
  const queueContainers='[class*="queue" i],[id*="queue" i],[data-testid*="queue" i],[aria-label*="очеред" i],aside,[role=dialog],[class*="playlist" i]';
  const playSelectors='button[class*="PlayButton" i],button[class*="play_button" i],[data-testid="play"],[data-qa="play"]';
  let queueClick=0, owned=false, pending=null;
  // Browsing another page does not itself change the playback source.
  let selectedSource='';
  function sourceChange(){
    if(waveAttempt?.request===null && !waveAttempt.done)checkWave();
    if(waveAttempt && Date.now()>=(waveAttempt.scanAt||0)){
      waveAttempt.scanAt=Date.now()+1500;
      const error=!!waveError();
      if(error && !waveAttempt.errorVisible)flowLog('web-error');
      waveAttempt.errorVisible=error;
    }
    const change=selectedSource;
    selectedSource='';
    return change;
  }
  const playlistNumber=a=>a?.getAttribute('href')?.match(/\/playlist\/(\d+)(?:[/?#]|$)/)?.[1]||'';
  function queueSource(){
    const link='a[href*="/playlist/"]';
    const root=queueRoot();
    const explicit=playlistNumber(root?.querySelector(link)) || playlistNumber(player()?.querySelector(link));
    if(explicit)return explicit;
    // A playlist page on its own is not evidence that the current queue came from it.
    const page=location.pathname.match(/^\/playlist\/(\d+)\/?$/)?.[1];
    if(!page || !root)return '';
    const pageTracks=new Set([...document.querySelectorAll(trackLinks)]
      .filter(n=>!root.contains(n) && !player()?.contains(n)).map(linkId));
    const sample=entries().slice(0,5);
    return sample.length>=2 && sample.every(t=>pageTracks.has(t.id))?page:'';
  }
  document.addEventListener('click',e=>{
    if(!e.isTrusted)return;
    const b=e.target.closest('button,[role=button],[data-testid="play"],[class*="PlayButton"]');
    if(!b || b.closest('footer,[class*="queue" i]') || player()?.contains(b) || queueRoot()?.contains(b))return;
    if(!/playbutton|play-track|воспроизвести|слушать|\bplay\b|^▶$/i.test(describe(b).trim()))return;
    let id='';
    for(let n=b;n && n!==document.body;n=n.parentElement){
      const links=n.querySelectorAll('a[href*="/playlist/"]');
      if(links.length>1 || n.querySelectorAll(trackLinks).length>2)break;
      if(links.length===1){id=playlistNumber(links[0]);break;}
    }
    if(siteAudio && (b===waveControl() || b===waveError() || /^перезапустить поток$/i.test(clean(b.textContent))))return;
    leaveWave();
    selectedSource=id || location.pathname.match(/^\/playlist\/(\d+)\/?$/)?.[1] || 'other';
  },true);

  function queueButton(){
    const direct=buttons().queue;
    if(direct && !direct.matches('a'))return direct;
    // Some layouts put the action name on a wrapper or tooltip rather than the button.
    const host=player() || document;
    for(const n of host.querySelectorAll('[class*="queue" i],[title],[aria-label],[data-testid],[class*="playlist" i],svg title')){
      if(!patterns.queue.test(tag(n)+' '+(n.matches('svg title')?n.textContent:''))) continue;
      const b=n.closest('button,[role=button]') || n.querySelector('button:only-child,[role=button]:only-child');
      if(visible(b) && !b.closest('a') && !n.querySelector(trackItems))return b;
    }
  }
  function queueRoot(){
    let best=null, count=0;
    for(const n of document.querySelectorAll(queueContainers)){
      if(!visible(n) || n.matches('button,[role=button],a') || n.hasAttribute('inert') || n.closest('[aria-hidden=true]')) continue;
      const num=n.querySelectorAll(trackItems).length;
      if(!num || num<=count)continue;
      if(/queue|очеред/i.test(tag(n)) || /очередь|сейчас играет|далее в списке/i.test(n.textContent) ||
         (owned && n.matches('aside,[role=dialog]'))){
        best=n;count=num;
      }
    }
    return best;
  }
  function openQueue(){
    if(queueRoot())return true;
    const b=queueButton();
    if(!b || b.matches(':disabled,[aria-disabled=true]'))return false;
    if(b.getAttribute('aria-expanded')==='true' || Date.now()-queueClick<2000)return true;
    queueClick=Date.now();
    owned=true;
    b.click();
    return true;
  }
  function closeQueue(){
    pending=null;
    const b=owned && queueButton();
    if(b && (queueRoot() || b.getAttribute('aria-expanded')==='true'))b.click();
    queueClick=0;owned=false;requested=false;
    return true;
  }
  document.addEventListener('click',e=>{
    if(e.isTrusted && e.target.closest('button,[role=button]') && queueButton()?.contains(e.target) && !queueRoot()){
      queueClick=Date.now();requested=true;owned=true;
    }
  },true);

  function playControl(row){
    return row.querySelector(playSelectors) || [...row.querySelectorAll('button,[role=button],[data-testid]')].find(b=>
      /playbutton|play-track|воспроизвести|слушать|\bplay\b|^▶$/i.test(describe(b).trim()) && !/playlist|добавить/i.test(describe(b)));
  }
  function itemRow(link,root){
    // On Zvuk the play button is in Cover, a sibling of Info, several levels above the title.
    const item=link.closest('[class*="ContentItem_wrapper__"],[role=listitem],li,[data-testid="track"],[class*="TrackRow"],[class*="TrackItem"]');
    if(item && root.contains(item) && item.querySelectorAll(trackLinks).length<=1)return item;
    let fallback=link.closest('[data-track-id]') || link.parentElement;
    for(let n=link.parentElement;n && n!==root;n=n.parentElement){
      if(n.querySelectorAll(trackItems).length>2 || n.querySelectorAll(trackLinks).length>1)break;
      if(playControl(n))return n;
      if(n.querySelector('a[href*="/artist/"],[class*="Cover_"]'))fallback=n;
    }
    return fallback;
  }
  const clean=t=>t.replace(/\s+/g,' ').trim();
  const linkId=a=>a?.getAttribute('href')?.split(/[?#]/)[0].split('/').filter(Boolean).pop();
  function rowArtist(row){
    return [...row.querySelectorAll('a[href*="/artist/"]')].map(a=>clean(a.textContent)).filter(Boolean).join(', ');
  }
  function entries(){
    const root=queueRoot(), all=[], counts=new Map(), seen=new Set();
    if(!root)return all;
    for(const node of root.querySelectorAll(trackItems)){
      const link=node.matches('a')?node:node.querySelector(trackLinks);
      const row=itemRow(link||node,root);
      if(!row || seen.has(row) || !visible(row))continue;
      const title=clean((link || row.querySelector('[class*="Info_title"],[data-testid="title"]') || node).textContent);
      if(!title)continue;
      seen.add(row);
      const artist=rowArtist(row);
      const id=linkId(link)||node.dataset.trackId||row.dataset.trackId;
      const base=id || artist+' — '+title;
      const occurrence=counts.get(base)||0;
      counts.set(base,occurrence+1);
      const time=row.innerText.match(/\d{1,2}:\d{2}\b/)?.[0]||'';
      all.push({key:base+':'+occurrence,title,artist,id,time,row});
    }
    return all;
  }
  function readList(){
    const list=entries();
    return list.map(({id,key,title,artist,time})=>({id,key,title,name:(artist?artist+' — ':'')+title,time}));
  }
  function queueItems(list=entries()){
    return list.map(({id,title,artist,key,row})=>({id,title,artist,key,
      disabled:!!playControl(row)?.matches(':disabled,[aria-disabled=true]')}));
  }
  function currentTrack(item){
    const id=playingId();
    if(id && item.id)return id===item.id;
    const meta=session?.metadata;
    return !!meta?.title && clean(meta.title)===item.title &&
      (!item.artist || !meta.artist || item.artist.includes(meta.artist) || meta.artist.includes(item.artist));
  }
  function isPlaying(){
    const el=media();
    return !!el && !el.paused && !el.ended && (siteAudio?el.readyState>=2:stateOf(el).playing);
  }
  // A row can be selected before the site creates its audio element.
  // Only an explicit play action arms this fallback. Reading PL never does.
  let selection=null;
  function cancelSelection(){
    clearTimeout(selection?.timer);
    selection=null;
  }
  function watchSelection(item){
    cancelSelection();
    if(siteAudio || !/^\d+$/.test(item.id) || media()?.mediaKeys)return;
    const {id,title,artist,key}=item;
    const request=selection={item:{id,title,artist,key},rows:queueItems()};
    const recover=()=>{
      if(selection!==request)return;
      if(request.key && active && stateOf(active).key===request.key && !active.paused){
        // URL lookup / decoding is still in progress. Never open a second
        // stream. An interrupted play still needs the original selection.
        request.timer=setTimeout(recover,350);
        return;
      }
      cancelSelection();
      if(media()?.mediaKeys)return;
      const live=queueItems();
      const rows=live.some(t=>t.id===id)?live:request.rows;
      const index=rows.findIndex(t=>key?t.key===key:t.id===id);
      playById(request.item,rows,index);
    };
    request.timer=setTimeout(recover,1200);
  }
  function playById(item,rows,index){
    if(siteAudio || !/^\d+$/.test(item.id) || media()?.mediaKeys)return false;
    cancelSelection();
    // Source-less transport, using the same single native decoder and clock.
    const el=new Audio();
    const st=stateOf(el);
    st.direct={item,rows,index};
    el.addEventListener('ended',()=>{
      if(active!==el)return;
      stepDirect(st.direct,1,true);
    });
    el.play().catch(()=>{});
    return true;
  }
  function stepDirect({rows,index},delta,automatic=false){
    if(index<0 || !rows.length)return false;
    const repeat=mode(buttons().repeat,'repeat');
    let next=automatic && repeat===2?index:index+delta;
    if(repeat===1)next=(next+rows.length)%rows.length;
    return !!rows[next] && playById(rows[next],rows,next);
  }
  // In a personal stream the website owns both the controls and the queue.
  window.addEventListener('click',e=>{
    if(siteAudio)return;
    const b=e.target.closest('button,[role=button],[data-testid="play"],[class*="PlayButton"]');
    if(!b || b.matches(':disabled,[aria-disabled=true]'))return;
    if(player()?.contains(b) || floatingToolbar()?.root.contains(b)){
      if(e.isTrusted)cancelSelection();
      return;
    }
    const row=b.closest('[class*="ContentItem_wrapper__"],[role=listitem],li,[data-track-id],[data-testid="track"],[class*="TrackRow"],[class*="TrackItem"]');
    if(!row || playControl(row)!==b || row.querySelectorAll(trackLinks).length>1)return;
    const link=row.querySelector(trackLinks);
    const id=linkId(link)||row.dataset.trackId;
    if(!id)return;
    if(id===playingId() && isPlaying()){cancelSelection();return;}
    if(!e.isTrusted && selection?.item.id===id)return;
    watchSelection({id,title:clean(link?.textContent||''),artist:rowArtist(row)});
  },true);
  function playTrack({key,request,id,title,name,flow}){
    // WebView2 returns synchronously. The host checks back while the site loads audio.
    if(!pending || pending.request!==request){
      cancelSelection();
      pending={request,start:Date.now(),stage:0};
    }
    const p=pending;
    if(p.item && currentTrack(p.item) && isPlaying() && !selection)return 'playing';
    if(p.item && currentTrack(p.item) && active && active.error && !selection)return 'failed';
    const elapsed=Date.now()-p.start;
    if(p.stage && elapsed<900)return 'waiting';
    if(p.stage>=3)return 'waiting';
    const item=entries().find(t=>t.key===key);
    if(!item){
      // The service only renders a sliding part of the personal stream.
      // PL can still hold a real track which has just scrolled out of it.
      if(!siteAudio && !flow && elapsed>=1000 && /^\d+$/.test(id)){
        const suffix=' — '+title;
        const artist=name?.endsWith(suffix)?name.slice(0,-suffix.length):'';
        p.item={key,id,title,artist};
        p.stage=3;
        return playById(p.item,[],-1)?'waiting':'missing';
      }
      openQueue();return 'missing';
    }
    p.item=item;
    const row=item.row;
    if(currentTrack(item)){
      const el=media();
      if(!p.restarted && el && Number.isFinite(el.duration)){
        el.currentTime=0;
        p.restarted=true;
      }
      if(isPlaying())return 'playing';
      if(!p.resumed && ((el && (el.src || (!siteAudio && stateOf(el).direct))) || actions.get('play'))){
        p.resumed=true;
        watchSelection(item);
        window.soundAmp('play');
        return 'waiting';
      }
      if(p.resumed || p.stage>0)return 'waiting';
    }
    if(!p.hovered){
      p.hovered=true;
      row.scrollIntoView({block:'nearest'});
      row.dispatchEvent(new MouseEvent('mouseover',{bubbles:true,view:window}));
    }
    const b=playControl(row);
    if(b && p.stage===0){
      if(b.matches(':disabled,[aria-disabled=true]'))return 'disabled';
      watchSelection(item);
      b.click();
      p.stage=3;
    }else if(!p.stage){
      // Give a hover-mounted control a chance to appear before trying a row handler.
      if(elapsed<180)return 'waiting';
      watchSelection(item);
      row.dispatchEvent(new MouseEvent('dblclick',{bubbles:true,cancelable:true,detail:2,view:window}));
      p.stage=1;
    }else if(p.stage===1 && !row.matches('a,button')){
      row.click();
      p.stage=3;
    }
    return 'waiting';
  }
