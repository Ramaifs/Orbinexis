async function translatePage(text) {
  const pause = () => new Promise(resolve => setTimeout(resolve, 150));
  const end = Date.now() + 12000;
  let previous = "";
  let stable = 0;
  while (Date.now() < end) {
    const input = document.querySelector('textarea[jsname="BJE2fc"], textarea[aria-label]');
    if (!input || input.value !== text) {
      if (input?.value) return { error: "closed" };
      await pause();
      continue;
    }
    const translation = [...document.querySelectorAll('span[jsname="W297wb"]')]
      .filter(node => node.getClientRects().length > 0)
      .map(node => node.innerText).join("").trim();
    stable = translation && translation === previous ? stable + 1 : 0;
    if (stable >= 2 && translation.length <= 12000) {
      const detected = document.querySelector('span[jsname="ZdXDJ"][lang]')?.getAttribute("lang") || null;
      return { text: translation, detected };
    }
    previous = translation;
    await pause();
  }
  return { error: "timeout" };
}
