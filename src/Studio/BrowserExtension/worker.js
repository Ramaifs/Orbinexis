if (typeof importScripts === "function") importScripts("google-page.js");

const api = globalThis.browser ?? globalThis.chrome;
const host = "com.orbinexis.translator";
const google = "https://translate.google.com";
const language = new Set(["ru", "en", "de", "es", "fr", "it", "pt", "uk", "pl", "tr", "ja", "ko", "zh-CN"]);
let port;
let job;
let connected = false;
let connecting = false;
let reconnectTimer;
let reconnectDelay = 2000;
let label = "Запустите Runtime с режимом «Google Translate · браузер».";

function status(message) {
  label = message;
  api.runtime.sendMessage({ type: "status-changed" }).catch(() => {});
}

function connect() {
  if (port) return;
  clearTimeout(reconnectTimer);
  connecting = true;
  status("Подключаюсь к Runtime…");
  const opened = api.runtime.connectNative(host);
  port = opened;
  opened.onMessage.addListener(message => {
    if (opened !== port) return;
    if (message.type === "ready") {
      connected = true;
      connecting = false;
      reconnectDelay = 2000;
      status("Runtime подключён. Выделите текст и вызовите перевод.");
    } else if (message.type === "offline") {
      status("Запустите Runtime с режимом «Google Translate · браузер».");
    } else if (message.type === "translate") {
      translate(message, opened);
    } else if (message.type === "cancel" && job?.id === message.id) {
      stopJob(job);
    }
  });
  opened.onDisconnect.addListener(() => {
    const error = opened.error?.message ?? api.runtime.lastError?.message;
    if (opened !== port) return;
    port = null;
    connected = connecting = false;
    if (job) stopJob(job);
    status(error?.includes("not found")
      ? "В Studio нажмите «Зарегистрировать связь с браузером»."
      : "Runtime отключён. Проверьте выбранный сервис и подключитесь снова.");
    if (!error?.includes("not found")) scheduleReconnect();
  });
}

async function scheduleReconnect() {
  if (!(await api.storage.local.get("connectOnStartup")).connectOnStartup || port) return;
  clearTimeout(reconnectTimer);
  reconnectTimer = setTimeout(connect, reconnectDelay);
  reconnectDelay = Math.min(reconnectDelay * 2, 20000);
}

api.runtime.onStartup.addListener(async () => {
  if ((await api.storage.local.get("connectOnStartup")).connectOnStartup) connect();
});
api.runtime.onMessage.addListener((message, sender, respond) => {
  if (sender.url !== api.runtime.getURL("popup.html")) return;
  if (message.type === "toggle") {
    if (connected) {
      clearTimeout(reconnectTimer);
      api.storage.local.set({ connectOnStartup: false });
      port.disconnect();
      port = null;
      connected = connecting = false;
      if (job) stopJob(job);
      status("Связь с Runtime отключена.");
    } else {
      api.storage.local.set({ connectOnStartup: true });
      connect();
    }
  }
  respond({ label, connected, connecting });
});

async function stopJob(request, keepTab = false, completed = false) {
  if (job === request) job = null;
  const id = request.tab;
  if (id === undefined || keepTab) return;
  try {
    const tab = await api.tabs.get(id);
    const window = await api.windows.get(tab.windowId);
    const url = new URL(tab.url);
    if (window.id === request.window && window.type === "popup" && (!window.focused || completed) &&
        url.origin === google && url.searchParams.get("text") === request.text)
      await api.tabs.remove(id);
  } catch {
    // The user may already have closed the dedicated tab.
  }
}

async function translate(message, opened) {
  const { id, text, from, to } = message;
  if (!connected || !/^[a-f0-9]{32}$/.test(id) || typeof text !== "string" ||
      !text.trim() || text.length > 4000 || (from !== "auto" && !language.has(from)) || !language.has(to) || from === to) return;
  if (job) stopJob(job);
  const request = { id, text };
  job = request;
  let answer = { error: "closed" };
  try {
    const url = new URL(google);
    url.search = new URLSearchParams({ sl: from, tl: to, text, op: "translate" });
    // Google completes translation in a foreground window. Runtime resumes after it closes.
    const window = await api.windows.create({ url: url.href, type: "popup", focused: true, width: 720, height: 465 });
    request.window = window.id;
    const [tab] = await api.tabs.query({ windowId: window.id, active: true });
    request.tab = tab.id;
    if (job !== request) return;
    const ready = await waitForPage(tab.id, request);
    if (ready !== true) { answer = { error: ready }; return; }
    const [frame] = await api.scripting.executeScript({
      target: { tabId: tab.id },
      func: translatePage,
      args: [text]
    });
    answer = frame?.result ?? { error: "timeout" };
  } catch {
    answer = { error: "closed" };
  } finally {
    if (job === request && port === opened) opened.postMessage({ id, ...answer });
    await stopJob(request, answer.error === "consent" || answer.error === "timeout", Boolean(answer.text));
  }
}

async function waitForPage(tabId, request) {
  for (let attempt = 0; attempt < 90 && job === request; attempt++) {
    const tab = await api.tabs.get(tabId);
    if (tab.status === "complete") {
      if (!tab.url) return "consent";
      const current = new URL(tab.url);
      if (current.origin === google) return true;
      if (current.hostname === "consent.google.com" || current.hostname === "accounts.google.com" ||
          current.hostname === "www.google.com" && current.pathname.startsWith("/sorry/"))
        return "consent";
      return "closed";
    }
    await new Promise(resolve => setTimeout(resolve, 200));
  }
  return "timeout";
}

