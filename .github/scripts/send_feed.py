"""Aktuellen News-Feed (news/news.json) an die Support-Seite schicken, damit das Backend ihn anzeigen kann.

Aufruf: python3 -I .github/scripts/send_feed.py [Pfad zu news.json]
Umgebung: SUPPORT_URL, SUPPORT_KEY. Ohne Schlüssel passiert nichts.
"""
import json
import os
import sys
import urllib.request


def main():
    key = os.environ.get("SUPPORT_KEY", "")
    if not key:
        print("SUPPORT_KEY fehlt, Feed wird nicht gesendet.")
        return
    path = sys.argv[1] if len(sys.argv) > 1 else "news/news.json"
    with open(path, encoding="utf-8") as f:
        feed = json.load(f)
    body = json.dumps({"feed": feed}, ensure_ascii=False).encode("utf-8")
    url = (os.environ.get("SUPPORT_URL") or "https://www.void-creation.de/roe-support").rstrip("/") + "/api/news-export.php"
    req = urllib.request.Request(url, data=body, method="POST", headers={
        "Content-Type": "application/json", "Authorization": "Bearer " + key, "X-Ingest-Key": key,
        "User-Agent": "roe-news-feed"})
    try:
        with urllib.request.urlopen(req, timeout=20) as r:
            print("Feed an Support-Seite:", r.status, r.read(200).decode("utf-8", "replace"))
    except Exception as ex:  # Feed-Anzeige im Backend ist Komfort: Fehler nicht als Abbruch werten
        print("::warning::Feed nicht gesendet:", ex)


if __name__ == "__main__":
    main()
