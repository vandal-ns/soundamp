  const controls = 'button,[role=button],[data-testid],[aria-label],[title],[class*="Button"],[data-qa],[data-test]';
  const patterns = {
    shuffle:/shuffle|random|перемеш|случайном порядке/i,
    repeat:/repeat|повтор|зацикл/i,
    quality:/quality|качество|\b(?:hifi|hi-fi|hq|sq|flac)\b/i,
    dislike:/dislike|thumbs?down|дизлайк|не нравится|больше не (?:играть|рекомендовать|включать)/i,
    like:/like|heart|favorite|нравится|в коллекци|из коллекци|избранн|в любимое|из любимого/i,
    queue:/queue|playbacklist|очеред|список воспроизведения|playlistbutton|player[_-]?playlist|показать плейлист|открыть плейлист|список треков/i
  };
  const visible = n => n && n.getClientRects().length && getComputedStyle(n).visibility !== 'hidden';
  function tag(n) {
    return ['aria-label','title','data-testid','data-test-id','data-qa','data-test','data-tooltip','class','id','data-icon','href']
      .map(k=>n.getAttribute(k)||'').join(' ');
  }
  function describe(n) {
    const icon=n.querySelector('svg,use');
    return tag(n)+' '+(icon?tag(icon)+' '+tag(icon.querySelector('use')||icon):'')+' '+(n.textContent.length<40?n.textContent:'');
  }
  // The floating player has two unlabelled rows. Map the volume row only
  // inside the player with one track. Never use a card from the feed/queue.
  function floatingToolbar(){
    const following=(a,b)=>a.compareDocumentPosition(b)&Node.DOCUMENT_POSITION_FOLLOWING;
    for(const slider of document.querySelectorAll('input[type=range],[role=slider]')){
      for(let root=slider.parentElement;root && root!==document.body;root=root.parentElement){
        const links=root.querySelectorAll(trackLinks);
        if(!links.length)continue;
        if(links.length>1)break;
        const all=[...root.querySelectorAll('button')];
        const after=all.filter(b=>following(slider,b));
        if(after.length===4 && after[2].querySelector('svg'))return {root,all,after};
      }
    }
    const mini=[...document.querySelectorAll('button[aria-label],button[title]')].find(n=>/мини-плеер/i.test(tag(n)));
    for(let root=mini?.parentElement;root && root!==document.body;root=root.parentElement){
      const all=[...root.querySelectorAll('button')];
      if(all.length>=13 && all.length<=17 && root.querySelectorAll(trackLinks).length===1)
        return {root,all,after:all.slice(-4)};
    }
    return null;
  }
  function floatingButtons({root,all,after}){
    const [shuffle,repeat,queue,quality]=after;
    const result={shuffle,repeat,queue,quality};
    // After the title: dislike, previous, play, next, like, mute.
    const link=root.querySelector(trackLinks);
    const row=all.slice(0,-4).filter(b=>link.compareDocumentPosition(b)&Node.DOCUMENT_POSITION_FOLLOWING);
    if((row.length===6 || row.length===5) && row[0].querySelector('svg') &&
        row[1].querySelector('svg') && row[2].querySelector('svg') && row[3].querySelector('svg')){
      result.dislike=row[0];
      result.previoustrack=row[1];
      result.toggle=row[2];
      result.nexttrack=row[3];
      result.like=row[4];
    }
    return result;
  }
  let cachedRoot;
  function player() {
    if(visible(cachedRoot))return cachedRoot;
    const candidates=document.querySelectorAll('footer,[class*="player" i],[data-testid*="player" i],[id*="player" i]');
    let best,score=0;
    for(const n of candidates) {
      if(!visible(n) || n.offsetHeight>350 || n.offsetWidth<260) continue;
      const count=n.querySelectorAll('button,[role=button],svg').length;
      if(count<3) continue;
      const rank=Math.min(15,count)+(n.getBoundingClientRect().bottom>=innerHeight-20?10:0);
      if(rank>score){best=n;score=rank;}
    }
    return cachedRoot=best;
  }
  function buttons(){
    const toolbar=floatingToolbar();
    const root=toolbar?.root || player(), result={};
    if(!root) return result;
    const mapped=toolbar?floatingButtons(toolbar):{};
    if(mapped.like && mapped.dislike)return mapped;
    for(let n of root.querySelectorAll(controls+',svg,use')) {
      if(n.matches('svg,use')) n=n.closest('button,[role=button]')||n.closest('svg')?.parentElement;
      if(!visible(n) || n.offsetWidth>230 || n.querySelectorAll('button,[role=button]').length>1) continue;
      const desc=describe(n);
      for(const [key,re] of Object.entries(patterns)){
        if(!re.test(desc) || (key==='like' && patterns.dislike.test(desc))) continue;
        const b=n.closest('button,[role=button]') || n;
        if(!result[key] || b.matches('button,[role=button]')) result[key]=b;
      }
    }
    return Object.assign(result,mapped);
  }
  function mode(b,key){
    if(!b)return -1;
    const d=describe(b);
    if(key==='repeat' && (/repeat.?one|повтор одного|repeat.?1/i.test(d) || b.dataset.mode==='one' || b.textContent.trim()==='1'))return 2;
    if(b.hasAttribute('aria-pressed'))return +(b.getAttribute('aria-pressed')==='true');
    if(b.hasAttribute('aria-checked'))return +(b.getAttribute('aria-checked')==='true');
    if(key==='like' || key==='dislike'){
      const state=b.getAttribute('aria-selected') ?? b.dataset[key+'d'] ?? b.dataset.selected ?? b.dataset.state;
      if(/^(1|true|on|checked|active|selected|liked|disliked)$/i.test(state))return 1;
      if(/^(0|false|off|unchecked|inactive|unselected|unliked)$/i.test(state))return 0;
      if(/убрать (?:оценку|лайк|дизлайк)|уже в (?:коллекции|избранном)|в вашей коллекции|remove from|unfavorite|\bunlike\b/i.test(d))return 1;
      if(/добавить (?:трек )?в (?:коллекцию|избранное)|поставить (?:диз)?лайк|add to (?:favorites|collection)/i.test(d))return 0;
      if(/(?:isLiked|isDisliked|isFavorite|heartFilled|likeActive|likeFilled|inCollection)(?:\b|_)/.test(d))return 1;
    }
    if(b.dataset.active)return +(b.dataset.active==='true');
    if(/(?:^|[ _-])(?:is)?(active|selected|enabled|checked|liked|disliked|filled|on)(?:$|[ _-])|отключить|убрать из|удалить из|снять (?:диз)?лайк/i.test(d))return 1;
    const path=b.querySelector('svg path');
    const fill=path && getComputedStyle(path).fill;
    const rgb=fill?.match(/^rgba?\((\d+),\s*(\d+),\s*(\d+)/);
    return rgb && Math.max(...rgb.slice(1))-Math.min(...rgb.slice(1))>65 ? 1 : 0;
  }
  // Mirror the site's live glyph, including outline vs filled ratings, theme
  // colour and the repeat-one badge. Only a fixed 32x32 pixel buffer crosses
  // the bridge. No image URLs, SVG markup or downloaded files are needed.
  const icons=new WeakMap();
  function buttonIcon(button){
    const svg=button?.querySelector('svg');
    const image=button?.querySelector('canvas,img');
    if(!svg && !image)return null;
    try {
      if(!svg){
        const canvas=document.createElement('canvas');
        canvas.width=canvas.height=32;
        const ctx=canvas.getContext('2d');
        ctx.drawImage(image,0,0,32,32);
        return encodePixels(ctx);
      }
      const use=svg.querySelector('use');
      const ref=use?.href?.baseVal;
      const source=ref?.startsWith('#')?document.getElementById(ref.slice(1)):svg;
      if(!source)return null;
      const paths=[...source.querySelectorAll('path,circle,rect,polygon,polyline,line')]
        .filter(p=>!p.closest('clipPath,mask') && (source!==svg || !p.closest('defs')));
      if(!paths.length || paths.length>40)return null;
      const layers=paths.map(p=>{
        const css=getComputedStyle(source===svg?p:use);
        const fill=source!==svg && p.getAttribute('fill')==='none'?'none':css.fill;
        const stroke=css.stroke;
        return {p,fill,stroke,width:parseFloat(css.strokeWidth),rule:css.fillRule,
          opacity:+css.opacity,fillOpacity:+css.fillOpacity,strokeOpacity:+css.strokeOpacity,
          cap:css.strokeLinecap,join:css.strokeLinejoin,hidden:css.display==='none'};
      });
      const key=svg.outerHTML+JSON.stringify(layers,(k,v)=>k==='p'?undefined:v);
      const cached=icons.get(svg);
      if(cached?.key===key)return cached.data;
      const canvas=document.createElement('canvas');
      canvas.width=canvas.height=32;
      const ctx=canvas.getContext('2d');
      const box=source.viewBox?.baseVal?.width?source.viewBox.baseVal:svg.viewBox.baseVal;
      const size=Math.max(box.width,box.height) || svg.width.baseVal.value || 24;
      const factor=32/size;
      ctx.scale(factor,factor);
      ctx.translate((size-(box.width||size))/2-box.x,(size-(box.height||size))/2-box.y);
      for(const layer of layers){
        if(layer.hidden)continue;
        const {p,fill,stroke}=layer;
        const path=new Path2D(p.getAttribute('d')||'');
        const val=k=>p[k].baseVal.value;
        if(p.localName==='circle')path.arc(val('cx'),val('cy'),val('r'),0,2*Math.PI);
        if(p.localName==='rect')path.rect(val('x'),val('y'),val('width'),val('height'));
        if(p.localName==='line'){path.moveTo(val('x1'),val('y1'));path.lineTo(val('x2'),val('y2'));}
        if(p.points){
          for(const pt of p.points)path.lineTo(pt.x,pt.y);
          if(p.localName==='polygon')path.closePath();
        }
        ctx.save();
        if(source===svg && svg.getCTM() && p.getCTM()){
          const m=svg.getCTM().inverse().multiply(p.getCTM());
          ctx.transform(m.a,m.b,m.c,m.d,m.e,m.f);
        }
        if(fill!=='none'){
          ctx.fillStyle=fill;ctx.globalAlpha=layer.opacity*layer.fillOpacity;
          ctx.fill(path,layer.rule);
        }
        if(stroke!=='none'){
          ctx.strokeStyle=stroke;ctx.lineWidth=layer.width;
          ctx.lineCap=layer.cap;ctx.lineJoin=layer.join;
          ctx.globalAlpha=layer.opacity*layer.strokeOpacity;ctx.stroke(path);
        }
        ctx.restore();
      }
      const data=encodePixels(ctx);
      icons.set(svg,{key,data});
      return data;
    }catch{return null;}
  }
  function encodePixels(ctx){
    const pixels=ctx.getImageData(0,0,32,32).data;
    let drawn=0;
    for(let i=0;i<pixels.length;i+=4){
      if(pixels[i+3])drawn++;
      const r=pixels[i];pixels[i]=pixels[i+2];pixels[i+2]=r;
    }
    return drawn>12?btoa(String.fromCharCode(...pixels)):null;
  }
  let requested=false;
  // QUEUE
  let ratingButtons=[];
  document.addEventListener('click',e=>{
    if(ratingButtons.some(b=>b?.contains(e.target)))invalidateRatings();
  },true);
  function extra(cmd,value){
    if(cmd==='list')return readList();
    if(cmd==='queue')return openQueue();
    if(cmd==='hideQueue')return closeQueue();
    if(cmd==='track')return playTrack(value);
    const b=buttons();
    if((cmd==='like' || cmd==='dislike') && selectedItem() && playingId()!==siteTrackId())return false;
    if(cmd==='state'){
      ratingButtons=[b.like,b.dislike];
      const open=requested; requested=false;
      const state={open};
      for(const key of ['shuffle','repeat','like','dislike']){
        state[key]=mode(b[key],key);
        state[key+'Icon']=buttonIcon(b[key]);
      }
      return state;
    }
    if(!b[cmd]||b[cmd].matches(':disabled,[aria-disabled=true]'))return false;
    if(cmd==='like' || cmd==='dislike')ratingButtons=[b.like,b.dislike];
    b[cmd].click();return true;
  }

