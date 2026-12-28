async function translatePage(text) {
  const norm = s => (s || "").replace(/[\s\u200B]+/gu, " ").trim();
  const expected = norm(text);
  const pause = () => new Promise(resolve => setTimeout(resolve, 70));
  const end = Date.now() + 16000;
  let previous = "";
  let stable = 0;
  while (Date.now() < end) {
    if (document.querySelector('[data-testid="captcha"], iframe[src*="captcha"], iframe[src*="turnstile"]')) {
      return { error: "challenge" };
    }
    const input = document.querySelector('[data-testid="translator-source-input"]');
    const srcText = norm(input?.innerText ?? "");
    if (!input || srcText !== expected) {
      await pause();
      continue;
    }
    const output = document.querySelector('[data-testid="translator-target-input"]');
    const translation = (output?.innerText ?? "").trim();
    if (translation) {
      stable = translation === previous ? stable + 1 : 0;
      if (stable >= 2 && translation.length <= 12000) {
        const detected = input.querySelector('[lang]')?.getAttribute('lang') || null;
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
