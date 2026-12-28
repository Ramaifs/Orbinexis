async function translatePage(text, tone, reused) {
  const norm = s => (s || "").replace(/[\s\u200B]+/gu, " ").trim();
  const expected = norm(text);
  const pause = () => new Promise(resolve => setTimeout(resolve, 70));
  const end = Date.now() + (reused ? 1800 : 15000);
  let previous = "";
  let stable = 0;
  let toneApplied = !tone || tone === "Standard";
  let beforeTone = "";
  let toneChangedAt = 0;
  while (Date.now() < end) {
    const input = document.querySelector('#tta_input_ta');
    const srcText = norm(input?.value ?? input?.innerText ?? "");
    if (!input || srcText !== expected) {
      await pause();
      continue;
    }
    const output = document.querySelector('#tta_output_ta');
    const translation = (output?.value ?? output?.innerText ?? "").trim();
    const isPlaceholder = !translation || translation === "..." || translation === "…" ||
      translation === "Translation" || translation === "Перевод" ||
      translation.endsWith(" ...") || translation.endsWith("...");
    if (!isPlaceholder) {
      if (!toneApplied) {
        const toneSel = document.querySelector('#tta_tonesl');
        const vis = toneSel && getComputedStyle(toneSel.parentElement || toneSel).display !== "none";
        if (vis && [...toneSel.options].some(o => o.value === tone)) {
          if (toneSel.value !== tone) {
            beforeTone = translation;
            toneSel.value = tone;
            toneSel.dispatchEvent(new Event("change", { bubbles: true }));
            toneChangedAt = Date.now();
            previous = "";
            stable = 0;
            toneApplied = true;
            await new Promise(resolve => setTimeout(resolve, 450));
            continue;
          }
        }
        toneApplied = true;
      }
      if (toneChangedAt && translation === beforeTone && Date.now() - toneChangedAt < 2400) {
        await pause();
        continue;
      }
      stable = translation === previous ? stable + 1 : 0;
      if (stable >= 2 && translation.length <= 12000) {
        let detected = null;
        const sel = document.querySelector('#tta_srcsl');
        if (sel) {
          if (sel.value && sel.value !== "auto-detect") {
            detected = sel.value;
          } else {
            const autoOpt = [...sel.options].find(o => o.value === "auto-detect");
            const label = (autoOpt?.textContent || "").trim();
            const paren = label.indexOf("(");
            if (paren > 0) {
              const name = label.slice(0, paren).trim().toLowerCase();
              const match = [...sel.options].find(o => o.value !== "auto-detect" &&
                (o.textContent || "").trim().toLowerCase() === name);
              if (match) detected = match.value;
            }
          }
        }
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
