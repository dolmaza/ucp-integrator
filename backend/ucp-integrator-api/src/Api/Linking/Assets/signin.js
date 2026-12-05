// Counts down to when another code may be sent, then enables the button. Without script the button is enabled
// and the server enforces the cooldown.
for (const button of document.querySelectorAll('[data-wait]')) {
  let left = Number(button.dataset.wait);
  const ready = button.dataset.ready;
  const template = button.dataset.template;
  if (!(left > 0) || !template) continue;
  button.disabled = true;
  const tick = () => {
    if (left <= 0) {
      button.disabled = false;
      button.textContent = ready;
      return;
    }
    button.textContent = template.replace('{s}', String(left));
    left -= 1;
    setTimeout(tick, 1000);
  };
  tick();
}
