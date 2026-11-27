"""Fetch bounded public documentation as research evidence. No CAD/code execution."""
import concurrent.futures
import datetime
import hashlib
import json
import re
from html.parser import HTMLParser
from pathlib import Path
import sys
import urllib.request

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "research-step203-sources"


class TextAndLinks(HTMLParser):
    def __init__(self):
        super().__init__()
        self.parts = []
        self.links = []
        self.skip = 0

    def handle_starttag(self, tag, attrs):
        if tag in ("script", "style"):
            self.skip += 1
        if tag in ("p", "div", "li", "br", "h1", "h2", "h3", "tr", "pre"):
            self.parts.append("\n")
        if tag == "a":
            href = dict(attrs).get("href")
            if href:
                self.links.append(href)

    def handle_endtag(self, tag):
        if tag in ("script", "style") and self.skip:
            self.skip -= 1

    def handle_data(self, data):
        if not self.skip:
            self.parts.append(data)


def fetch(item):
    key, url = item["key"], item["url"]
    record = {"key": key, "url": url, "accessed_utc": datetime.datetime.now(datetime.timezone.utc).isoformat()}
    try:
        request = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0 (tube-works documentation research)"})
        with urllib.request.urlopen(request, timeout=30) as response:
            data = response.read(12_000_000)
            record.update(final_url=response.url, content_type=response.headers.get("Content-Type", ""), status=response.status)
        path = OUT / (key + ".raw")
        path.write_bytes(data)
        record.update(local=str(path.relative_to(ROOT)), bytes=len(data), sha256=hashlib.sha256(data).hexdigest())
        decoded = data.decode("utf-8", errors="replace")
        if "html" in record["content_type"] or "<html" in decoded[:1000].lower():
            parser = TextAndLinks()
            parser.feed(decoded)
            next_data = re.search(r'<script[^>]*id="__NEXT_DATA__"[^>]*>(.*?)</script>', decoded, re.S)
            if next_data:
                payload = json.loads(next_data.group(1))
                help_data = payload.get("props", {}).get("pageProps", {}).get("helpContentData", {})
                (OUT / (key + ".help.json")).write_text(json.dumps(help_data, ensure_ascii=False, indent=2), encoding="utf-8")
                if help_data.get("helpText"):
                    parser = TextAndLinks()
                    parser.feed(help_data["helpText"])
            lines = [" ".join(line.split()) for line in "".join(parser.parts).splitlines()]
            (OUT / (key + ".txt")).write_text("\n".join(line for line in lines if line), encoding="utf-8")
            (OUT / (key + ".links.json")).write_text(json.dumps(list(dict.fromkeys(parser.links)), ensure_ascii=False, indent=2), encoding="utf-8")
        else:
            (OUT / (key + ".txt")).write_text(decoded, encoding="utf-8")
    except Exception as error:
        record["error"] = str(error)
    return record


if __name__ == "__main__":
    input_path = Path(sys.argv[1])
    items = json.loads(input_path.read_text(encoding="utf-8"))
    OUT.mkdir(parents=True, exist_ok=True)
    with concurrent.futures.ThreadPoolExecutor(max_workers=6) as pool:
        results = list(pool.map(fetch, items))
    manifest_path = OUT / (input_path.stem + "-manifest.json")
    manifest_path.write_text(json.dumps(results, ensure_ascii=False, indent=2), encoding="utf-8")
    for result in results:
        print(json.dumps({key: result[key] for key in ("key", "status", "bytes", "error") if key in result}, ensure_ascii=True))
