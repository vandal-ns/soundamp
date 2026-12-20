(() => {
  const known = /^(?:.+\.)?(?:zvuk\.com|sberbank\.ru|sber\.ru|sberid\.ru|sberbank\.com)$/.test(location.hostname) || location.href === 'about:blank';
  const selector = 'input[type=checkbox],[role=checkbox]';
  const processed = new WeakSet();
  const login = /войти|вход|регистрац|авторизац|номер телефона|получить код|сбер\s*id/i;

  function caption(box) {
    const ids = box.getAttribute('aria-labelledby') || '';
    const named = ids.split(/\s+/).map(id => document.getElementById(id)?.textContent).join(' ');
    const labels = Array.from(box.labels || [], l => l.textContent).join(' ');
    const text = [labels, named, box.getAttribute('aria-label'), box.textContent].join(' ').trim();
    if (text) return text;
    for (let p = box.parentElement, i = 0; p && i < 3; p = p.parentElement, i++) {
      if (p.querySelectorAll(selector).length !== 1) break;
      if (p.textContent.trim()) return p.textContent.trim();
    }
    return '';
  }

  // Zvuk phone login can render the tick as an icon beside a separate text node.
  const normalize = s => s.replace(/\s+/g,'').toLowerCase();
  const offer = 'соглашаюсьполучатьрекламныематериалы';
  const skip = ':disabled,[required],[aria-required=true],[aria-disabled=true]';
  const seenForms = new WeakSet();
  function findOffer(node) {
    for (let i=0; node && i<8 && node!==document.body; i++,node=node.parentElement) {
      if (node.textContent.length > 100) break;
      if (normalize(node.textContent) === offer) return node;
    }
  }
  function phoneLogin() {
    if (!document.body || (!known && window===top && !window.opener)) return;
    if (!document.querySelector('input:not([type=hidden]),form,dialog,[role=dialog]')) return;
    if (!/Соглашаюсь/i.test(document.body.innerText)) return;
    const walker=document.createTreeWalker(document.body,NodeFilter.SHOW_TEXT);
    while(walker.nextNode()) {
      if (!/соглашаюсь/i.test(walker.currentNode.data)) continue;
      let row=findOffer(walker.currentNode.parentElement);
      if (!row) continue;
      while(row.parentElement && normalize(row.parentElement.textContent)===offer) row=row.parentElement;
      const area=row.closest('form,[role=dialog],dialog') || document.body;
      if (!/войти\s*в\s*звук/i.test(document.body.textContent) ||
          !area.querySelector('input[type=tel],input[autocomplete=tel],input[inputmode=tel],input[placeholder*="999"]') &&
          !/введите номер|телефон/i.test(area.textContent)) continue;
      if (!row.getClientRects().length || seenForms.has(row)) continue;
      const box=row.querySelector('input[type=checkbox]') || row.querySelector('[aria-checked],[data-state],[aria-pressed]') || row.querySelector('label')?.control;
      if (box) {
        if (processed.has(box) || box.matches(skip)) continue;
        const checked=box.checked ?? (box.matches('[aria-checked=true],[aria-pressed=true],[data-state=checked]'));
        if (!checked) continue;
        seenForms.add(row);
        processed.add(box);
        box.click();
        continue;
      }
      // Only click a visible checked indicator, never the consent link or submit button.
      if (row.querySelector('input,button:not([type=button]),[aria-disabled=true],[aria-required=true]')) continue;
      const icon=[...row.querySelectorAll('svg, [data-checked=true], [class*="checked" i], [class*="checkmark" i]')].find(el=>{
        if (el.closest('a, [role=link]') || /unchecked/i.test(el.getAttribute('class')||'')) return false;
        const r=el.getBoundingClientRect(), style=getComputedStyle(el);
        if (r.width<6 || r.width>32 || r.height<5 || r.height>32 || style.visibility!=='visible' || +style.opacity===0) return false;
        if (el.matches('[data-checked=true], [class*="checked" i], [class*="checkmark" i]')) return true;
        if (!el.querySelector('path,polyline,use')) return false;
        for(let p=el;p && p!==row;p=p.parentElement) {
          const css=getComputedStyle(p);
          if (+css.opacity===0) return false;
          if (/^rgb\(2[3-5]\d, 2[3-5]\d, 2[3-5]\d\)$/.test(css.backgroundColor)) return true;
        }
        return /tick|check/i.test(el.outerHTML);
      });
      if(icon) {
        seenForms.add(row);
        icon.dispatchEvent(new MouseEvent('click',{bubbles:true,cancelable:true,view:window}));
      }
    }
  }
  function scan() {
    phoneLogin();
    if (!known) return;
    for (const box of document.querySelectorAll(selector)) {
      if (processed.has(box) || box.matches(':disabled,[required],[aria-required=true],[aria-disabled=true]')) continue;
      if (!(box.checked || box.getAttribute('aria-checked') === 'true')) continue;
      if (box.querySelector('input[type=checkbox]')) continue;
      const text = caption(box).replace(/\s+/g,' ');
      if (!/реклам|маркетинг|рассылк|новостях и акциях/i.test(text) ||
          /не (?:хочу|желаю|соглас|получать)|отказ|отпис|запрет|пользовательск.{0,5} соглаш|условия использован/i.test(text)) continue;
      const area = box.closest('dialog,[role=dialog],form,[aria-modal=true]') || document.body;
      if (!area || !area.getClientRects().length) continue;
      if (!login.test(area.textContent) && !login.test(document.title) &&
          !area.querySelector('input[type=tel],input[autocomplete=one-time-code],input[type=password]') &&
          !/auth|login|signup|register/i.test(location.pathname)) continue;
      processed.add(box);
      box.click();
    }
  }

  // A deliberate click also protects an initially unchecked option.
  document.addEventListener('click', e => {
    if (!e.isTrusted || !(e.target instanceof Element)) return;
    const offerNode = findOffer(e.target);
    if (offerNode) {
      let row = offerNode;
      while (row.parentElement && normalize(row.parentElement.textContent)===offer) row=row.parentElement;
      seenForms.add(row);
      row.querySelectorAll(selector).forEach(b=>processed.add(b));
    }
    const box = e.target.closest(selector) || e.target.closest('label')?.control;
    if (box) processed.add(box);
  }, true);
  let queued = false;
  function schedule() {
    if (queued) return;
    queued = true;
    setTimeout(() => requestAnimationFrame(() => { queued = false; scan(); }), 80);
  }
  new MutationObserver(schedule).observe(document, {subtree:true, childList:true,
    attributes:true, attributeFilter:['aria-checked','checked','hidden','disabled','open','aria-hidden']});
  document.addEventListener('DOMContentLoaded', schedule);
  const retry=setInterval(schedule,500);
  setTimeout(()=>clearInterval(retry),15000);
})();


