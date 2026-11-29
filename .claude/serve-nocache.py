"""Static file server for local previews that tells the browser not to cache.

Usage: python3 serve-nocache.py <port> <directory>
"""
import functools
import http.server
import sys


class NoCacheHandler(http.server.SimpleHTTPRequestHandler):
    def end_headers(self):
        self.send_header("Cache-Control", "no-store, must-revalidate")
        super().end_headers()


port = int(sys.argv[1])
directory = sys.argv[2]
handler = functools.partial(NoCacheHandler, directory=directory)
http.server.ThreadingHTTPServer(("", port), handler).serve_forever()
