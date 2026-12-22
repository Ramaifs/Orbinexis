(async (imageBase64, mimeType, fileName) => {
 const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
 let rpcImage = null;
 let rpcMime = null;
 let copiedText = null;

 const origFetch = window.fetch;
 window.fetch = async function(...args) {
  const resp = await origFetch.apply(this, args);
  try {
   const text = await resp.clone().text();
   if (text.includes('WqWDPb')) {
    for (const line of text.split('\n')) {
     if (!line.startsWith('[[')) continue;
     const outer = JSON.parse(line);
     for (const entry of outer) {
      if (entry[0] === 'wrb.fr' && entry[1] === 'WqWDPb' && typeof entry[2] === 'string') {
       const parsed = JSON.parse(entry[2]);
       if (Array.isArray(parsed) && Array.isArray(parsed[0]) && typeof parsed[0][0] === 'string') {
        rpcImage = parsed[0][0];
        rpcMime = typeof parsed[0][1] === 'string' ? parsed[0][1] : mimeType;
       }
      }
     }
    }
   }
  } catch {}
  return resp;
 };

 try {
  Object.defineProperty(navigator, 'clipboard', {
   configurable: true,
   value: { writeText: async t => { copiedText = String(t || ''); } }
  });
 } catch {}

 const imgTab = [...document.querySelectorAll('button')]
  .find(b => /images|изображения/i.test((b.innerText || '') + ' ' + (b.getAttribute('aria-label') || '')));
 if (imgTab) { imgTab.click(); await sleep(350); }

 let input = null;
 for (let i = 0; i < 20 && !input; i++) {
  input = [...document.querySelectorAll('input[type="file"]')].find(el => (el.accept || '').includes('image'));
  if (!input) await sleep(200);
 }
 if (!input) return { error: 'no-input' };

 const bin = atob(imageBase64);
 const bytes = new Uint8Array(bin.length);
 for (let i = 0; i < bin.length; i++) bytes[i] = bin.charCodeAt(i);
 const dt = new DataTransfer();
 dt.items.add(new File([bytes], fileName || 'image.png', { type: mimeType || 'image/png' }));
 input.files = dt.files;
 input.dispatchEvent(new Event('change', { bubbles: true }));

 const start = Date.now();
 while (Date.now() - start < 14000 && !rpcImage) {
  await sleep(180);
 }
 if (!rpcImage) return { error: 'timeout' };

 await sleep(450);
 const copyBtn = [...document.querySelectorAll('button')]
  .find(b => b.offsetWidth > 0 && /copy text|скопировать текст|копировать текст/i.test((b.innerText || '') + ' ' + (b.getAttribute('aria-label') || '')));
 if (copyBtn && !copyBtn.disabled && copyBtn.getAttribute('aria-disabled') !== 'true') {
  copyBtn.click();
  await sleep(300);
 }

 const translatedChanged = rpcImage !== imageBase64;
 return {
  image: translatedChanged ? rpcImage : null,
  mime: rpcMime || mimeType,
  text: copiedText ? copiedText.trim() : null,
  changed: translatedChanged
 };
})
