"""Render the common page layout and search metadata for the static manual."""
import json
import re
from dataclasses import dataclass
from html import escape

DOMAIN = "https://meatmotion.garume.work"


@dataclass
class Page:
    route: str
    title: str
    description: str
    content: str
    lang: str = "ja"
    alternate: str | None = None
    # Path and label of a parent visible in the breadcrumb.
    parent: tuple[str, str] | None = None
    markdown: str | None = None


def prefix(route):
    return "../" * len(route.strip("/").split("/")) if route else "./"


def url(route):
    return DOMAIN + "/" + route


def anchor(href, label, attrs=""):
    return f'<a href="{escape(href, quote=True)}"{attrs}>{escape(label)}</a>'


GITHUB = "https://github.com/Garume/MeatMotion"
SIDEBAR = {
    "en": [("Get started", [("en/", "Overview"), ("english/", "Get started"), ("en/faq/", "FAQ")]),
           ("Guides", [("en/sequence/", "Build a sequence"), ("en/await/", "Await and cancel"), ("en/clocks/", "Update phase and clocks"),
                        ("en/pause/", "Time scale and pause")]),
           ("Migrate", [("en/migration/", "From LitMotion 2.0.2")]),
           ("Reference", [("en/api/", "API reference"), ("en/benchmark/", "Benchmarks")])],
    "ja": [("はじめに", [("", "概要"), ("start/", "Unityで動かす"), ("faq/", "よくある質問")]),
           ("ガイド", [("sequence/", "シーケンスを組む"), ("await/", "完了待ちとキャンセル"), ("clocks/", "更新タイミングと手動時計"),
                     ("pause/", "タイムスケールとポーズ")]),
           ("移行", [("migration/", "LitMotionからの移行")]),
           ("リファレンス", [("api/", "APIリファレンス"), ("benchmark/", "ベンチマーク")])],
}


def sidebar(page, root, en):
    current = ' aria-current="page"'
    groups = []
    for heading, items in SIDEBAR[page.lang]:
        links = "".join(f"<li>{anchor(root + route, label, current if route == page.route or (route.endswith('api/') and page.route.startswith(route)) else '')}</li>"
                        for route, label in items)
        groups.append(f"<p>{escape(heading)}</p><ul>{links}</ul>")
    placeholder = "Filter by title" if en else "タイトルで絞り込む"
    menu = "Menu" if en else "メニュー"
    return (f'<aside class="sidebar"><button type="button" class="menu-toggle" aria-expanded="false">{menu}</button>'
            f'<div class="side-inner"><input type="search" class="side-filter" placeholder="{placeholder}" aria-label="{placeholder}">'
            f'<nav aria-label="{"Documentation" if en else "ドキュメント"}">{"".join(groups)}</nav></div></aside>')


def toc(content, en):
    entries = re.findall(r'<h2 id="([^"]+)"[^>]*>(.*?)</h2>', content, re.S)
    if len(entries) < 2:
        return '<aside class="toc"></aside>'
    items = "".join(f'<li><a href="#{escape(ident, quote=True)}">{re.sub(r"<[^>]+>", "", label)}</a></li>' for ident, label in entries)
    title = "On this page" if en else "このページの内容"
    return f'<aside class="toc"><nav aria-label="{title}"><p>{title}</p><ol>{items}</ol></nav></aside>'


