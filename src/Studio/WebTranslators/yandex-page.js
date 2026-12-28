async function translatePage(text) {
  const norm = s => (s || "").replace(/[\s\u200B]+/gu, " ").trim();
  const expected = norm(text);
  const pause = () => new Promise(resolve => setTimeout(resolve, 70));
  const end = Date.now() + 14000;
  let previous = "";
  let stable = 0;
  while (Date.now() < end) {
    if (location.pathname.includes("showcaptcha") ||
        document.querySelector('.CheckboxCaptcha, #smartcaptcha-container, form[action*="showcaptcha"]')) {
      return { error: "challenge" };
    }
    const input = document.querySelector('#textbox, #srcTextField, #fakeArea');
    const srcText = norm(input?.innerText ?? input?.textContent ?? "");
    if (!input || srcText !== expected) {
      await pause();
      continue;
    }
    const output = document.querySelector('#translation');
    const translation = (output?.innerText ?? "").trim();
    if (translation) {
      stable = translation === previous ? stable + 1 : 0;
      if (stable >= 2 && translation.length <= 12000) {
        const detected = new URL(location.href).searchParams.get("source_lang") || null;
        return { text: translation, detected };
      }
      previous = translation;
    } else {
      previous = "";
      stable = 0;
    }
    await pause();
  }
  return { error: "timeout" };
}
