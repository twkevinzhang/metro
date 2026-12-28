#!/usr/bin/env python3
"""Make build/web fit Cloudflare Pages, which takes no file over 25 MiB: pack the big files and cut them up.

The page puts them back together as it loads. Packing also matters by itself, as Pages would send index.pck as it is.
"""
import gzip
import hashlib
import json
import pathlib

LIMIT = 25 * 1024 * 1024
PART = 20 * 1024 * 1024
TYPES = {".wasm": "application/wasm"}
LOADER = """<script>
(() => {
	const packed = %s;
	const plain = window.fetch.bind(window);
	window.fetch = async (input, init) => {
		const file = packed[new URL(input.url ?? input, location.href).pathname.split('/').pop()];
		if (!file) return plain(input, init);
		const parts = await Promise.all(file.parts.map((part) => plain(part)));
		const failed = parts.find((part) => !part.ok);
		if (failed) return failed;
		const joined = new ReadableStream({
			async start(controller) {
				try {
					for (const part of parts) {
						const reader = part.body.getReader();
						for (let read; !(read = await reader.read()).done;) controller.enqueue(read.value);
					}
					controller.close();
				} catch (error) {
					controller.error(error);
				}
			},
		});
		return new Response(joined.pipeThrough(new DecompressionStream('gzip')), { headers: { 'Content-Type': file.type } });
	};
})();
</script>
"""

web = pathlib.Path(__file__).resolve().parent.parent / "build" / "web"
packed = {}
for path in [p for p in sorted(web.iterdir()) if p.is_file() and p.stat().st_size > PART]:
    data = gzip.compress(path.read_bytes(), 9, mtime=0)
    # named after what is in them, so a browser may keep them for good
    name = f"parts/{path.stem}-{hashlib.sha256(data).hexdigest()[:12]}{path.suffix}"
    (web / "parts").mkdir(exist_ok=True)
    parts = []
    for start in range(0, len(data), PART):
        part = f"{name}.{len(parts)}.bin"
        (web / part).write_bytes(data[start : start + PART])
        parts.append(part)
    packed[path.name] = {"type": TYPES.get(path.suffix, "application/octet-stream"), "parts": parts}
    path.unlink()
    print(f"{path.name}: {len(data) / 1e6:.1f} MB in {len(parts)}")

page = web / "index.html"
html = page.read_text()
first = '<script src="index.js"></script>'
if not packed or html.count(first) != 1:
    raise SystemExit("nothing to cut up, or index.html is not as Godot writes it")
page.write_text(html.replace(first, LOADER % json.dumps(packed) + first))
(web / "_headers").write_text("/parts/*\n  Cache-Control: public, max-age=31536000, immutable\n")
# without one, Pages answers a missing file with index.html
(web / "404.html").write_text("<!doctype html><title>404</title><a href=\"/\">opencity</a>\n")
for path in web.rglob("*"):
    if path.is_file() and path.stat().st_size > LIMIT:
        raise SystemExit(f"still over 25 MiB: {path}")
