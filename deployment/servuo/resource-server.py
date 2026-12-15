#!/usr/bin/env python3
"""Read-only game resource service with SHA256 manifest and single byte ranges."""
import argparse
import hashlib
import json
import re
import threading
from pathlib import Path
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import urlsplit, unquote

EXTENSIONS = {".def", ".mul", ".idx", ".uop", ".enu", ".kor", ".rle", ".txt"}
ROOT = None
CACHE = {}
LOCK = threading.Lock()

def file_info(path):
    with LOCK:
        st = path.stat()
        key = (st.st_dev, st.st_ino, st.st_size, st.st_mtime_ns)
        cached = CACHE.get(path.name)
        if cached and cached[0] == key:
            return cached[1]
        h = hashlib.sha256()
        with path.open("rb") as f:
            for data in iter(lambda: f.read(1024 * 1024), b""):
                h.update(data)
        after = path.stat()
        if key != (after.st_dev, after.st_ino, after.st_size, after.st_mtime_ns):
            raise OSError("file changed while hashing")
        info = {"name": path.name, "size": st.st_size, "sha256": h.hexdigest()}
        CACHE[path.name] = (key, info)
        return info

def allowed(path):
    return path.parent == ROOT and not path.is_symlink() and path.is_file() and path.suffix.lower() in EXTENSIONS

class Handler(BaseHTTPRequestHandler):
    def do_HEAD(self):
        self.serve(False)

    def do_GET(self):
        self.serve(True)

    def serve(self, body):
        try:
            name = unquote(urlsplit(self.path).path).lstrip("/")
            if name in ("", "manifest.json"):
                files = sorted((p for p in ROOT.iterdir() if allowed(p)), key=lambda p: p.name.lower())
                data = json.dumps([file_info(p) for p in files] if name else [p.name for p in files]).encode("utf-8")
                self.send_response(200)
                self.send_header("Content-Type", "application/json")
                self.send_header("Content-Length", str(len(data)))
                self.send_header("Cache-Control", "no-cache")
                self.end_headers()
                if body:
                    self.wfile.write(data)
                return
            if "/" in name or "\\" in name or name in (".", ".."):
                self.send_error(404)
                return
            path = ROOT / name
            if not allowed(path):
                self.send_error(404)
                return
            info = file_info(path)
            size = info["size"]
            etag = '"' + info["sha256"] + '"'
            with path.open("rb") as f:
                st = __import__("os").fstat(f.fileno())
                cached = CACHE.get(path.name)
                if not cached or cached[0] != (st.st_dev, st.st_ino, st.st_size, st.st_mtime_ns):
                    self.send_error(503)
                    return
                if self.headers.get("If-Match") not in (None, etag, "*"):
                    self.send_error(412)
                    return
                start, end, status = 0, size - 1, 200
                requested = self.headers.get("Range")
                if requested and self.headers.get("If-Range", etag) == etag:
                    match = re.fullmatch(r"bytes=(\d+)-(\d*)", requested.strip())
                    if not match or int(match[1]) >= size or (match[2] and int(match[2]) < int(match[1])):
                        self.send_response(416)
                        self.send_header("Content-Range", f"bytes */{size}")
                        self.send_header("Content-Length", "0")
                        self.end_headers()
                        return
                    start = int(match[1])
                    end = min(size - 1, int(match[2])) if match[2] else size - 1
                    status = 206
                count = max(0, end - start + 1)
                self.send_response(status)
                self.send_header("Content-Type", "application/octet-stream")
                self.send_header("Accept-Ranges", "bytes")
                self.send_header("ETag", etag)
                self.send_header("Content-Length", str(count))
                self.send_header("Cache-Control", "no-cache")
                if status == 206:
                    self.send_header("Content-Range", f"bytes {start}-{end}/{size}")
                self.end_headers()
                if body:
                    f.seek(start)
                    remaining = count
                    while remaining:
                        data = f.read(min(remaining, 256 * 1024))
                        if not data:
                            break
                        self.wfile.write(data)
                        remaining -= len(data)
        except (BrokenPipeError, ConnectionResetError):
            pass
        except (OSError, ValueError) as error:
            self.log_error("%s", error)
            self.close_connection = True

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--directory", required=True)
    parser.add_argument("--port", type=int, default=8080)
    parser.add_argument("--bind", default="0.0.0.0")
    args = parser.parse_args()
    ROOT = Path(args.directory).resolve(strict=True)
    ThreadingHTTPServer((args.bind, args.port), Handler).serve_forever()
