const inventoryElement = document.querySelector("#api-data");
if (inventoryElement) {
  const english = document.documentElement.lang === "en";
  const types = JSON.parse(inventoryElement.textContent);
  const input = document.querySelector("#api-query");
  const list = document.querySelector("#search-matches");
  const status = document.querySelector("#search-status");
  const groups = document.querySelectorAll(".type-group");
  const normalize = value => value.normalize("NFKC").toLowerCase()
    .replace(/\([^()]*\);?\s*$/, "").replace(/<[^<>]+>/g, "").trim();
  const candidates = [];
  for (const type of types) {
    const label = type.label;
    const short = label.replace(/<[^>]*>/g, "");
    candidates.push({ label, href: type.href, name: normalize(label),
      terms: normalize(type.id + " " + type.summary), type: true });
    for (const [member, hash, note] of type.members) {
      candidates.push({label: short + "." + member, href: type.href + hash, name: normalize(member),
        terms: normalize(short + "." + member + " " + type.id + "." + member + " " + note), type: false});
    }
  }

  function find() {
    const query = normalize(input.value);
    list.replaceChildren();
    for (const group of groups) group.hidden = !!query;
    if (!query) { status.textContent = ""; return; }
    const terms = query.split(/\s+/);
    const matches = [];
    for (const entry of candidates) {
      const label = normalize(entry.label);
      if (!terms.every(term => (label + " " + entry.terms).includes(term))) continue;
      const rank = label === query || entry.name === query ? 0 : entry.name.startsWith(query) ? 1 : label.startsWith(query) ? 2 : 3;
      matches.push({entry, rank});
    }
    matches.sort((a, b) => a.rank - b.rank || Number(b.entry.type) - Number(a.entry.type)
      || a.entry.label.localeCompare(b.entry.label));
    for (const {entry} of matches) {
      const item = document.createElement("li");
      const link = document.createElement("a");
      link.textContent = entry.label;
      link.href = entry.href;
      item.append(link);
      list.append(item);
    }
    status.textContent = english ? matches.length + (matches.length === 1 ? " result" : " results") : matches.length + "件";
  }
  document.querySelector(".api-search").hidden = false;
  input.addEventListener("input", () => {
    const url = new URL(location.href);
    if (input.value.trim()) url.searchParams.set("q", input.value.trim());
    else url.searchParams.delete("q");
    history.replaceState(null, "", url);
    find();
  });
  input.value = new URLSearchParams(location.search).get("q") || "";
  find();
}

// Member fragments are shared by the Japanese and English reference.
const language = document.querySelector("a.language");
if (language && document.querySelector(".reference")) {
  language.addEventListener("click", () => {
    const dest = new URL(language.href);
    if (/^#(members$|member-)/.test(location.hash)) dest.hash = location.hash;
    const query = new URLSearchParams(location.search).get("q");
    if (inventoryElement && query) dest.searchParams.set("q", query);
    language.href = dest;
  });
}

// Code blocks get a header with the language and a copy button. API signatures stay bare.
{
  const english = document.documentElement.lang === "en";
  const names = { csharp: "C#", diff: "Diff", powershell: "PowerShell", json: "JSON", bash: "Shell" };
  const canCopy = navigator.clipboard && window.isSecureContext;
  for (const code of document.querySelectorAll("pre:not(.signature) > code[class*='language-']")) {
    const pre = code.parentElement;
    const lang = [...code.classList].find((name) => name.startsWith("language-")).slice(9);
    const wrap = document.createElement("div");
    wrap.className = "codeblock";
    const head = document.createElement("div");
    head.className = "code-head";
    const label = document.createElement("span");
    label.textContent = names[lang] || lang;
    head.append(label);
    pre.before(wrap);
    if (canCopy) {
      const button = document.createElement("button");
      button.type = "button";
      const initial = english ? "Copy" : "コピー";
      button.textContent = initial;
      let reset;
      button.addEventListener("click", async () => {
        const text = lang === "diff"
          ? code.textContent.split("\n").filter((line) => !line.startsWith("-")).map((line) => line.replace(/^\+/, "")).join("\n")
          : code.textContent;
        try {
          await navigator.clipboard.writeText(text);
          button.textContent = english ? "Copied" : "コピーしました";
        } catch {
          const range = document.createRange();
          range.selectNodeContents(code);
          getSelection().removeAllRanges();
          getSelection().addRange(range);
          button.textContent = english ? "Selected" : "選択しました";
        }
        clearTimeout(reset);
        reset = setTimeout(() => { button.textContent = initial; }, 1800);
      });
      head.append(button);
    }
    wrap.append(head, pre);
  }
}
