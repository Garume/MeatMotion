"""Build the Markdown manual, Unity package download and its supporting measurements."""
import argparse
import csv
import gzip
import json
import re
import shutil
import tarfile
from html import escape
from pathlib import Path
from urllib.parse import unquote
from unicodedata import normalize

from reference import reference_pages, slug
from site_pages import DOMAIN, Page, prefix, write_site
from highlight import code_html

from markdown_it import MarkdownIt

DOCS = Path(__file__).resolve().parent
ROOT = DOCS.parent
PACKAGE = ROOT / "src" / "MeatMotion" / "Assets" / "MeatMotion"
OUTPUT = DOCS / "_site"
GIT_URL = "https://github.com/Garume/MeatMotion.git?path=src/MeatMotion/Assets/MeatMotion"
SEQUENCE_CODE = """var sequence = MSequence.Create()
    .Append(MMotion.Create(0f, 5f, 1f)
        .BindToLocalPositionX(transform))
    .Join(MMotion.Create(0.2f, 1f, 0.6f)
        .BindToColorA(spriteRenderer))
    .Insert(0.75f, MMotion.Create(1f, 0.4f, 0.75f)
        .BindToLocalScaleX(transform))
    .AppendInterval(0.5f)
    .Append(MMotion.Create(5f, 0f, 1f)
        .WithImmediateBind(false)
        .BindToLocalPositionX(transform))
    .Run();

sequence.Time = 1.25;"""
MIGRATION_DIFF = """-using LitMotion;
-using LitMotion.Extensions;
+using MeatMotion;
+using MeatMotion.Extensions;

-LMotion.Create(0f, 5f, 0.4f).BindToLocalPositionX(transform);
+MMotion.Create(0f, 5f, 0.4f).BindToLocalPositionX(transform);"""
GUIDES = {
    "index": ("", "en/"), "start": ("start/", "english/"),
    "sequence": ("sequence/", "en/sequence/"), "migration": ("migration/", "en/migration/"),
    "benchmark": ("benchmark/", "en/benchmark/"), "faq": ("faq/", "en/faq/"),
    "await": ("await/", "en/await/"), "clocks": ("clocks/", "en/clocks/"),
    "pause": ("pause/", "en/pause/"),
}
parser = MarkdownIt("commonmark", {"html": True, "highlight": lambda code, lang, attrs: code_html(code, lang) if lang else ""}).enable("table")


def downloads(destination):
    destination.mkdir(exist_ok=True)
    package = PACKAGE
    # Omit local timestamps and ownership so a checkout produces the same download.
    def portable_info(info):
        info.mtime = info.uid = info.gid = 0
        info.uname = info.gname = ""
        info.mode = 0o755 if info.isdir() else 0o644
        return info

    with (destination / "meatmotion.tgz").open("wb") as stream:
        with gzip.GzipFile(filename="", mode="wb", fileobj=stream, mtime=0) as compressed:
            with tarfile.open(fileobj=compressed, mode="w", format=tarfile.USTAR_FORMAT) as archive:
                archive.add(package, arcname="package", filter=portable_info)


def rewrite_link(tokens, idx, options, env):
    token = tokens[idx]
    href = token.attrGet("href")
    name, separator, fragment = href.partition("#")
    en = env["lang"] == "en"
    root = env["prefix"]
    if name.startswith("api:"):
        name = slug(unquote(name.removeprefix("api:")))
        member = "#member-" + slug(unquote(fragment)) if separator else ""
        token.attrSet("href", root + ("en/" if en else "") + "api/" + name + "/" + member)
    elif name == "api.md":
        token.attrSet("href", root + ("en/api/" if en else "api/"))
    elif name.endswith(".md") and name[:-3] in GUIDES:
        token.attrSet("href", root + GUIDES[name[:-3]][en] + separator + fragment)
    elif name.startswith("../downloads/"):
        token.attrSet("href", root + href[3:])
    return parser.renderer.renderToken(tokens, idx, options, env)


