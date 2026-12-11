export function openFormModal(): HTMLElement | null {
  return document.querySelector<HTMLElement>(
    '[role="dialog"][aria-modal="true"][data-state="open"]',
  );
}
