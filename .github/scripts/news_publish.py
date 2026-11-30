"""Freigegebenen Beitrag aus dem Support-Backend in news/news.json übernehmen oder daraus entfernen.

Aufruf (aus dem Wurzelordner des Repositorys): python3 -I .github/scripts/news_publish.py <publish|remove> <id>
Umgebung: SUPPORT_URL, SUPPORT_KEY (gleicher Schlüssel wie für die Statistik).

Der Beitrag wird zunächst nur in seiner Originalsprache eingetragen (Feld "translate" = Originalsprache);
die übrigen Sprachen ergänzt ein geplanter Lauf. Der Launcher zeigt bis dahin die Originalsprache.
Inhalte sind redaktionelle Daten: Sie werden geprüft und als Text gespeichert, nie ausgeführt.
"""
import datetime as dt
import io
import json
import os
import re
import sys
import urllib.request
from zoneinfo import ZoneInfo

FEED = "news/news.json"
IMAGES = "news/images"
LANGS = ("de", "en", "zh", "ru", "ar")
TYPES = ("event", "patch", "maintenance", "info")
DEFAULT_IMAGE = {"event": "images/events.jpg", "info": "images/info.jpg", "maintenance": "images/maintenance.jpg"}
BERLIN = ZoneInfo("Europe/Berlin")


def fail(msg):
    print(f"::error::{msg}")
    sys.exit(1)


def request(path, raw=False, limit=2 * 1024 * 1024):
    url = os.environ["SUPPORT_URL"].rstrip("/") + "/api/news-export.php" + path
    req = urllib.request.Request(url, headers={
        "Authorization": "Bearer " + os.environ["SUPPORT_KEY"],
        "X-Ingest-Key": os.environ["SUPPORT_KEY"],
        "User-Agent": "roe-news-publish"})
    with urllib.request.urlopen(req, timeout=30) as r:
        data = r.read(limit + 1)
    if len(data) > limit:
        fail("Antwort der Support-Seite zu groß")
    return data if raw else json.loads(data.decode("utf-8"))


def clean(s, limit):
    s = str(s or "").replace("\r\n", "\n")
    s = "".join(c for c in s if c in "\n\t" or (ord(c) >= 32 and not 0x7F <= ord(c) <= 0x9F))
    s = s.strip()
    if len(s) > limit:
        fail(f"Text länger als {limit} Zeichen")
    return s


def parse_dt(v, field):
    if not v:
        return None
    if not re.fullmatch(r"\d{4}-\d{2}-\d{2} \d{2}:\d{2}", v):
        fail(f"{field}: Format JJJJ-MM-TT HH:MM erwartet")
    return dt.datetime.strptime(v, "%Y-%m-%d %H:%M").replace(tzinfo=BERLIN)


def parse_d(v, field):
    if not v:
        return None
    if not re.fullmatch(r"\d{4}-\d{2}-\d{2}", v):
        fail(f"{field}: Format JJJJ-MM-TT erwartet")
    dt.date.fromisoformat(v)
    return v


def make_image(data, target):
    from PIL import Image, ImageOps
    Image.MAX_IMAGE_PIXELS = 40_000_000
    img = Image.open(io.BytesIO(data))
    if img.format not in ("JPEG", "PNG"):
        fail("Bild ist kein JPG oder PNG")
    img.load()
    img = ImageOps.exif_transpose(img).convert("RGB")
    img = ImageOps.fit(img, (1280, 720), method=Image.LANCZOS, centering=(0.5, 0.5))
    for q in (85, 78, 70):
        buf = io.BytesIO()
        img.save(buf, "JPEG", quality=q, optimize=True, progressive=True)
        if buf.tell() < 1_900_000:
            break
    with open(target, "wb") as f:
        f.write(buf.getvalue())


def main():
    if len(sys.argv) != 3 or sys.argv[1] not in ("publish", "remove") or not re.fullmatch(r"[1-9]\d{0,8}", sys.argv[2]):
        fail("Aufruf: news_publish.py <publish|remove> <id>")
    action, sid = sys.argv[1], int(sys.argv[2])
    res = request(f"?id={sid}")
    if not res.get("ok"):
        fail("Support-Seite gibt den Beitrag nicht frei: " + str(res.get("error", ""))[:200])
    s = res["item"]
    # Übernommene ältere Beiträge behalten ihre bisherige id im Feed, neue heißen news-<Nummer>
    entry_id = str(s.get("feed_id") or f"news-{sid}")
    if not re.fullmatch(r"[A-Za-z0-9._-]{1,64}", entry_id):
        fail("feed_id ungültig")
    image_file = os.path.join(IMAGES, f"sub-{sid}.jpg")

    with open(FEED, encoding="utf-8") as f:
        feed = json.load(f)
    items = feed["items"]
    pos = next((i for i, n in enumerate(items) if n.get("id") == entry_id), None)

    if action == "remove":
        if pos is not None:
            items.pop(pos)
        if os.path.exists(image_file):
            os.remove(image_file)
        title = entry_id
    else:
        typ = s.get("type")
        lang = s.get("lang")
        if typ not in TYPES or lang not in LANGS:
            fail("Art oder Sprache ungültig")
        title = clean(s.get("title"), 120)
        text = clean(s.get("text"), 4000)
        if len(title) < 2 or len(text) < 2:
            fail("Titel oder Text fehlt")
        start, end = parse_dt(s.get("start"), "start"), parse_dt(s.get("end"), "end")
        if end and not start:
            fail("Ende ohne Beginn")
        if start and end and end <= start:
            fail("Ende vor Beginn")
        date = parse_d(s.get("date"), "date") or dt.datetime.now(BERLIN).date().isoformat()
        until = parse_d(s.get("until"), "until")
        link = str(s.get("link") or "")
        if link and not re.fullmatch(r"https://[^\s<>\"]{4,290}", link):
            fail("Link muss mit https:// beginnen")

        entry = {"id": entry_id, "type": typ, "date": date}
        if start:
            entry["start"] = start.strftime("%Y-%m-%d %H:%M")
            if end:
                entry["end"] = end.strftime("%Y-%m-%d %H:%M")
            if not until and not s.get("keep"):   # nach dem Event von selbst ausblenden
                until = ((end or start + dt.timedelta(hours=3)).date() + dt.timedelta(days=1)).isoformat()
        if until:
            entry["until"] = until
        if s.get("pinned"):
            entry["pinned"] = True

        if s.get("image"):
            make_image(request(f"?id={sid}&image=1", raw=True, limit=6 * 1024 * 1024), image_file)
            entry["image"] = f"images/sub-{sid}.jpg"
        else:
            if os.path.exists(image_file):
                os.remove(image_file)
            entry["image"] = DEFAULT_IMAGE.get(typ, "images/launcher-updates-v2.jpg")

        entry["title"] = {lang: title}
        entry["text"] = {lang: text}
        if link:
            entry["link"] = link
        entry["translate"] = lang
        if pos is None:
            items.insert(0, entry)
        else:
            items[pos] = entry

    with open(FEED, "w", encoding="utf-8") as f:
        json.dump(feed, f, ensure_ascii=False, indent=2)
        f.write("\n")
    with open(os.environ.get("GITHUB_OUTPUT", os.devnull), "a", encoding="utf-8") as out:
        out.write("title=" + title.replace("\n", " ")[:80] + "\n")
    print(f"{action} {entry_id}: ok")


if __name__ == "__main__":
    main()