parser.renderer.rules["link_open"] = rewrite_link


def section_heading(tokens, idx, options, env):
    token = tokens[idx]
    if idx + 1 < len(tokens) and tokens[idx + 1].type == "inline":
        label = normalize("NFKC", tokens[idx + 1].content).lower()
        ident = re.sub(r"[^\w]+", "-", label).strip("-")
        counts = env.setdefault("heading_ids", {})
        counts[ident] = counts.get(ident, 0) + 1
        token.attrSet("id", ident if counts[ident] == 1 else f"{ident}-{counts[ident]}")
    return parser.renderer.renderToken(tokens, idx, options, env)


parser.renderer.rules["heading_open"] = section_heading


def guide_page(key, en, samples, version):
    route, alternate = (GUIDES[key][1], GUIDES[key][0]) if en else GUIDES[key]
    lang = "en" if en else "ja"
    filename = "english" if en and key == "start" else ("en/" if en else "") + key
    source = (DOCS / "pages" / (filename + ".md")).read_text(encoding="utf-8")
    title, body = source.split("\n", 1)
    title = title.removeprefix("# ")
    root = prefix(route)
    desc = next(line for line in body.splitlines() if line.strip()).strip()
    html = parser.render(body, {"prefix": root, "lang": lang})
    if key == "index":
        demo = (DOCS / "sequence.html").read_text(encoding="utf-8")
        labels = {"play": "Play" if en else "再生", "time": "Time" if en else "時刻", "prefix": root,
                  "label": "Sequence timeline recorded in Unity" if en else "Unityで記録したシーケンスのタイムライン",
                  "fallback": "Initial pose. The table below lists all five intervals." if en else "開始時点の表示です。5つの区間は下の表にあります。",
                  "samples": json.dumps(samples, separators=(",", ":"))}
        demo = re.sub(r"{{(\w+)}}", lambda m: labels[m[1]], demo)
        values = {key: root + GUIDES[key][en] for key in GUIDES}
        values.update(api=root + ("en/api/" if en else "api/"), demo=demo, version=version, git=GIT_URL,
                      code_sequence=code_html(SEQUENCE_CODE), code_migration=code_html(MIGRATION_DIFF, "diff"))
        template = (DOCS / "home" / ("en.html" if en else "ja.html")).read_text(encoding="utf-8")
        html = re.sub(r"{{(\w+)}}", lambda m: values[m[1]], template)
    else:
        html = f'<article><h1>{escape(title)}</h1>{html}</article>'
    return Page(route, title, desc, html, lang, alternate)


def build(output):
    output.mkdir(parents=True, exist_ok=True)
    shutil.copytree(DOCS / "assets", output / "assets", dirs_exist_ok=True)
    downloads(output / "downloads")
    with (DOCS / "examples" / "sequence-preview.csv").open(newline="") as stream:
        samples = [[float(row[k]) for k in ("time", "x", "alpha", "scale")]
                   for row in csv.DictReader(stream)]
    layout = (DOCS / "layout.html").read_text(encoding="utf-8")
    version = json.loads((PACKAGE / "package.json").read_text())["version"]
    pages = [guide_page(key, en, samples, version) for en in (False, True) for key in GUIDES]
    pages.extend(reference_pages(output, parser))
    write_site(pages, output, version, layout)
    (output / "CNAME").write_text(DOMAIN.split("//")[1] + "\n")
    (output / "robots.txt").write_text(f"User-agent: *\nAllow: /\nSitemap: {DOMAIN}/sitemap.xml\n")
    resource = (DOCS / "llms.txt").read_text(encoding="utf-8")
    (output / "llms.txt").write_text(resource, encoding="utf-8")
    print(f"Built {len(pages)} pages in {output}")


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("--output", type=Path, default=OUTPUT)
    build(cli.parse_args().output.resolve())


