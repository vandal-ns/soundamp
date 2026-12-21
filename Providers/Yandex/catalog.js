// Runs inside player.js. Keep only display data for this page session.
  const base='https://music.yandex.ru', documents=new Map(), albums=new Map();
  const links=new Map(), pendingLyrics=new Map();
  let revision=0, navigation='', lastPanel='', panelOwner='', wantedLyrics='', selection=null;
  function selectedId(title,artist){
    if(!selection || selection.title!==title || (selection.artist && artist && selection.artist!==artist))return '';
    return selection.id;
  }
  const playlistPath=/^\/(?:playlists\/[\w.-]+|users\/[^/?#]+\/playlists\/\d+|collection\/tracks)$/;
  const path=()=>(/*TEST*/false ? document.body.dataset.path||'' : location.pathname).replace(/\/$/,'');
  const route=a=>{
    try{
      const url=new URL(a.getAttribute('href'),base);
      return url.origin===base?url.pathname.replace(/\/$/,''):'';
    }catch{return '';}
  };
  function keep(map,key,value,limit){
    map.delete(key);map.set(key,value);
    if(map.size>limit)map.delete(map.keys().next().value);
  }
  function saveText(id,text){
    if(!id || typeof text!=='string' || text.length>250000 || !text.trim() ||
        /^\s*(?:<!|<html|[{}])/i.test(text))return;
    const old=documents.get(id)?.text;
    if(old===text || (old && /\[\d+:\d+/.test(old) && !/\[\d+:\d+/.test(text)))return;
    keep(documents,id,{text,revision:++revision},8);
  }
  function track(id,title,artist,time){
    return {id,title,name:artist?artist+' — '+title:title,time};
  }
  function savePlaylist(data,url){
    const p=data?.playlist||data;
    if(!Array.isArray(p?.tracks) || !p.tracks.length || p.tracks.length>10000)return;
    const rows=[];
    for(const entry of p.tracks){
      const t=entry?.track||entry;
      if(!t?.id || !t.title)return; // A list of IDs alone has no display metadata.
      const duration=Math.round(t.durationMs/1000);
      rows.push(track(String(t.id),clean(t.title),clean(t.artists?.map(a=>a.name).join(', ')),
        duration>0?Math.floor(duration/60)+':'+String(duration%60).padStart(2,'0'):''));
    }
    const uuid=p.playlistUuid||p.uuid||url.pathname.match(/^\/playlist(?:s)?\/([\w.-]+)$/)?.[1];
    if(uuid)keep(albums,'/playlists/'+uuid,rows,6);
    if(p.kind!=null)for(const owner of [p.owner?.login,p.owner?.uid,p.uid]){
      if(owner)keep(albums,'/users/'+owner+'/playlists/'+p.kind,rows,6);
    }
  }
  // Inspect only the music metadata the site requests itself. No additional
  // requests, token access, persistent cache or transfer of signed links.
  function metadata(url){
    if(url.protocol!=='https:')return;
    if(pendingLyrics.has(url.href)){
      const id=pendingLyrics.get(url.href);
      pendingLyrics.delete(url.href);
      return text=>saveText(id,text);
    }
    if(!['api.music.yandex.ru','api.music.yandex.net','music.yandex.ru'].includes(url.hostname))return;
    const lyric=url.pathname.match(/\/tracks\/(\d+)(?::\d+)?\/(?:lyrics|supplement)\/?$/);
    if(!lyric && !/\/playlists?\/[\w.-]+\/?$/.test(url.pathname))return;
    return text=>{
      const parsed=JSON.parse(text), data=parsed?.result||parsed;
      if(!lyric)return savePlaylist(data,url);
      const id=lyric[1];
      saveText(id,data?.lyrics?.fullLyrics||data?.lyrics?.text||data?.text||data?.lyrics);
      if(data?.downloadUrl){
        const src=new URL(data.downloadUrl,url);
        if(src.protocol==='https:' && /(^|\.)(yandex\.(ru|net)|yandexcloud\.net)$/i.test(src.hostname))
          keep(pendingLyrics,src.href,id,8);
      }
    };
  }
  function consume(url,read){
    try{
      const accept=metadata(new URL(url,location.href));
      if(accept)Promise.resolve(read()).then(accept).catch(()=>{});
    }catch{}
  }
  const originalFetch=window.fetch;
  window.fetch=function(...args){
    const response=originalFetch.apply(this,args);
    response.then(r=>{
      if(r.ok && Number(r.headers.get('content-length'))<12e6)
        consume(r.url||args[0]?.url||args[0],()=>r.clone().text());
    }).catch(()=>{});
    return response;
  };
  const openRequest=XMLHttpRequest.prototype.open;
  XMLHttpRequest.prototype.open=function(...args){
    const result=openRequest.apply(this,args);
    this.addEventListener('load',()=>{
      if(this.status===200)consume(this.responseURL,()=>this.responseType==='json'?JSON.stringify(this.response):this.responseText);
    },{once:true});
    return result;
  };

  const main=()=>document.querySelector('main,[role=main],[class*="MainPage_root"]');
  const queueArea=()=>document.querySelector('[aria-label="Очередь воспроизведения"]:not(button),[data-test-id="PLAY_QUEUE"],[class*="PlayQueue_root"],[class*="QueuePage_root"]');
  function collection(attempt){
    const all=[...document.querySelectorAll('a[href]')];
    const tab=all.find(a=>route(a)==='/collection/playlists');
    const home=all.find(a=>route(a)==='/collection');
    const here=path();
    const inCollection=/^\/collection(?:\/playlists)?$/.test(here);
    if(!inCollection || (tab && here==='/collection')){
      const target=tab||home;
      if(!target && links.size && playlistPath.test(here))return [...links.values()];
      if(target && navigation!==route(target)){
        navigation=route(target);click(target);
      }
      if(!inCollection || attempt<6)return null;
    }
    const rows=new Map();
    for(const a of main()?.querySelectorAll('a[href]')||[]){
      const id=route(a);
      if(!playlistPath.test(id) || rows.has(id))continue;
      const title=clean(a.textContent||a.title||a.getAttribute('aria-label')||a.querySelector('img')?.alt);
      if(title)rows.set(id,{id,title,name:title,time:'›'});
    }
    if(!rows.size && attempt<30)return null;
    links.clear();
    for(const [id,t] of rows)links.set(id,t);
    return [...rows.values()];
  }
  function navigate(id){
    if(!playlistPath.test(id))return false;
    if(path()===id)return true;
    const all=[...document.querySelectorAll('a[href]')];
    const link=all.find(a=>route(a)===id)||all.find(a=>route(a)==='/collection/playlists')||
      all.find(a=>route(a)==='/collection');
    if(link && route(link)!==path() && navigation!==route(link)){
      navigation=route(link);click(link);
    }
    return false;
  }
  function rendered(container,queue){
    const rows=[],seen=new Set(),counts=new Map();
    if(!container)return rows;
    for(const node of container.querySelectorAll('a[href*="/track/"],[data-track-id],[data-test-id="TRACK_TITLE"]')){
      const row=node.closest('[data-track-id],[data-test-id="TRACK"],[data-test-id="PLAYLIST_TRACK"],[class*="Track_root"],[class*="TrackNonMusic_root"],[role=row],li')||node.parentElement?.parentElement;
      if(!row || seen.has(row) || row.closest('[class*="PlayerBar"]'))continue;
      const link=row.querySelector('a[href*="/track/"]');
      const title=clean(link?.textContent||row.querySelector('[data-test-id="TRACK_TITLE"],[class*="_title"]')?.textContent);
      if(!title)continue;
      seen.add(row);
      const artist=[...row.querySelectorAll('a[href*="/artist/"]')].map(a=>clean(a.textContent)).join(', ');
      const name=[artist,title].filter(Boolean).join(' — ');
      const id=row.dataset.trackId||link?.getAttribute('href')?.match(/\/track\/(\d+)/)?.[1]||
        albums.get(path())?.find(t=>t.name===name)?.id||name;
      const t=track(id,title,artist,row.textContent.match(/\d{1,3}:\d\d(?!\d)/)?.[0]||'');
      const n=counts.get(id)||0;
      counts.set(id,n+1);
      if(queue)t.key=id+':'+n;
      rows.push({row,t});
    }
    return rows;
  }
  function startRow(v,state){
    const id=v.playlistId;
    if(id && !navigate(id))return null;
    const rows=rendered(id?main():queueArea(),!id);
    const item=rows.filter(x=>x.t.id===v.id)[v.occurrence];
    if(!item){
      if(!id)return 'missing';
      const songs=albums.get(id);
      // A long virtual list may not have mounted the requested row yet.
      if(songs && rows.length && v.attempt%3===0){
        let n=v.occurrence;
        const index=songs.findIndex(t=>t.id===v.id && n--===0);
        const first=songs.findIndex(t=>t.id===rows[0].t.id);
        let box=rows[0].row.parentElement;
        while(box && box.scrollHeight<=box.clientHeight+1)box=box.parentElement;
        if(box && first>=0 && index>=0)box.scrollTop+=(index-first)*rows[0].row.getBoundingClientRect().height;
      }
      return null;
    }
    if(state.trackId===v.id && state.playing && v.occurrence===0 &&
        item.row.querySelector('button[aria-label*="ауз"]'))return window.soundAmpYandex('Seek',0)?'clicked':'missing';
    const button=[...item.row.querySelectorAll('button,[role=button]')].find(b=>
      patterns.Play.test(label(b)) || /^(слушать|включить|запустить)( |$)/i.test(label(b)) ||
      b.matches('[data-test-id="PLAY_BUTTON"],[class*="PlayButton_root"]'));
    if(!button)return null;
    if(!click(button))return 'disabled';
    selection={id:item.t.id,title:item.t.title,artist:item.t.name===item.t.title?'':item.t.name.slice(0,-item.t.title.length-3)};
    return 'clicked';
  }
  function cue(ms){
    return '['+Math.floor(ms/60000)+':'+(ms%60000/1000).toFixed(3).padStart(6,'0')+']';
  }
  function lyricsFor(v,state,r){
    if(v.id!==state.trackId)return '';
    if(documents.has(v.id))return documents.get(v.id).text;
    const panel=document.querySelector('[data-test-id="LYRICS_TEXT"],[class*="Lyrics_text"],[class*="Lyrics_content"],[class*="Lyrics_root"],[class*="SyncedLyrics_root"],[aria-label="Текст песни"]:not(button):not([role=button])');
    if(panel && (!panel.dataset.trackId || panel.dataset.trackId===v.id)){
      const timed=[...panel.querySelectorAll('[data-start-ms],[data-time-ms],[data-time]')];
      const text=timed.length?timed.map(line=>{
        const d=line.dataset, ms=Number(d.startMs??d.timeMs??Number(d.time)*1000);
        return (ms>=0 && Number.isFinite(ms)?cue(ms):'')+clean(line.textContent);
      }).join('\n'):panel.innerText?.trim();
      if(text && (panel.dataset.trackId===v.id || text!==lastPanel || panelOwner===v.id)){
        panelOwner=v.id;lastPanel=text;
        if(!timed.length && v.attempt<5)return null;
        saveText(v.id,text);return documents.get(v.id)?.text||'';
      }
    }else if(wantedLyrics!==v.id || v.attempt===0){
      const button=[...r?.querySelectorAll('button,[role=button]')||[]].find(b=>
        /^(показать |открыть |включить )?(текст( песни| трека)?|текстомузыка|текстомузыку|lyrics)$/i.test(label(b)));
      if(button && mode(button)!==1 && button.getAttribute('aria-expanded')!=='true' && click(button))wantedLyrics=v.id;
    }
    return null;
  }
  function libraryAction(v,state,r){
    if(v.op==='lyrics')return lyricsFor(v,state,r);
    if(v.attempt===0)navigation='';
    if(v.op==='browse'){
      if(!v.id)return collection(v.attempt);
      if(!navigate(v.id))return null;
      if(albums.has(v.id))return albums.get(v.id);
      if(v.attempt<2)return null;
      const rows=rendered(main(),false).map(x=>x.t);
      return rows.length || v.attempt>=30?rows:null;
    }
    if(v.op==='queue'){
      const rows=rendered(queueArea(),true).map(x=>x.t);
      return {revision:rows.map(t=>t.key).join('|'),rows};
    }
    if(v.op==='play')return startRow(v,state);
    return null;
  }
