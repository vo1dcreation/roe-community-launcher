"""Holt Antworten der Spieler aus dem Support-Postfach (IMAP) und liefert sie an die Support-Seite.

Nur ungelesene Mails mit einer Ticketnummer (RoE-XXXXXX) im Betreff werden angesehen, und zwar ohne sie
als gelesen zu markieren. Erst wenn die Support-Seite die Antwort übernommen hat (Absender = Kontaktadresse
des Tickets), wird die Mail als gelesen markiert. Alles andere bleibt unverändert im Postfach.

Umgebung: MAIL_HOST (Standard imap.strato.de), MAIL_USER, MAIL_PASSWORD, SUPPORT_URL, SUPPORT_KEY.
Ohne Zugangsdaten passiert nichts.
"""
import email
import email.policy
import email.utils
import html
import imaplib
import json
import os
import re
import urllib.request

TICKET = re.compile(r"\bRoE-[A-Z0-9]{6}\b", re.I)


def text_of(msg):
    plain, rich = None, None
    for part in msg.walk() if msg.is_multipart() else [msg]:
        if part.get_content_maintype() == "multipart" or part.get_filename():
            continue
        try:
            content = part.get_content()
        except Exception:
            continue
        if part.get_content_type() == "text/plain" and plain is None:
            plain = content
        elif part.get_content_type() == "text/html" and rich is None:
            rich = content
    if plain is not None:
        return plain
    if rich is not None:
        rich = re.sub(r"(?is)<(script|style).*?</\1>", "", rich)
        rich = re.sub(r"(?i)<br\s*/?>|</p>|</div>", "\n", rich)
        return html.unescape(re.sub(r"<[^>]+>", "", rich))
    return ""


def main():
    user, password = os.environ.get("MAIL_USER", ""), os.environ.get("MAIL_PASSWORD", "")
    key = os.environ.get("SUPPORT_KEY", "")
    if not (user and password and key):
        print("Postfach-Zugang fehlt, nichts zu tun.")
        return
    host = os.environ.get("MAIL_HOST") or "imap.strato.de"
    url = (os.environ.get("SUPPORT_URL") or "https://www.void-creation.de/roe-support").rstrip("/") + "/api/mail-ingest.php"

    with imaplib.IMAP4_SSL(host, 993, timeout=30) as box:
        box.login(user, password)
        box.select("INBOX")
        typ, data = box.uid("search", None, "UNSEEN", "SUBJECT", "RoE-")
        uids = data[0].split() if typ == "OK" and data and data[0] else []
        mails = []
        for uid in uids[:50]:
            typ, parts = box.uid("fetch", uid, "(BODY.PEEK[])")
            if typ != "OK" or not parts or not isinstance(parts[0], tuple):
                continue
            msg = email.message_from_bytes(parts[0][1], policy=email.policy.default)
            subject = str(msg.get("Subject", ""))
            sender = email.utils.parseaddr(str(msg.get("From", "")))[1].lower()
            if not TICKET.search(subject) or sender == user.lower():
                continue   # keine Ticketnummer oder eigene Mail (z. B. Hinweis an das Team)
            mails.append({"uid": uid.decode(), "message_id": str(msg.get("Message-ID", "")), "from": sender,
                          "subject": subject, "date": str(msg.get("Date", "")), "text": text_of(msg)[:20000]})
        if not mails:
            print("Keine neuen Antworten.")
            return

        req = urllib.request.Request(url, data=json.dumps({"mails": mails}).encode(), method="POST", headers={
            "Content-Type": "application/json", "Authorization": "Bearer " + key, "X-Ingest-Key": key,
            "User-Agent": "roe-support-mail"})
        with urllib.request.urlopen(req, timeout=30) as r:
            result = json.load(r)
        for item in result.get("results", []):
            print(item.get("uid"), item.get("result"), item.get("ticket", ""))
            if item.get("result") in ("stored", "duplicate"):
                box.uid("store", item["uid"].encode(), "+FLAGS", "(\\Seen)")


if __name__ == "__main__":
    try:
        main()
    except Exception as ex:   # Postfach oder Seite kurz nicht erreichbar: nächster Lauf in 15 Minuten
        print("::warning::Antworten per E-Mail nicht abgeholt:", ex)
