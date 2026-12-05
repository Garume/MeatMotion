// Copy buttons, the sidebar filter and the "On this page" highlight.
for (const button of document.querySelectorAll(".copy[data-copy]")) {
  const label = button.textContent;
  button.addEventListener("click", async () => {
    try {
      await navigator.clipboard.writeText(button.dataset.copy);
      button.textContent = button.dataset.doneLabel || label;
      setTimeout(() => { button.textContent = label; }, 1600);
    } catch { /* Clipboard unavailable: the URL stays visible and selectable. */ }
  });
}

const sidebar = document.querySelector(".sidebar");
if (sidebar) {
  const toggle = sidebar.querySelector(".menu-toggle");
  toggle.addEventListener("click", () => {
    const open = sidebar.classList.toggle("open");
    toggle.setAttribute("aria-expanded", String(open));
  });
  const filter = sidebar.querySelector(".side-filter");
  filter.addEventListener("input", () => {
    const query = filter.value.trim().toLowerCase();
    for (const list of sidebar.querySelectorAll("nav ul")) {
      let shown = 0;
      for (const item of list.children) {
        const match = !query || item.textContent.toLowerCase().includes(query);
        item.hidden = !match;
        shown += match;
      }
      list.hidden = list.previousElementSibling.hidden = shown === 0;
    }
  });
}

const tocLinks = [...document.querySelectorAll(".toc a")];
if (tocLinks.length) {
  const targets = tocLinks.map((link) => document.getElementById(decodeURIComponent(link.hash.slice(1))));
  const update = () => {
    let index = 0;
    targets.forEach((target, i) => { if (target && target.getBoundingClientRect().top < 120) index = i; });
    tocLinks.forEach((link, i) => link.classList.toggle("active", i === index));
  };
  addEventListener("scroll", update, { passive: true });
  update();
}
