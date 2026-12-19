"""Check a running fictitious-data rehearsal without credentials or external services."""
import argparse
import http.cookiejar
import json
import ssl
import urllib.error
import urllib.parse
import urllib.request

parser = argparse.ArgumentParser()
parser.add_argument("--url", default="https://localhost:8443")
parser.add_argument("--ca", default="deploy/local/lab-ca.crt")
args = parser.parse_args()
url = urllib.parse.urlsplit(args.url)
if url.scheme != "https" or url.hostname not in {"localhost", "127.0.0.1"} or url.username or url.password:
    parser.error("This check only accepts a local HTTPS rehearsal URL")

client = urllib.request.build_opener(
    urllib.request.ProxyHandler({}),
    urllib.request.HTTPSHandler(context=ssl.create_default_context(cafile=args.ca)),
    urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()),
)


def request(path, status, data=None, headers=None):
    request_headers = headers or {}
    if data is not None:
        request_headers["Content-Type"] = "application/json"
    req = urllib.request.Request(args.url.rstrip("/") + path, headers=request_headers,
                                 data=None if data is None else json.dumps(data).encode())
    try:
        response = client.open(req, timeout=20)
    except urllib.error.HTTPError as error:
        response = error
    with response:
        if response.code != status:
            raise RuntimeError(f"{path}: expected HTTP {status}, received {response.code}")
        return response.read(), response.headers


body, headers = request("/", 200)
assert "text/html" in headers.get("Content-Type", "") and b"<app-root" in body
assert request("/health/ready", 200)[0] == b"Healthy"
body, headers = request("/api/session/csrf", 200, headers={"X-Forwarded-Proto": "http"})
assert json.loads(body)["token"]
cookies = headers.get_all("Set-Cookie") or []
assert cookies and all("secure" in cookie.lower() and "httponly" in cookie.lower() for cookie in cookies)
request("/api/session/capabilities", 401)
request("/api/session/login", 400, {"email": "nobody@example.test", "password": "Fictitious-only!123"})
body, headers = request("/api/not-an-endpoint", 404)
assert "text/html" not in headers.get("Content-Type", "")
request("/openapi/v1.json", 404)
print("PASS: portal, database health, secure CSRF cookie, authorization, CSRF rejection and API routing.")
