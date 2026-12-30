const toast = document.getElementById("toast");
let toastTimer;

export function showToast(text) {
  toast.textContent = text;
  toast.hidden = false;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => toast.hidden = true, 4000);
}

/** Creates an element. Text always goes through text nodes, so player names cannot inject HTML. */
export function h(tag, props = {}, ...children) {
  const element = Object.assign(document.createElement(tag), props);
  element.append(...children.flat().filter(child => child !== null && child !== undefined && child !== false));
  return element;
}

export const button = (text, className, onclick, props = {}) => h("button", { type: "button", className, onclick, ...props }, text);
export const logo = () => h("div", { className: "logo" }, "Mafia");
export const message = text => h("p", { className: "message" }, text);
export const phaseScreen = (title, ...content) => [h("h1", { className: "phase" }, title), ...content];

export function icon(kind, label, onclick) {
  const element = button("", `icon ${kind}`, onclick, { ariaLabel: label });
  element.innerHTML = kind === "info" // Feather icons, the same set as in the Figma file
    ? '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="3" stroke-linecap="round"><circle cx="12" cy="12" r="10"/><path d="M12 16v-4M12 8h.01"/></svg>'
    : '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="3" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="10"/><path d="m12 8-4 4 4 4M16 12H8"/></svg>';
  return element;
}
