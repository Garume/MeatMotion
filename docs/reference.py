"""Generate deep-linkable reference pages from declarations in the UPM package."""
import hashlib
import json
import re
import subprocess
import tempfile
from collections import defaultdict
from html import escape
from pathlib import Path

from reference_data import argument_note, member_note, section, short_id, type_note
from site_pages import Page, anchor, prefix
from highlight import code_html

DOCS = Path(__file__).resolve().parent
PACKAGE = DOCS.parent / "src" / "MeatMotion" / "Assets" / "MeatMotion"
OPERATORS = {"operator ==": "operator-equal", "operator !=": "operator-not-equal"}


def slug(name):
    return re.sub(r"[^a-z0-9]+", "-", OPERATORS.get(name, name).lower()).strip("-")


def route(t, lang):
    return ("en/" if lang == "en" else "") + "api/" + slug(short_id(t)) + "/"


def inventory():
    with tempfile.TemporaryDirectory() as tmp:
        path = Path(tmp) / "api.json"
        subprocess.run(["dotnet", "run", "--configuration", "Release", "--project",
                        str(DOCS / "tools/ApiInventory"), "--", str(PACKAGE), str(path)], check=True)
        return json.loads(path.read_text(encoding="utf-8"))


def dependencies():
    assemblies = {}
    for path in PACKAGE.rglob("*.asmdef"):
        spec = json.loads(path.read_text(encoding="utf-8-sig"))
        names = defaultdict(list)
        for define in spec.get("versionDefines", []):
            name = define["name"]
            if define.get("expression"):
                name += " (" + define["expression"] + ")"
            names[define["define"]].append(name)
        constraints = spec.get("defineConstraints", []).copy()
        if spec.get("includePlatforms") == ["Editor"]:
            constraints.append("Unity Editor")
        assemblies[spec["name"]] = (constraints, names)
    return assemblies


def requires(assembly, condition, deps):
    constraints, defines = deps[assembly]
    conditions = list(dict.fromkeys([*constraints, *([condition] if condition else [])]))
    def replace(match):
        return " / ".join(defines.get(match[0], [match[0]]))
    return ", ".join(re.sub(r"\b[A-Z][A-Z_0-9]+\b", replace, expr) for expr in conditions)


def write_sources(types, output):
    paths = {d["source"]["path"] for t in types for d in t["declarations"]}
    for path in sorted(paths):
        dest = output / "source" / (path + ".html")
        dest.parent.mkdir(parents=True, exist_ok=True)
        source = (PACKAGE / path).read_text(encoding="utf-8-sig")
        numbered = "\n".join(f'<span id="L{i}"><a href="#L{i}">{i}</a> {escape(line)}</span>'
                             for i, line in enumerate(source.splitlines(), 1))
        root = "../" * (1 + len(Path(path).parts) - 1)
        doc = f"""<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="robots" content="noindex">
<meta name="viewport" content="width=device-width,initial-scale=1"><title>{escape(path)} · MeatMotion source</title>
<link rel="stylesheet" href="{root}assets/site.css"></head><body><main class="source"><a href="{root}en/api/">API reference</a> · <a lang="ja" href="{root}api/">日本語API索引</a>
<h1>{escape(Path(path).name)}</h1><p>{escape(path)}</p><pre><code>{numbered}</code></pre></main></body></html>"""
        dest.write_text(doc, encoding="utf-8")


def source_url(root, loc):
    return root + "source/" + loc["path"] + ".html#L" + str(loc["line"])


def source_link(root, loc, lang):
    href = source_url(root, loc)
    return anchor(href, f"{Path(loc['path']).name} · L{loc['line']}",
                  ' class="source-link" hreflang="en"')


def signature(text):
    # Break long constraint clauses without losing copyable C#.
    return text.replace(" where ", "\n    where ")


def arguments(t, m, lang, root, targets):
    params = m.get("parameters") or []
    result = m.get("returns")
    has_result = result and result != "void"
    if not params and not has_result:
        return "", ""
    en = lang == "en"
    label = ("Parameters and return value" if en else "引数と戻り値") if params and has_result else (
        ("Parameters" if en else "引数") if params else ("Return value" if en else "戻り値"))
    parts = [f'<details class="params"><summary>{label}</summary><dl>']
    md = []
    def type_link(name):
        target = targets.get(name.split("<")[0])
        return anchor(root + route(target, lang), name) if target else escape(name)
    for p in params:
        desc = argument_note(t, m, p, lang)
        typ = " ".join(filter(None, [p["modifiers"], p["type"]]))
        default = "" if p["default"] is None else " = " + p["default"]
        item = p["name"] + default
        parts.append(f'<dt><code>{escape(item)}</code></dt><dd><code>{escape(p["modifiers"] + " " if p["modifiers"] else "")}{type_link(p["type"])}</code> {escape(desc)}</dd>')
        md.append(f'- `{item}` (`{typ}`) {desc}'.rstrip())
    if has_result:
        caption = "Returns" if en else "戻り値"
        parts.append(f'<dt>{caption}</dt><dd><code>{type_link(result)}</code></dd>')
        md.append(f'- {caption}: `{result}`')
    parts.append("</dl></details>")
    return "".join(parts), label + "\n\n" + "\n".join(md)