def render(page, version, layout):
    root = prefix(page.route)
    en = page.lang == "en"
    home = "en/" if en else ""
    navigation = ([("english/", "Docs"), ("en/api/", "API"), ("en/benchmark/", "Benchmarks")] if en else
                  [("start/", "ドキュメント"), ("api/", "API"), ("benchmark/", "ベンチマーク")])
    nav = "".join(anchor(root + route, label) for route, label in navigation)
    nav += anchor(GITHUB, "GitHub")
    alternates = ""
    if page.alternate is not None:
        lang = "ja" if en else "en"
        nav += anchor(root + page.alternate, "日本語" if en else "English", f' class="language" lang="{lang}" hreflang="{lang}"')
        alternates = "".join(f'<link rel="alternate" hreflang="{loc}" href="{url(route)}">'
                             for loc, route in ((page.lang, page.route), (lang, page.alternate)))
    nav += anchor(root + ("english/" if en else "start/"), "Get started" if en else "はじめる", ' class="cta"')
    if page.markdown is not None:
        alternates += '<link rel="alternate" type="text/markdown" href="index.md">'
    crumbs = [(home, "MeatMotion")]
    if page.parent:
        crumbs.append(page.parent)
    if page.route != home:
        crumbs.append((page.route, page.title))
    breadcrumb = ""
    if len(crumbs) > 1:
        parts = [anchor(root + route, label) for route, label in crumbs[:-1]]
        label = "Breadcrumb" if en else "パンくずリスト"
        breadcrumb = f'<nav class="crumbs" aria-label="{label}">' + " / ".join(parts) + " / <span>" + escape(page.title) + "</span></nav>"
    page_id = url(page.route)
    graph = [
        {"@type": "WebSite", "@id": DOMAIN + "/#website", "name": "MeatMotion", "url": DOMAIN + "/", "inLanguage": ["ja", "en"]},
        {"@type": "WebPage" if page.route == home else "TechArticle", "@id": page_id + "#content",
         "url": page_id, "headline": page.title, "name": page.title, "description": page.description,
         "inLanguage": page.lang, "isPartOf": {"@id": DOMAIN + "/#website"}, "about": {"@id": DOMAIN + "/#software"}},
        {"@type": "SoftwareApplication", "@id": DOMAIN + "/#software", "name": "MeatMotion",
         "applicationCategory": "DeveloperApplication", "softwareVersion": version,
         "softwareRequirements": "Unity 6.3 or later", "url": DOMAIN + "/"},
    ]
    if len(crumbs) > 1:
        graph.append({"@type": "BreadcrumbList", "itemListElement": [
            {"@type": "ListItem", "position": index, "name": label, "item": url(route)}
            for index, (route, label) in enumerate(crumbs, 1)]})
    structured = json.dumps({"@context": "https://schema.org", "@graph": graph}, ensure_ascii=False).replace("<", "\\u003c")
    title = ("MeatMotion | Tween library for Unity" if en else "MeatMotion | Unity用Tweenライブラリ") if page.route == home else page.title + " · MeatMotion"
    if page.route == home:
        kind, body = "home", f'<main id="main">{page.content}</main>'
    else:
        kind = "doc"
        body = (f'<div class="docs">{sidebar(page, root, en)}<main id="main">{breadcrumb}{page.content}</main>'
                f'{toc(page.content, en)}</div>')
    values = dict(lang=page.lang, title=escape(title), description=escape(page.description, quote=True),
                  nav=nav, body=body, kind=kind, site_label="Site" if en else "サイト", prefix=root, canonical=page_id, home=root + home,
                  domain=DOMAIN, version=version, alternates=alternates, structured=structured,
                  locale="en_US" if en else "ja_JP", skip_label="Skip to content" if en else "本文へ移動",
                  caution_label="Apology: " if en else "お詫び：",
                  caution=(
                      "MeatMotion contains benchmark hacks: it was tuned for the benchmark figures and is not optimized for real use cases. This was our mistake, and we are sorry. <strong>Please do not use MeatMotion. The benchmark figures in this repository and on the site, and every claim that it is faster than LitMotion or other libraries, cannot be relied on.</strong>" if en else
                      "MeatMotionにはベンチマークハックが含まれています。ベンチマークの数値に向けて調整したもので、実際のユースケース向けには最適化されていません。これは私たちの誤りです。申し訳ありません。<strong>MeatMotionは使用しないでください。このリポジトリとサイトに載せているベンチマークの数値、およびLitMotionなどより速いという主張は、どれも信頼できません。</strong>"),
)
    return re.sub(r"{{(\w+)}}", lambda m: values[m[1]], layout)


def write_site(pages, output, version, layout):
    routes = {page.route for page in pages}
    translations = {page.route: page.alternate for page in pages}
    if len(routes) != len(pages):
        raise ValueError("Duplicate documentation route")
    for page in pages:
        if page.alternate is not None and translations.get(page.alternate) != page.route:
            raise ValueError(f"Non-reciprocal translation for {page.route}: {page.alternate}")
        destination = output / page.route
        destination.mkdir(parents=True, exist_ok=True)
        (destination / "index.html").write_text(render(page, version, layout), encoding="utf-8")
        if page.markdown is not None:
            (destination / "index.md").write_text(page.markdown, encoding="utf-8")
    locations = "".join(f"<url><loc>{url(route)}</loc></url>\n" for route in sorted(routes))
    (output / "sitemap.xml").write_text(f'<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">\n{locations}</urlset>', encoding="utf-8")
