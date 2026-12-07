"""Tages-Mischungen für Solitär festlegen und an die Support-Seite schicken.

Gleicher Löser wie im Launcher (ROECommunityLauncher/Games/KlondikeSolver.cs): Für jeden Tag wird ab
yyMMdd * 100 die erste Mischung genommen, die der Löser innerhalb von 150 000 Knoten löst. Die Support-Seite
speichert einen Tag nur einmal, damit alle Spieler dieselben Karten behalten.

Umgebung: SUPPORT_URL, SUPPORT_KEY. Ohne Schlüssel passiert nichts.
"""
import json
import os
import sys
import urllib.request

sys.setrecursionlimit(100000)
M = 0xFFFFFFFF
LIMIT = 150000
TRIES = 80


def rng(seed):
    s = [seed & M]

    def f():
        s[0] = (s[0] + 0x6D2B79F5) & M
        t = s[0]
        t = ((t ^ (t >> 15)) * (t | 1)) & M
        t = (t ^ ((t + ((t ^ (t >> 7)) * (t | 61))) & M)) & M
        return ((t ^ (t >> 14)) & M) / 4294967296.0
    return f


def deal(seed):
    r = rng(seed)
    d = list(range(1, 53))
    for i in range(51, 0, -1):
        j = int(r() * (i + 1))
        d[i], d[j] = d[j], d[i]
    tab, p = [], 0
    for c in range(7):
        col = []
        for i in range(c + 1):
            col.append(d[p] if i == c else -d[p])
            p += 1
        tab.append(col)
    return tab, d[p:]


def suit(i): return (abs(i) - 1) // 13
def rank(i): return (abs(i) - 1) % 13 + 1
def red(i): return suit(i) in (1, 2)
def canf(F, i): return F[suit(i)] == rank(i) - 1


def safe(F, i):
    r = rank(i)
    if r <= 2:
        return True
    m = min(F[f] for f in range(4) if (f in (1, 2)) != red(i))
    return r <= m + 2


def reveal(c):
    if c and c[-1] < 0:
        c[-1] = -c[-1]


def auto(T, L, F):
    mv = True
    while mv:
        mv = False
        for c in T:
            if c and c[-1] > 0 and canf(F, c[-1]) and safe(F, c[-1]):
                F[suit(c[-1])] += 1
                c.pop()
                reveal(c)
                mv = True
        for i in range(len(L) - 1, -1, -1):
            if canf(F, L[i]) and safe(F, L[i]):
                F[suit(L[i])] += 1
                L.pop(i)
                mv = True


def key(T, L, F):
    return "/".join(sorted(",".join(map(str, c)) for c in T)) + "#" + ",".join(map(str, sorted(L))) + "#" + ",".join(map(str, F))


def fits(d, i):
    return d[-1] > 0 and red(d[-1]) != red(i) and rank(d[-1]) == rank(i) + 1


def search(T, L, F, seen, cnt):
    auto(T, L, F)
    if sum(F) == 52 or (not L and all(x > 0 for c in T for x in c)):
        return True
    cnt[0] += 1
    k = key(T, L, F)
    if cnt[0] > LIMIT or k in seen:
        return False
    seen.add(k)

    def cp(): return [list(c) for c in T], list(L), list(F)
    for c in range(7):
        col = T[c]
        if col and col[-1] > 0 and canf(F, col[-1]):
            t, l, f = cp()
            i = t[c].pop()
            f[suit(i)] += 1
            reveal(t[c])
            if search(t, l, f, seen, cnt):
                return True
    for c in range(7):
        col = T[c]
        fi = next((k for k, x in enumerate(col) if x > 0), -1)
        if fi < 0:
            continue
        i = col[fi]
        for t_ in range(7):
            if t_ == c:
                continue
            d = T[t_]
            ok = (rank(i) == 13 and fi > 0) if not d else fits(d, i)
            if not ok:
                continue
            t, l, f = cp()
            mv = t[c][fi:]
            del t[c][fi:]
            reveal(t[c])
            t[t_] += mv
            if search(t, l, f, seen, cnt):
                return True
            if not d:
                break
    for ix in range(len(L)):
        i = L[ix]
        if canf(F, i):
            t, l, f = cp()
            l.pop(ix)
            f[suit(i)] += 1
            if search(t, l, f, seen, cnt):
                return True
        for t_ in range(7):
            d = T[t_]
            ok = rank(i) == 13 if not d else fits(d, i)
            if not ok:
                continue
            t, l, f = cp()
            l.pop(ix)
            t[t_].append(i)
            if search(t, l, f, seen, cnt):
                return True
            if not d:
                break
    for c in range(7):
        col = T[c]
        fi = next((k for k, x in enumerate(col) if x > 0), -1)
        if fi < 0:
            continue
        for ii in range(fi + 1, len(col)):
            if not canf(F, col[ii - 1]):
                continue
            i = col[ii]
            for t_ in range(7):
                d = T[t_]
                if t_ == c or not d or not fits(d, i):
                    continue
                t, l, f = cp()
                mv = t[c][ii:]
                del t[c][ii:]
                t[t_] += mv
                if search(t, l, f, seen, cnt):
                    return True
    return False


def solvable(seed):
    T, L = deal(seed)
    return search(T, list(L), [0, 0, 0, 0], set(), [0])


def first_solvable(day):
    base = int(day[2:]) * 100
    for k in range(TRIES):
        if solvable(base + k):
            return base + k
    return base


def post(url, key, body):
    req = urllib.request.Request(url, data=json.dumps(body).encode(), method="POST", headers={
        "Content-Type": "application/json", "Authorization": "Bearer " + key, "X-Ingest-Key": key, "User-Agent": "roe-solitaire-seeds"})
    with urllib.request.urlopen(req, timeout=20) as r:
        return json.loads(r.read(4096).decode("utf-8"))


def main():
    key = os.environ.get("SUPPORT_KEY", "")
    if not key:
        print("SUPPORT_KEY fehlt, keine Tages-Mischungen.")
        return
    url = (os.environ.get("SUPPORT_URL") or "https://www.void-creation.de/roe-support").rstrip("/") + "/api/solitaire-seeds.php"
    try:
        days = post(url, key, {"action": "missing"}).get("days", [])
        for day in days:
            seed = first_solvable(day)
            print("Solitär", day, "→", seed, post(url, key, {"action": "set", "day": day, "seed": seed}))
    except Exception as ex:  # Komfort-Funktion: Fehler nicht als Abbruch werten
        print("::warning::Solitär-Mischungen nicht gesetzt:", ex)


if __name__ == "__main__":
    main()