def index_page(types, lang):
    en = lang == "en"
    base = "en/api/" if en else "api/"
    root = prefix(base)
    groups = defaultdict(list)
    for t in types:
        groups[section(t)[en]].append(t)
    title = "API reference" if en else "APIリファレンス"
    description = (f"Look up {len(types)} public MeatMotion types by C# type or member name. Each entry includes signatures, assembly requirements and source."
                   if en else f"MeatMotionの公開型{len(types)}件を、C#の型名やメンバー名から引けます。各項目に宣言、必要なアセンブリ、実装箇所を掲載しています。")
    label = "Find a type or member" if en else "型名・メンバー名で検索"
    content = [f"<article class='reference'><h1>{title}</h1><p>{description}</p>",
               f'<div class="api-search" hidden><label for="api-query">{label}</label>'
               f'<input id="api-query" type="search" placeholder="MotionHandle.Time, BindToLocalPositionX" autocomplete="off">'
               '<p id="search-status" role="status"></p><ul id="search-matches"></ul></div>']
    md = [f"# {title}", description]
    entries = []
    key_types = ["MMotion", "MotionBuilder`3", "MotionHandle", "MotionSequenceBuilder", "MotionScheduler", "MotionWorld"]
    by_id = {short_id(t): t for t in types}
    first = "Common entry points" if en else "よく使う型"
    content.append(f'<section class="type-group"><h2>{first}</h2><ul class="entry-points">')
    for key in key_types:
        t = by_id[key]
        content.append("<li>" + anchor(root + route(t, lang), t["display"]) + "</li>")
    content.append("</ul></section>")
    order = ["Tweens and settings", "Sequences", "Handles and lifetime", "Scheduling", "Unity bindings", "Integrations",
             "Adapters, collections and jobs", "Editor and diagnostics"]
    for name, items in sorted(groups.items(), key=lambda group: order.index(section(group[1][0])[1])):
        content.append(f'<section class="type-group"><h2>{escape(name)}</h2><ul>')
        md.append("## " + name)
        for t in items:
            href = root + route(t, lang)
            desc = type_note(t, lang)
            members = sorted({m["name"] for m in t["members"]})
            entries.append({"label": t["display"], "id": t["id"], "summary": desc, "href": href,
                            "members": [[m, "#member-" + slug(m), member_note(t, m, lang)] for m in members]})
            content.append(f'<li>{anchor(href, t["display"])}<p>{escape(desc)}</p></li>')
            md.append(f'- [{t["display"]}]({href}index.md) — {desc}')
        content.append("</ul></section>")
    data = json.dumps(entries, ensure_ascii=False).replace("<", "\\u003c")
    content.append('<p class="text-link">' + anchor("index.md", "Markdown") + '</p>')
    content.append('<script id="api-data" type="application/json">' + data + '</script></article>')
    return Page(base, title, description, "".join(content), lang,
                "api/" if en else "en/api/", markdown="\n\n".join(md) + "\n")


