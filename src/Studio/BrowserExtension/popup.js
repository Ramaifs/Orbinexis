const api = globalThis.browser ?? globalThis.chrome;
const status = document.querySelector("#status");
const toggle = document.querySelector("#toggle");
async function refresh() {
  const state = await api.runtime.sendMessage({ type: "status" });
  status.textContent = state.label;
  toggle.textContent = state.connected ? "Отключить" : "Подключить Runtime";
  toggle.disabled = state.connecting;
}
toggle.addEventListener("click", async () => {
  await api.runtime.sendMessage({ type: "toggle" });
  await refresh();
});
api.runtime.onMessage.addListener(message => {
  if (message.type === "status-changed") refresh();
});
refresh();
