"""Check the built manual on disk, including links and per-overload fragments."""
import argparse
import json
import re
import sys
import tarfile
import xml.etree.ElementTree as ET
from collections import defaultdict
from html.parser import HTMLParser
from pathlib import Path
from urllib.parse import unquote, urljoin, urlsplit

from markdown_it import MarkdownIt
from site_pages import DOMAIN

SITE = Path(__file__).resolve().parent / "_site"


class Document(HTMLParser):
    def __init__(self, path):
        super().__init__()
        self.ids = []
        self.links = []
        self.metadata = {}
        self.alternates = {}
        self.structured = []
        self.h1 = 0
        self.lang = ""
        self.is_jsonld = False
        self.canonical = None
        self.feed(path.read_text(encoding="utf-8"))

    def handle_starttag(self, tag, attributes):
        attrs = dict(attributes)
        if attrs.get("id"):
            self.ids.append(attrs["id"])
        if tag == "html":
            self.lang = attrs.get("lang", "")
        if tag == "h1":
            self.h1 += 1
        if tag in ("a", "link", "img", "script"):
            href = attrs.get("href") or attrs.get("src")
            if href:
                self.links.append((tag, href))
        if tag == "link":
            if attrs.get("rel") == "canonical":
                self.canonical = attrs["href"]
            if attrs.get("hreflang"):
                self.alternates[attrs["hreflang"]] = attrs["href"]
        if tag == "meta":
            self.metadata[attrs.get("name", attrs.get("property", ""))] = attrs.get("content", "")
        self.is_jsonld = tag == "script" and attrs.get("type") == "application/ld+json"

    def handle_data(self, data):
        if self.is_jsonld:
            self.structured.extend(json.loads(data)["@graph"])

    def handle_endtag(self, tag):
        if tag == "script":
            self.is_jsonld = False


def check(site):
    errors = []
    graph = defaultdict(set)
    ids = {}
    documents = {}
    for path in site.rglob("*.html"):
        route = "/" + path.relative_to(site).as_posix()
        route = route.removesuffix("index.html") if path.name == "index.html" else route
        page = Document(path)
        documents[route] = page
        ids[route] = set(page.ids)
        if page.h1 != 1:
            errors.append(f"{route}: {page.h1} h1 headings")
        if len(page.ids) != len(ids[route]):
            errors.append(f"{route}: duplicate anchors")
    sitemap = {urlsplit(node.text).path for node in ET.parse(site / "sitemap.xml").findall(".//{*}loc")}
    public = {r for r, p in documents.items() if p.metadata.get("robots") != "noindex"}
    if sitemap != public:
        errors.append(f"Sitemap mismatch: {sitemap ^ public}")
    total = 0
    for route, page in documents.items():
        for tag, href in page.links:
            if urlsplit(href).scheme not in ("", "https", "http", "mailto"):
                errors.append(f"{route}: unresolved link scheme {href}")
                continue
            address = urlsplit(urljoin(DOMAIN + route, href))
            if address.netloc != urlsplit(DOMAIN).netloc:
                continue
            target = unquote(address.path)
            if target not in documents and not (site / target.lstrip("/")).is_file():
                errors.append(f"{route}: missing {href}")
            if address.fragment and target in ids and unquote(address.fragment) not in ids[target]:
                errors.append(f"{route}: missing fragment {href}")
            if tag == "a" and target in documents:
                graph[route].add(target)
            total += 1
        if route not in public:
            continue
        if page.canonical != DOMAIN + route or page.metadata.get("og:url") != page.canonical:
            errors.append(f"{route}: canonical URL mismatch")
        if not page.metadata.get("description") or page.metadata.get("og:description") != page.metadata["description"]:
            errors.append(f"{route}: missing or inconsistent description")
        card = urlsplit(page.metadata.get("og:image", ""))
        if card.netloc != urlsplit(DOMAIN).netloc or not (site / card.path.lstrip("/")).is_file():
            errors.append(f"{route}: missing social card")
        types = {item["@type"] for item in page.structured}
        if not (types & {"WebPage", "TechArticle"}) or "SoftwareApplication" not in types:
            errors.append(f"{route}: incomplete structured data")
        if page.alternates.get(page.lang) != page.canonical or set(page.alternates) != {"ja", "en"}:
            errors.append(f"{route}: language alternates do not include self and translation")
        for lang, address in page.alternates.items():
            other = documents.get(urlsplit(address).path)
            if not other or other.lang != lang or other.alternates != page.alternates:
                errors.append(f"{route}: non-reciprocal hreflang {lang}")
    reached, queue = set(), ["/"]
    while queue:
        route = queue.pop()
        if route not in reached:
            reached.add(route)
            queue.extend(graph[route] - reached)
    if public - reached:
        errors.append(f"Unreachable from home using HTML links: {public - reached}")
    with tarfile.open(site / "downloads/meatmotion.tgz") as archive:
        version = json.load(archive.extractfile("package/package.json"))["version"]
    for route in public:
        software = [n for n in documents[route].structured if n["@type"] == "SoftwareApplication"]
        if len(software) != 1 or software[0]["softwareVersion"] != version:
            errors.append(f"{route}: package version mismatch")
    for address in re.findall(r"\]\((https?://[^)]+)\)", (site / "llms.txt").read_text(encoding="utf-8")):
        target = urlsplit(address).path
        if target not in documents and not (site / target.lstrip("/")).is_file():
            errors.append("llms.txt: missing " + address)
    markdown = MarkdownIt("commonmark")
    markdown_links = 0
    for path in site.rglob("index.md"):
        address = DOMAIN + "/" + path.relative_to(site).as_posix()
        for block in markdown.parse(path.read_text(encoding="utf-8")):
            for token in block.children or []:
                if token.type != "link_open":
                    continue
                href = token.attrGet("href")
                link = urlsplit(urljoin(address, href))
                if link.netloc != urlsplit(DOMAIN).netloc:
                    continue
                route = unquote(link.path)
                if route not in documents and not (site / route.lstrip("/")).is_file():
                    errors.append(f"{address}: missing Markdown link {href}")
                if link.fragment and route in ids and unquote(link.fragment) not in ids[route]:
                    errors.append(f"{address}: missing linked source line {href}")
                markdown_links += 1
    if errors:
        sys.exit("\n".join(errors[:60]) + f"\n{len(errors)} errors")
    print(f"{len(public)} canonical pages, {len(documents) - len(public)} source views, {total} HTML links and assets, {markdown_links} Markdown links verified; package v{version}.")


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("--site", type=Path, default=SITE)
    check(cli.parse_args().site.resolve())