def make_type_page(t, types, lang, deps, parser, targets):
    en = lang == "en"
    page_route = route(t, lang)
    root = prefix(page_route)
    title = t["display"]
    desc = type_note(t, lang)
    chunks = [f'<article class="reference"><h1>{escape(title)}</h1><p>{escape(desc)}</p>',
              f'<dl class="api-meta"><dt>Namespace</dt><dd><code>{escape(t["namespace"])}</code></dd>'
              f'<dt>Assembly</dt><dd><code>{escape(t["assembly"])}</code></dd></dl>']
    md = [f"# {title}", desc, f'Namespace: {t["namespace"]}\n\nAssembly: {t["assembly"]}']
    if t["members"]:
        chunks.append('<p>' + anchor("#members", "Jump to members" if en else "メンバー一覧へ") + '</p>')
    seen_signatures = set()
    for decl in t["declarations"]:
        sig = decl["signature"]
        if sig in seen_signatures:
            continue
        seen_signatures.add(sig)
        chunks.append('<pre class="signature"><code class="language-csharp">' + code_html(signature(sig)) + "</code></pre>")
        md.append("```csharp\n" + signature(sig) + "\n```")
        req = requires(t["assembly"], decl["source"]["condition"], deps)
        if req:
            chunks.append("<p>" + ("Requires " if en else "使用条件　") + "<code>" + escape(req) + "</code></p>")
            md.append(("Requires " if en else "使用条件　") + req)
        loc = decl["source"]
        chunks.append(source_link(root, loc, lang))
        md.append(f'[{loc["path"]} · L{loc["line"]}]({source_url(root, loc)})')
    guide = DOCS / "reference/examples" / (slug(short_id(t)) + ".md")
    if guide.is_file():
        notes, code = guide.read_text(encoding="utf-8").split("<!-- code -->")
        ja, english = notes.removeprefix("<!-- ja -->").split("<!-- en -->")
        raw = (english if en else ja).strip() + "\n\n" + code.strip()
        chunks.append(parser.render(raw, {"prefix": root, "lang": lang}))
        md.append(raw.strip())
    groups = defaultdict(list)
    for m in t["members"]:
        groups[m["name"]].append(m)
    if groups:
        heading = "Members" if en else "メンバー"
        chunks.append(f'<h2 id="members">{heading}</h2><ul class="member-index">')
        for name in groups:
            chunks.append("<li>" + anchor("#member-" + slug(name), name) + "</li>")
        chunks.append("</ul>")
    for name, overloads in groups.items():
        group_id = "member-" + slug(name)
        chunks.append(f'<section class="api-member"><h2 id="{group_id}">{escape(name)}</h2>')
        md.append("## " + name)
        comment = member_note(t, name, lang)
        if comment:
            chunks.append("<p>" + escape(comment) + "</p>")
            md.append(comment)
        for m in overloads:
            sig = signature(m["signature"])
            stable = hashlib.sha256(m["signature"].encode()).hexdigest()[:10]
            ident = group_id + "-" + stable
            chunks.append(f'<div id="{ident}"><pre class="signature"><code class="language-csharp">{code_html(sig)}</code></pre>')
            md.append("```csharp\n" + sig + "\n```")
            param_html, param_md = arguments(t, m, lang, root, targets)
            if param_html:
                chunks.append(param_html)
                md.append(param_md)
            if m["source"]["condition"] and m["source"]["condition"] != t["declarations"][0]["source"]["condition"]:
                cond = requires(t["assembly"], m["source"]["condition"], deps)
                chunks.append("<p>" + ("Requires " if en else "使用条件　") + escape(cond) + "</p>")
                md.append(("Requires " if en else "使用条件　") + cond)
            loc = m["source"]
            md.append(f'[{loc["path"]} · L{loc["line"]}]({source_url(root, loc)})')
            chunks.append('<div class="signature-links">' + source_link(root, loc, lang) + " · "
                          + anchor("#" + ident, "Permalink" if en else "固定リンク",
                                   ' aria-label="' + escape(name + (" signature permalink" if en else "の宣言へのリンク"), quote=True) + '"')
                          + "</div></div>")
        chunks.append("</section>")
    nested = [o for o in types if o["id"].rpartition(".")[0] == t["id"]]
    related = {"MotionHandle": ["MotionHandleExtensions", "MotionSequenceBuilder", "CompositeMotionHandle"],
               "MMotion": ["FloatMotionBuilder", "MotionBuilder`3", "MotionBuilderExtensions", "MSequence"],
               "MotionBuilder`3": ["MMotion", "MotionBuilderExtensions", "MotionHandle"],
               "MotionBuilderExtensions": ["MotionBuilder`3", "IMotionAdapter`2"],
               "MotionSequenceBuilder": ["LSequence", "MSequence", "MotionHandle"],
               "SerializableMotionSettings`2": ["MotionSettings`2"],
               "MotionWorld": ["IMotionScheduler", "ManualMotionDispatcher", "MotionHandle"],
               "MotionScheduler": ["IMotionScheduler", "ManualMotionDispatcher", "MotionTimeKind"]}
    linked = nested + [o for o in types if short_id(o) in related.get(short_id(t), [])]
    # Extension methods live in other classes, but callers look for them on the receiver.
    receiver = t["id"].split(".")[-1].split("`")[0]
    for owner in types:
        methods = owner["members"]
        if owner in linked or owner is t:
            continue
        if any(m.get("parameters") and "this" in m["parameters"][0]["modifiers"].split()
               and m["parameters"][0]["type"].split("<")[0] == receiver for m in methods):
            linked.append(owner)
    if linked:
        heading = "Related types" if en else "関連する型"
        chunks.append(f'<h2>{heading}</h2><ul>')
        md.append("## " + heading)
        for item in linked:
            href = root + route(item, lang)
            chunks.append("<li>" + anchor(href, item["display"]) + "</li>")
            md.append(f'- [{item["display"]}]({href}index.md)')
        chunks.append("</ul>")
    chunks.append('<p class="text-link">' + anchor("index.md", "Markdown") + "</p></article>")
    parent = ("en/api/", "API reference") if en else ("api/", "APIリファレンス")
    return Page(page_route, title, desc, "".join(chunks), lang, route(t, "ja" if en else "en"),
                parent, "\n\n".join(md) + "\n")


def reference_pages(output, parser):
    types = inventory()
    deps = dependencies()
    write_sources(types, output)
    pages = []
    targets = {t["id"].split(".")[-1].split("`")[0]: t for t in types}
    for lang in ("ja", "en"):
        pages.append(index_page(types, lang))
        pages.extend(make_type_page(t, types, lang, deps, parser, targets) for t in types)
    return pages
