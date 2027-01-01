"""Read-only SHA-256 endpoint. No directory listing or file downloads."""
import hashlib
import hmac
import os
from pathlib import Path
import ssl
import stat
from http.server import BaseHTTPRequestHandler, HTTPServer


def digest(root, relative):
    parts = relative.split("/")
    if not 2 <= len(parts) <= 8 or any(
        p in ("", ".", "..") or p.startswith(".") or "\\" in p or "\0" in p
        for p in parts
    ):
        raise ValueError("invalid path")
    # Resolve each component relative to its open parent. Never follow links.
    flags = os.O_RDONLY | os.O_NOFOLLOW
    directory = os.open(root, flags | os.O_DIRECTORY)
    try:
        for part in parts[:-1]:
            child = os.open(part, flags | os.O_DIRECTORY, dir_fd=directory)
            os.close(directory)
            directory = child
        fd = os.open(parts[-1], flags | os.O_NONBLOCK, dir_fd=directory)
    finally:
        os.close(directory)
    with os.fdopen(fd, "rb", buffering=0) as stream:
        before = os.fstat(fd)
        if not stat.S_ISREG(before.st_mode) or before.st_size <= 0:
            raise ValueError("not a nonempty regular file")
        checksum = hashlib.file_digest(stream, "sha256").hexdigest()
        after = os.fstat(fd)
        if (before.st_size, before.st_mtime_ns, before.st_ctime_ns) != (
            after.st_size, after.st_mtime_ns, after.st_ctime_ns
        ):
            raise ValueError("file changed")
        return f"{checksum} {after.st_size} {after.st_mtime_ns // 100}"


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass  # Do not log file paths or headers.

    def do_POST(self):
        if self.path != "/v1/sha256":
            return self.send_error(404)
        auth = self.headers.get("Authorization", "")
        if not auth.startswith("Bearer ") or not hmac.compare_digest(
            hashlib.sha256(auth[7:].encode()).hexdigest(), self.server.token_hash
        ):
            return self.send_error(403)
        try:
            length = int(self.headers.get("Content-Length", "0"))
            if not 0 < length <= 1024 or "Transfer-Encoding" in self.headers:
                raise ValueError()
            body = self.rfile.read(length)
            if len(body) != length:
                raise ValueError()
            result = digest("/media", body.decode()).encode("ascii")
        except (ValueError, OSError):
            return self.send_error(409)
        self.send_response(200)
        self.send_header("Content-Length", str(len(result)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(result)


class Server(HTTPServer):
    def get_request(self):
        sock, addr = super().get_request()
        sock.settimeout(10)
        try:
            return self.context.wrap_socket(sock, server_side=True), addr
        except Exception:
            sock.close()
            raise


if __name__ == "__main__":
    with Server(("0.0.0.0", 8443), Handler) as server:
        server.token_hash = Path("/config/token.sha256").read_text().strip()
        server.context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
        server.context.minimum_version = ssl.TLSVersion.TLSv1_2
        server.context.load_cert_chain("/config/server.crt", "/config/server.key")
        server.serve_forever()
