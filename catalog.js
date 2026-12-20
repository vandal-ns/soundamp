  // API requests stay in the authenticated origin. Only display data leaves WebView2.
  function siteTrackId(){
    const root=floatingToolbar()?.root || player();
    const id=linkId(root?.querySelector(trackLinks)) || root?.querySelector('[data-track-id]')?.dataset.trackId;
    return /^\d+$/.test(id)?id:'';
  }
  function playingId(){
    return selectedItem()?.id || siteTrackId();
  }
  // Keep collection IDs inside this document. Never infer a saved track
  // solely from the colour of the heart in the website's current theme.
  let ratings=null, ratingVersion=0, refreshAt=0, ratingRequest=false, ratingStamp=Date.now();
  function invalidateRatings(){
    ratings=null;
    ++ratingVersion;
    ++ratingStamp;
    refreshAt=Date.now()+700;
  }
  function applyRatings(state,id,requested=false){
    state.ratingStamp=ratingStamp;
    if(!id && !requested)return;
    if(!ratingRequest && Date.now()>=refreshAt){
      const version=ratingVersion;
      ratingRequest=true;
      catalog({kind:'ratings'}).then(data=>{
        if(version!==ratingVersion)return;
        ratings=data;
        ++ratingStamp;
        refreshAt=Date.now()+(data.like || data.dislike?180000:30000);
      }).catch(()=>{
        if(version===ratingVersion){ratings={};++ratingStamp;refreshAt=Date.now()+30000;}
      }).finally(()=>{ratingRequest=false;});
    }
    if(!id)return;
    if(ratings?.like)state.like=+ratings.like.has(id);
    if(ratings?.dislike)state.dislike=+ratings.dislike.has(id);
  }
  function rowRatings(ids){
    applyRatings({},'',true);
    return ids.map(id=>ratings?.like?.has(id)?'+':ratings?.dislike?.has(id)?'!':
      ratings?.like && ratings?.dislike?'-':ratings?'?':'.').join('');
  }
  async function catalog({kind,id,offset=0,ids=[]}){
    if(location.origin!=='https://zvuk.com' && location.href!=='about:blank')throw Error('origin');
    if(id && !/^\d+$/.test(id))throw Error('id');
    const request=async (path,options={})=>{
      const response=await fetch(path,{mode:'same-origin',credentials:'same-origin',redirect:'error',cache:'no-store',
        signal:AbortSignal.timeout(6000),...options});
      if(!response.ok)throw Error('HTTP '+response.status);
      return response.json();
    };
    const headers={'Content-Type':'application/json'};
    try{
      const data=await request('/api/tiny/profile');
      if(data.result?.token)headers['X-Auth-Token']=data.result.token;
    }catch{ /* Same-origin session cookies may suffice. */ }
    const gql=async (operationName,body,variables={})=>{
      const reply=await request('/api/v1/graphql',{method:'POST',headers,
        body:JSON.stringify({operationName,query:'query '+operationName+body,variables})});
      if(!reply.data)throw Error('graphql');
      return reply.data;
    };
    if(kind==='ratings'){
      const trackSet=async (name,field)=>{
        try{
          const result=await gql(name,'{'+field+'{tracks{id}}}');
          const tracks=result[field]?.tracks;
          if(Array.isArray(tracks))return new Set(tracks.filter(Boolean).map(track=>String(track.id)));
        }catch{}
        return null;
      };
      const [like,dislike]=await Promise.all([trackSet('userCollection','collection'),trackSet('getHiddenTracks','hidden_collection')]);
      return {like,dislike};
    }
    if(kind==='stream'){
      if(!id || id!==playingId() || media()?.mediaKeys)return {text:''};
      const quality=['mid','high','flac'][offset] || 'high';
      const reply=await request('/api/tiny/track/stream?id='+encodeURIComponent(id)+'&quality='+quality,{headers});
      return {text:typeof reply.result?.stream==='string'?reply.result.stream:''};
    }
    if(kind==='lyrics'){
      let value;
      try{
        const r=await request('/api/tiny/lyrics?track_id='+id,{headers});
        value=r.result?.subtitle || r.result?.lyrics;
      }catch{}
      if(!value || (typeof value==='string' && !value.trim())){
        const r=await gql('getFullTrack','($ids:[ID!]!){getTracks(ids:$ids){id lyrics}}',{ids:[id]});
        value=r.getTracks?.[0]?.lyrics;
      }
      if(typeof value==='string' && value.trim().startsWith('{')){
        try{value=JSON.parse(value);}catch{}
      }
      if(typeof value==='object' && value)value=value.subtitle||value.lyrics||value.text;
      return {text:typeof value==='string' ? value.slice(0,120000):''};
    }
    const fields='id title duration artists { title }';
    const pageSize=50;
    let items=[],more=false;
    if(kind==='lists'){
      const collection=await gql('userPlaylists','{collection{playlists{id}}}');
      const all=collection.collection.playlists.map(t=>String(t.id));
      more=offset+pageSize<all.length;
      const keys=all.slice(offset,offset+pageSize);
      if(keys.length){
        const data=await gql('getPlaylists','($ids:[ID!]!){getPlaylists(ids:$ids){id title}}',{ids:keys});
        const lookup=new Map(data.getPlaylists.filter(Boolean).map(t=>[String(t.id),t]));
        items=keys.map(k=>lookup.get(k));
      }
    }else if(kind==='songs'){
      const data=await gql('getPlaylistTracks','($id:ID!,$limit:Int,$offset:Int){playlistTracks(id:$id,limit:$limit,offset:$offset){'+fields+'}}',
          {id,limit:pageSize,offset});
      items=data.playlistTracks;
      more=items.length===pageSize;
    }else if(kind==='details'){
      const data=await gql('getTracks','($ids:[ID!]!){getTracks(ids:$ids){'+fields+'}}',{ids:ids.slice(0,100)});
      items=data.getTracks;
    }else throw Error('operation');
    return {more,rows:items.filter(t=>t && /^\d+$/.test(t.id)).map(t=>{
      const artist=(t.artists||[]).map(a=>a?.title).filter(Boolean).join(', ');
      const duration=Math.floor(Number(t.duration)||0);
      return {id:String(t.id),name:(artist?artist+' — ':'')+t.title,title:t.title,
        time:kind==='lists'?'›':duration?Math.floor(duration/60)+':'+String(duration%60).padStart(2,'0'):''};
    })};
  }
  function loadCatalog(args){
    const send=result=>window.chrome.webview.postMessage({soundAmpData:args.serial,...result});
    catalog(args).then(send).catch(()=>send({failed:true}));
    return true;
  }
  let finding,catalogSelection;
  function stepSavedPlaylist({rows,direction,playlistId,automatic=false}){
    if(siteAudio || !rows.length || media()?.mediaKeys)return 'missing';
    const direct=active && stateOf(active).direct;
    const id=playingId() || (active && stateOf(active).lastId);
    let index=direct?.rows.playlistId===playlistId && rows[direct.index]?.id===id?direct.index:-1;
    if(index<0){
      let skip=catalogSelection?.playlistId===playlistId && catalogSelection.id===id?catalogSelection.occurrence:0;
      index=rows.findIndex(t=>(id?t.id===id:currentTrack(t)) && skip--===0);
    }
    if(index<0)return 'missing';
    rows.playlistId=playlistId;
    for(const t of rows){
      const suffix=' — '+t.title;
      t.artist=t.name?.endsWith(suffix)?t.name.slice(0,-suffix.length):'';
    }
    pending=null;
    return stepDirect({rows,index},direction,automatic)?'started':'boundary';
  }
  function playFromPage({id,playlistId,request,occurrence=0,samePlaylist}){
    if(!/^\d+$/.test(id) || !/^\d+$/.test(playlistId))return 'invalid';
    leaveWave();
    selectedSource='';
    catalogSelection={id,playlistId,occurrence};
    const el=media();
    if(samePlaylist && playingId()===id && el && Number.isFinite(el.duration)){
      el.currentTime=0;
      if(el.paused)window.soundAmp('play');
      return 'clicked';
    }
    const page='/playlist/'+playlistId;
    if(location.pathname.replace(/\/$/,'')!==page)return 'navigate';
    const links=[...document.querySelectorAll(trackLinks)].filter(a=>
      !a.closest('[class*="queue" i],[class*="player" i]') && visible(a));
    if(finding?.request!==request)finding={request,previousCount:0,turns:0};
    const matches=links.filter(a=>linkId(a)===id);
    const anchor=matches[occurrence] || (finding.turns>12 && matches[0]);
    if(!anchor){
      // Placing the last rendered row in view triggers lazy loading on long lists.
      const first=links[0],last=links.at(-1);
      if(first && finding.turns===0)first.scrollIntoView({block:'start'});
      else if(last){
        last.scrollIntoView({block:'end'});
        if(finding.previousCount===links.length){
          const more=[...document.querySelectorAll('main button,[role=main] button')].find(b=>
            visible(b) && /^(?:показать|загрузить)\s+ещ[её](?: \d+)?(?: трек(?:и|а|ов)?)?$/i.test(clean(b.textContent)));
          if(more && !more.disabled && finding.turns%4===0)more.click();
        }
      }
      finding.previousCount=links.length;finding.turns++;
      return 'wait';
    }
    const row=itemRow(anchor,document.body);
    if(!row)return 'wait';
    row.scrollIntoView({block:'nearest'});
    row.dispatchEvent(new MouseEvent('mouseover',{bubbles:true,view:window}));
    const b=playControl(row);
    if(!b)return 'wait';
    if(b.matches(':disabled,[aria-disabled=true]'))return 'disabled';
    watchSelection({id,title:clean(anchor.textContent),artist:rowArtist(row)});
    b.click();return 'clicked';
  }
