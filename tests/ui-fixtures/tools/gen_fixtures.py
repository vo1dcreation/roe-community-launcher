#!/usr/bin/env python3
"""Erzeugt tests/ui-fixtures (nur Beispieldaten, erfundene Namen). Aufruf: gen_fixtures.py <ziel>"""
import json, os, sys, random, math, zlib
from datetime import datetime, timezone
from PIL import Image, ImageDraw, ImageFont

OUT = os.path.abspath(sys.argv[1])
BASE = int(datetime(2026, 12, 18, 12, 0, tzinfo=timezone.utc).timestamp())
FUT = int(datetime(2035, 6, 1, 18, 0, tzinfo=timezone.utc).timestamp())
ME = "Testpilot"
RIVAL = "Rival_Fox"
random.seed(7)

def path(*p):
    f = os.path.join(OUT, *p)
    os.makedirs(os.path.dirname(f), exist_ok=True)
    return f

def wjson(rel, obj, one_line=False, prefix=""):
    f = path(*rel.split("/"))
    if one_line:
        s = prefix + json.dumps(obj, ensure_ascii=False, separators=(",", ":")) + "\n"
    else:
        s = prefix + json.dumps(obj, ensure_ascii=False, indent=2) + "\n"
    open(f, "w", encoding="utf-8", newline="\n").write(s)

def wtext(rel, s):
    open(path(*rel.split("/")), "w", encoding="utf-8", newline="\n").write(s)

def L(de, en, zh, ru, ar):
    return {"de": de, "en": en, "zh": zh, "ru": ru, "ar": ar}

# ---------------------------------------------------------------- Bilder
FONT = None
for cand in ["/usr/share/fonts/truetype/google-fonts/ofl/opensans/OpenSans[wdth,wght].ttf",
             "/usr/share/fonts/opentype/inter/InterDisplay-Medium.otf"]:
    if os.path.exists(cand):
        FONT = cand
        break

def font(size):
    try:
        return ImageFont.truetype(FONT, size) if FONT else ImageFont.load_default(size)
    except Exception:
        return ImageFont.load_default()

def gradient(w, h, c1, c2, c3=None):
    im = Image.new("RGB", (w, h))
    px = im.load()
    for y in range(h):
        for x in range(w):
            t = (x / w * 0.6 + y / h * 0.4)
            if c3 is None:
                c = tuple(int(c1[i] + (c2[i] - c1[i]) * t) for i in range(3))
            elif t < 0.5:
                u = t * 2
                c = tuple(int(c1[i] + (c2[i] - c1[i]) * u) for i in range(3))
            else:
                u = (t - 0.5) * 2
                c = tuple(int(c2[i] + (c3[i] - c2[i]) * u) for i in range(3))
            px[x, y] = c
    return im

def decorate(im, seed, label=None, lsize=48):
    r = random.Random(seed)
    d = ImageDraw.Draw(im, "RGBA")
    w, h = im.size
    for _ in range(9):
        cx, cy = r.randint(0, w), r.randint(0, h)
        rad = r.randint(min(w, h) // 8, min(w, h) // 3)
        col = (r.randint(120, 255), r.randint(120, 255), r.randint(120, 255), r.randint(30, 70))
        d.ellipse([cx - rad, cy - rad, cx + rad, cy + rad], fill=col)
    if label:
        f = font(lsize)
        d.text((w // 2, h // 2), label, font=f, fill=(255, 255, 255, 235), anchor="mm")
    return im

def save_png(rel, im, colors=None):
    f = path(*rel.split("/"))
    if colors:
        im = im.quantize(colors=colors, method=Image.Quantize.MEDIANCUT)
    im.save(f, "PNG", optimize=True)

def save_jpg(rel, im):
    im.save(path(*rel.split("/")), "JPEG", quality=82)

# ---------------------------------------------------------------- Konstanten
NEWS = "http/raw.githubusercontent.com/vo1dcreation/roe-community-launcher/main/news"
SITE = "http/roelauncher.com"
SRV = "http/roe-os.de"

# ================================================================ News
news_items = [
    {
        "id": "ui-test-event", "type": "event", "date": "2026-12-12", "pinned": True,
        "start": "2030-05-18 20:00", "end": "2030-05-18 23:00",
        "image": "images/ui-test-event.png",
        "title": L("Testabend: Squad-Turnier mit Preisen", "Test night: squad tournament with prizes", "测试之夜：小队赛与奖品", "Тестовый вечер: командный турнир с призами", "ليلة اختبار: بطولة فرق مع جوائز"),
        "text": L("Wir spielen gemeinsam auf ROE-OS. Es gibt Abzeichen für alle Teilnehmer und ein exklusives Titelbild für das Siegerteam.\n\n• Server: ROE-OS (roe-os.de)\n• Anmeldung über die Turnierseite\n• Der Countdown läuft auch im Launcher",
                  "We play together on ROE-OS. Every participant gets a badge, and the winning squad gets an exclusive banner.\n\n• Server: ROE-OS (roe-os.de)\n• Sign up on the tournament page\n• The countdown also runs in the launcher",
                  "我们一起在 ROE-OS 上游玩。所有参赛者都能获得徽章，冠军小队还将获得专属横幅。\n\n• 服务器：ROE-OS (roe-os.de)\n• 在赛事页面报名\n• 启动器中也会显示倒计时",
                  "Играем вместе на ROE-OS. Все участники получат значок, а победившая команда — эксклюзивный баннер.\n\n• Сервер: ROE-OS (roe-os.de)\n• Регистрация на странице турнира\n• Обратный отсчёт виден и в лаунчере",
                  "نلعب معًا على ROE-OS. يحصل كل مشارك على شارة، ويحصل الفريق الفائز على لافتة حصرية.\n\n• الخادم: ROE-OS (roe-os.de)\n• التسجيل من صفحة البطولة\n• العدّ التنازلي يظهر أيضًا في المشغّل"),
        "link": "https://discord.gg/ringofelysium?event=0",
    },
    {
        "id": "ui-test-patch", "type": "patch", "date": "2026-12-15",
        "image": "images/ui-test-patch.png",
        "title": L("Launcher-Update mit langem Titel, damit der Zeilenumbruch in der Kachel geprüft wird", "Launcher update with a deliberately long title to check line wrapping inside the tile", "带有较长标题的启动器更新，用于检查卡片中的换行", "Обновление лаунчера с намеренно длинным заголовком для проверки переноса строк в плитке", "تحديث المشغّل بعنوان طويل عمدًا لاختبار التفاف الأسطر داخل البطاقة"),
        "text": L("Neu:\n• Seite „Turniere“\n• Check-in mit einem Klick\n• Abwesend-Status in der Freundesliste\n\nBehoben:\n• Rangliste lädt wieder zuverlässig\n• Umbenennungen im Spiel werden übernommen",
                  "New:\n• Tournaments page\n• One-click check-in\n• Away status in the friends list\n\nFixed:\n• Leaderboard loads reliably again\n• In-game renames are picked up",
                  "新增：\n• 赛事页面\n• 一键签到\n• 好友列表中的离开状态\n\n修复：\n• 排行榜重新稳定加载\n• 游戏内改名会被同步",
                  "Новое:\n• Страница «Турниры»\n• Чек-ин в один клик\n• Статус «отошёл» в списке друзей\n\nИсправлено:\n• Таблица лидеров снова загружается стабильно\n• Переименования в игре подхватываются",
                  "جديد:\n• صفحة البطولات\n• تأكيد الحضور بنقرة واحدة\n• حالة «بعيد» في قائمة الأصدقاء\n\nتم الإصلاح:\n• تحميل لوحة الصدارة بشكل موثوق\n• اعتماد تغيير الأسماء داخل اللعبة"),
        "link": "https://github.com/vo1dcreation/roe-community-launcher/releases",
    },
    {
        "id": "ui-test-maintenance", "type": "maintenance", "date": "2026-12-05",
        "title": L("Wartung am Samstag", "Maintenance on Saturday", "周六维护", "Обслуживание в субботу", "صيانة يوم السبت"),
        "text": L("Der Server wird am Samstag kurz neu gestartet. Laufende Matches enden vorher.", "The server restarts briefly on Saturday. Running matches end beforehand.", "服务器将在周六短暂重启，进行中的比赛会提前结束。", "В субботу сервер ненадолго перезапустится. Текущие матчи завершатся заранее.", "سيُعاد تشغيل الخادم لفترة وجيزة يوم السبت وستنتهي المباريات الجارية قبل ذلك."),
    },
]
wjson(NEWS + "/news.json", {"version": 1, "items": news_items})
for name, (c1, c2, c3), lab in [("ui-test-event", ((20, 30, 70), (200, 90, 20), (255, 170, 40)), "EVENT"),
                                 ("ui-test-patch", ((10, 60, 70), (30, 120, 150), (120, 200, 190)), "PATCH")]:
    im = decorate(gradient(960, 540, c1, c2, c3), zlib.crc32(name.encode()) & 0xffff, lab, 96)
    save_png(NEWS + f"/images/{name}.png", im, 48)

# ================================================================ Spieler
AV = ["neon_visier", "schiel_schleim", "hornkobold", "minzgeist", "chaos_alien", "glitch_schaedel", "raumfahrer", "feuergeist",
      "pilzhueter", "einaugen_narr", "eisritter", "sonnenroboter", "pixelphantom", "robo_oktopus", "mutantenfrosch", "blitz_ninja",
      "marshmallow_geist", "kristallwolf", "goblin_mechaniker", "wolkenengel", "aufzieh_ente", "glitch_tv", "schattenkoenigin", "axolotl_pilot"]
LONG = "Hyperion_Vanguard_of_Frozen_Peak"
assert len(LONG) == 32
ARABIC = "فارس_الشمال"
CHINESE = "北境猎手"
# (Name, Wertung, Kills, Überleben)
PLAYERS = [
    ("Eisfuchs", 2874, 1432, 610), ("Graupelhexe", 2810, 1210, 702), (RIVAL, 2755, 1688, 455), ("Sturmlaeufer", 2690, 990, 801),
    (CHINESE, 2644, 1105, 640), (LONG, 2601, 870, 733), ("Kaltwasser", 2549, 1320, 512), (ME, 2488, 905, 590),
    ("Pixel_Piratin", 2412, 760, 688), ("OlgaTheWolf", 2377, 1040, 470), (ARABIC, 2330, 615, 655), ("Zephyr_Nine", 2284, 889, 431),
    ("DosenDrache", 2219, 702, 520), ("Mondscheinsonate", 2150, 540, 599), ("Little_Owl", 2088, 433, 410),
]
assert len(PLAYERS) == 15

def lb_rows(metric):
    idx = {"rating": 1, "kills": 2, "survival": 3}[metric]
    order = sorted(PLAYERS, key=lambda p: -p[idx])
    rows = []
    for i, p in enumerate(order, 1):
        rows.append({"rank": i, "name": p[0], "value": p[idx], "rating": p[1], "kill": p[2], "survival": p[3],
                     "badge": {1: "gold", 2: "silver", 3: "bronze"}.get(i, "")})
    return rows

API = SRV + "/api/public/v1"
wjson(API + ".json", {
    "regions": [{"region": "eu", "name": "Europe"}, {"region": "na", "name": "North America"}],
    "leaderboard": {"teams": ["solo", "squad"], "views": ["tpp", "fpp"], "sorts": ["rating", "kills", "survival"],
                    "seasons": ["current", "previous"], "season_length": 30},
})
for metric in ["rating", "kills", "survival"]:
    wjson(API + f"/leaderboard__sort={metric}.json", {
        "updated": BASE, "total": len(PLAYERS), "season": {"start": BASE - 12 * 86400},
        "rows": lb_rows(metric)})
for p in PLAYERS:
    nm = p[0]
    safe = "".join(c if (c.isalnum() or c in "._-") else "_" for c in nm)
    row = [r for r in lb_rows("rating") if r["name"] == nm][0]
    wjson(API + f"/leaderboard/player__name={safe}.json", {"player": row})

# ---- Live-Matches
wjson(API + "/matches.json", {
    "updated": BASE, "running": True, "players_online": 43,
    "regions": [
        {"region": "eu", "name": "Europe", "up": True, "online": 31, "searching": 5,
         "matches": [
             {"mode_title": "Normal", "map_title": "Dione", "team": "solo", "view": "tpp", "players": 60, "alive": 34, "bots": 20, "bots_alive": 11,
              "elapsed_seconds": 707.0, "zone_stage": {"stage": 5, "last_stage": 9, "next_closing_seconds": 152}},
             {"mode_title": "Normal", "map_title": "Europa", "team": "squad", "view": "fpp", "players": 40, "alive": 9, "bots": 0, "bots_alive": 0,
              "elapsed_seconds": 1320, "zone_stage": {"stage": 8, "last_stage": 9, "next_closing_seconds": 41}},
             {"custom": True, "name": "Testabend Scrim #2", "mode_title": "Normal", "map_title": "Dione", "team": "squad", "view": "tpp",
              "players": 24, "alive": 24, "bots": 0, "bots_alive": 0, "elapsed_seconds": 95},
             {"private": True, "custom": True},
             {"mode_title": "Normal", "map_title": "Dione", "team": "duo", "view": "tpp", "players": 50, "alive": 41, "bots": 12, "bots_alive": 9, "elapsed_seconds": 188,
              "zone_stage": {"stage": 2, "last_stage": 9, "next_closing_seconds": 64}},
             {"mode_title": "Normal", "map_title": "Dione", "team": "squad", "view": "tpp", "players": 60, "alive": 52, "bots": 8, "bots_alive": 7, "elapsed_seconds": 143},
             {"mode_title": "Normal", "map_title": "Europa", "team": "solo", "view": "fpp", "players": 48, "alive": 12, "bots": 30, "bots_alive": 3, "elapsed_seconds": 1015},
             {"mode_title": "Normal", "map_title": "Europa", "team": "duo", "view": "fpp", "players": 32, "alive": 27, "bots": 0, "bots_alive": 0, "elapsed_seconds": 260},
             {"mode_title": "Normal", "map_title": "Dione", "team": "solo", "view": "fpp", "players": 24, "alive": 5, "bots": 6, "bots_alive": 1, "elapsed_seconds": 1204},
             {"mode_title": "Normal", "map_title": "Europa", "team": "squad", "view": "tpp", "players": 20, "alive": 18, "bots": 0, "bots_alive": 0, "elapsed_seconds": 75},
             {"mode": "training", "mode_title": "Training", "map_title": "Dione", "team": "solo", "view": "tpp", "players": 30, "alive": 21, "bots": 29, "bots_alive": 20, "elapsed_seconds": 310},
             {"mode": "training", "mode_title": "Training", "map_title": "Europa", "team": "duo", "view": "fpp", "players": 24, "alive": 9, "bots": 22, "bots_alive": 8, "elapsed_seconds": 640},
             {"mode": "training", "mode_title": "Training", "map_title": "Dione", "team": "squad", "view": "fpp", "players": 16, "alive": 14, "bots": 12, "bots_alive": 11, "elapsed_seconds": 52},
             {"custom": True, "name": "Clan Night", "mode_title": "Normal", "map_title": "Europa", "team": "duo", "view": "fpp", "players": 18, "alive": 7, "bots": 0, "bots_alive": 0, "elapsed_seconds": 830},
             {"custom": True, "name": "Snipers only", "mode_title": "Normal", "map_title": "Dione", "team": "solo", "view": "tpp", "players": 14, "alive": 11, "bots": 0, "bots_alive": 0, "elapsed_seconds": 205},
         ],
         "open_rooms": [
             {"mode_title": "Normal", "map_title": "Dione", "queue": "solo-tpp", "players": 38, "capacity": 60, "state": "starting", "starts_in_seconds": 24},
             {"mode_title": "Normal", "map_title": "Europa", "queue": "squad-fpp", "players": 12, "capacity": 40, "state": "waiting"},
             {"mode_title": "Normal", "map_title": "Europa", "queue": "solo-fpp", "players": 9, "capacity": 60, "state": "waiting"},
         ],
         "custom_rooms": [
             {"name": "Anfaenger willkommen", "mode_title": "Normal", "map_title": "Dione", "team": "duo", "view": "tpp", "players": 6, "capacity": 20, "bots": True},
             {"private": True},
             {"name": "Freitagsrunde", "mode_title": "Normal", "map_title": "Europa", "team": "squad", "view": "fpp", "players": 11, "capacity": 40},
         ],
         "queues": [
             {"queue": "solo-tpp", "searching": 2, "longest_wait_seconds": 35},
             {"queue": "squad-fpp", "searching": 2, "longest_wait_seconds": 118},
             {"queue": "duo-tpp", "searching": 1, "longest_wait_seconds": 136},
             {"queue": "training-fpp", "searching": 0, "mode": "training", "training": True, "longest_wait_seconds": 0},
         ]},
        {"region": "na", "name": "North America", "up": True, "online": 12, "searching": 1,
         "matches": [{"mode_title": "Normal", "map_title": "Europa", "team": "solo", "view": "fpp", "players": 30, "alive": 17, "bots": 10, "bots_alive": 4,
                      "elapsed_seconds": 512, "zone_stage": {"stage": 4, "last_stage": 9, "next_closing_seconds": 75}}],
         "open_rooms": [], "custom_rooms": [], "queues": [{"queue": "solo-fpp", "searching": 1, "longest_wait_seconds": 12}]},
        {"region": "as", "name": "Asia", "up": False, "online": 0, "searching": 0, "matches": [], "open_rooms": [], "custom_rooms": [], "queues": []},
    ],
    # Matchmaking-Zeiten: eine läuft (bis in ferne Zukunft, mit FPP/TPP-Wechsel), eine zweite folgt
    "hours": [
        {"id": 1, "name": "EU FPP Squad MM", "region": "eu", "queue": "squad-fpp", "sized": True, "mode": "normal", "mode_title": "Normal",
         "players": 2, "players_auto": True, "searching": 3,
         "rotation_order": "rotate", "maps": [],
         "rotation": [{"map": "europa", "map_title": "Europa", "mode": "pirate", "mode_title": "Grand Adventure", "weight": 1},
                      {"map": "dione", "map_title": "Dione", "mode": "normal", "mode_title": "Normal", "weight": 1}],
         "running": {"from": 1797588000, "until": 2064333600},
         "coming": [{"from": 1797588000, "until": 2064333600}, {"from": 2064420000, "until": 2064438000}],
         "small": {"size": "duo", "below": 14},
         "views": [{"queue": "squad-fpp", "minutes": 90}, {"queue": "squad-tpp", "minutes": 60}],
         "view_change": {"at": 2064330000, "queue": "squad-tpp"}},
        {"id": 2, "name": "EU TPP Squad MM", "region": "eu", "queue": "squad-tpp", "sized": True, "mode": "normal", "mode_title": "Normal",
         "players": 2, "players_auto": True, "searching": 0,
         "rotation_order": "rotate", "maps": [],
         "rotation": [{"map": "europa", "map_title": "Europa", "mode": "pirate", "mode_title": "Grand Adventure", "weight": 1},
                      {"map": "dione", "map_title": "Dione", "mode": "normal", "mode_title": "Normal", "weight": 1}],
         "running": None,
         "coming": [{"from": 2064506400, "until": 2064520800}],
         "small": {"size": "duo", "below": 14}, "views": None, "view_change": None},
    ]})

# ---- Turniere (öffentliche Liste und eigene Anmeldungen)
# Ohne scope: enthält beendete Turniere (Start in ferner Zukunft, damit die 30-Tage-Grenze die Testdaten nie ausblendet)
wjson(API + "/tournaments.json", {"tournaments": [{'id': 90, 'name': 'Back From Ashes Duo Cup', 'organizer': 'Pixel_Piratin', 'state': 'finished', 'start_at': 2064333600, 'team_size': 2, 'region': 'eu', 'plan': {'matches': 6}, 'entries': 16, 'max_entries': 30, 'signup_open': False, 'description': 'Info on discord', 'page_url': '/t/duo-cup', 'winners': [{'name': 'big snow club', 'tag': 'BSC'}]}, {'id': 89, 'name': 'Solo Winterabend', 'organizer': 'Team Nordlicht', 'state': 'finished', 'start_at': 2064247200, 'team_size': 1, 'region': 'na', 'plan': {'matches': 3}, 'entries': 24, 'max_entries': 60, 'signup_open': False, 'description': '', 'page_url': '/t/solo', 'winners': [{'name': 'Hyperion_Vanguard_of_Frozen_Peak', 'tag': ''}, {'name': 'Rival_Fox', 'tag': 'RF'}]}]})
wjson(API + "/tournaments__scope=listed.json", {"tournaments": [
    {"id": 101, "name": "Testabend Squad Cup", "organizer": "Team Nordlicht", "state": "checkin", "start_at": FUT, "team_size": 4, "region": "eu",
     "plan": {"matches": 5}, "entries": 14, "waiting": 2, "max_entries": 16, "signup_open": False,
     "checkin": {"opens_at": BASE - 3600, "closes_at": FUT},
     "description": "Fünf Runden Squad TPP auf Dione. Check-in bis zehn Minuten vor Beginn.\nFive rounds of squad TPP on Dione.",
     "page_url": "/tournaments/101", "ics_url": "/tournaments/101.ics"},
    {"id": 102, "name": "Duo Sommerliga mit sehr langem Turniernamen für den Umbruchtest", "organizer": "Pixel_Piratin", "state": "open", "start_at": FUT + 7 * 86400,
     "team_size": 2, "region": "eu", "plan": {"matches": 8}, "entries": 9, "waiting": 0, "max_entries": 32, "signup_open": True,
     "description": "Offene Anmeldung für alle Spieler.", "page_url": "/tournaments/102", "ics_url": "/tournaments/102.ics"},
    {"id": 103, "name": "北境杯 / Nordcup", "organizer": CHINESE, "state": "running", "start_at": BASE - 7200, "team_size": 1, "region": "na",
     "plan": {"matches": 3}, "entries": 24, "waiting": 0, "max_entries": 24, "signup_open": False,
     "description": "", "page_url": "/tournaments/103", "ics_url": ""},
]})
wjson(SRV + "/api/launcher/v1/checkins.json", {"next_poll": 300, "signed_up": [
    {"tournament": {"id": 101, "name": "Testabend Squad Cup", "state": "checkin", "start_at": FUT, "team_size": 4},
     "entry": {"id": 5001, "name": "Frostbyte Squad", "state": "signed_up"},
     "opens_at": BASE - 3600, "closes_at": FUT - 600, "page_url": "https://roe-os.de/tournaments/101",
     "checked_in": False, "can_check_in": True, "check_in_reason": "open", "role": "captain"}]})

# ================================================================ Support-Seite
# ---- Streams
streams = [
    ("frostbyte_tv", "Frostbyte", "Ranglistenjagd auf Platz 1: heute nur Squad FPP, Fragen im Chat willkommen", 214, "de", -2.5, (30, 70, 120)),
    ("nordlicht_live", "Nordlicht", "Duo Cup Training mit Zuschauern", 88, "en", -1.2, (20, 110, 90)),
    ("pixelpiratin", "Pixelpiratin", "Solo-Runden bis zum Sonnenaufgang · extra langer Titel zum Prüfen des Zeilenumbruchs in der Kachel, bitte nicht kürzen", 41, "en", -4, (110, 50, 120)),
    ("beishan_zhibo", "北境猎手", "每日排位赛，欢迎围观", 23, "zh", -0.6, (140, 40, 40)),
    ("dosendrache_ru", "Дракон из банки", "Тренировка перед турниром", 9, "ru", -0.3, (90, 90, 30)),
]
sj = []
for login, name, title, viewers, lang, hrs, col in streams:
    started = datetime.fromtimestamp(BASE + int(hrs * 3600), timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
    sj.append({"login": login, "name": name, "title": title, "viewers": viewers, "lang": lang, "started": started, "thumb": f"cache/twitch/{login}.jpg?v={BASE}"})
    im = decorate(gradient(440, 248, col, (20, 24, 40), (200, 140, 60)), zlib.crc32(login.encode()) & 0xffff, login[:10], 30)
    save_jpg(SITE + f"/cache/twitch/{login}.jpg", im)
wjson(SITE + "/api/streams.php.json", {"streams": sj})

# ---- FAQ
faq = [
    (1, "start", L("Das Spiel startet nicht. Was kann ich tun?", "The game does not start. What can I do?", "游戏无法启动，我该怎么办？", "Игра не запускается. Что делать?", "اللعبة لا تعمل. ماذا أفعل؟"),
     L("Prüfe zuerst, ob Europa_Client.exe im gewählten Ordner liegt, und starte den Launcher neu.", "First check that Europa_Client.exe exists in the selected folder, then restart the launcher.",
       "请先确认所选文件夹中存在 Europa_Client.exe，然后重启启动器。", "Сначала проверьте, что Europa_Client.exe лежит в выбранной папке, и перезапустите лаунчер.", "تحقق أولًا من وجود Europa_Client.exe في المجلد المحدد ثم أعد تشغيل المشغّل.")),
    (2, "connection", L("Ich komme nicht auf den Server.", "I cannot reach the server.", "我无法连接服务器。", "Я не могу подключиться к серверу.", "لا أستطيع الوصول إلى الخادم."),
     L("Öffne die Seite „Transparenz“ und starte die Diagnose. Sie prüft Namensauflösung, Ping und die Ports 8001 und 8002.", "Open the Transparency page and run the diagnostics. It checks name resolution, ping and ports 8001 and 8002.",
       "打开“透明度”页面并运行诊断，它会检查域名解析、延迟以及 8001 和 8002 端口。", "Откройте страницу «Прозрачность» и запустите диагностику: она проверит DNS, пинг и порты 8001 и 8002.", "افتح صفحة «الشفافية» وشغّل التشخيص؛ فهو يفحص تحليل الأسماء والاستجابة والمنفذين 8001 و8002.")),
    (3, "voice", L("Der Sprachchat funktioniert nicht.", "Voice chat does not work.", "语音聊天无法使用。", "Голосовой чат не работает.", "الدردشة الصوتية لا تعمل."),
     L("Aktiviere den Sprachchat im Launcher und starte das Spiel darüber neu.", "Enable voice chat in the launcher and restart the game through it.", "在启动器中启用语音聊天，并通过启动器重新启动游戏。", "Включите голосовой чат в лаунчере и перезапустите игру через него.", "فعّل الدردشة الصوتية في المشغّل وأعد تشغيل اللعبة من خلاله.")),
    (4, "account", L("Wie ändere ich meinen Namen?", "How do I change my name?", "如何更改名称？", "Как изменить имя?", "كيف أغيّر اسمي؟"),
     L("Benenne dich im Spiel um. Der Launcher übernimmt den neuen Namen automatisch.", "Rename yourself in the game. The launcher picks up the new name automatically.", "在游戏中改名，启动器会自动同步新名称。", "Переименуйтесь в игре: лаунчер подхватит новое имя автоматически.", "غيّر اسمك داخل اللعبة وسيعتمد المشغّل الاسم الجديد تلقائيًا.")),
]
wjson(SITE + "/api/faq.php.json", {"items": [{"id": i, "category": c, "q": q, "a": a} for i, c, q, a in faq]})

# ---- Karten (Hinweisbereich der Spielen-Seite)
wjson(SITE + "/api/cards.php.json", {"ok": True, "v": 1, "cards": [
    {"id": "c1-ab12cd", "type": "maintenance",
     "title": L("Wartung am Server", "Server maintenance", "服务器维护", "Обслуживание сервера", "صيانة الخادم"),
     "text": L("Etwa 30 Minuten kein Matchmaking.", "No matchmaking for about 30 minutes.", "约 30 分钟内无法匹配。", "Около 30 минут подбор недоступен.", "لا توجد مطابقة لنحو 30 دقيقة."),
     "button": L("MEHR", "MORE", "详情", "ПОДРОБНЕЕ", "المزيد"),
     "link": "https://roelauncher.com/status", "image": "", "from": BASE - 3600, "until": FUT, "at": FUT - 86400},
    {"id": "c2-cd34ef", "type": "event",
     "title": L("Community-Abend", "Community night", "社区之夜", "Вечер сообщества", "أمسية المجتمع"),
     "text": L("Alle zusammen in einem Custom-Spiel.", "Everyone in one custom game.", "大家一起玩一场自定义比赛。", "Все вместе в одной своей игре.", "الجميع في لعبة مخصصة واحدة."),
     "button": L("DISCORD", "DISCORD", "DISCORD", "DISCORD", "DISCORD"),
     "link": "https://discord.gg/roe", "image": "", "from": BASE - 3600, "until": FUT, "at": FUT},
], "hours": None})

# ---- Tickets
wjson(SITE + "/api/my-tickets.php.json", {"tickets": [
    {"ticket": "RoE-AB12CD", "created": "2026-12-15 18:30:12", "status": "answered", "category": "connection",
     "description": "Ich komme seit gestern Abend nicht mehr auf den Server, die Diagnose zeigt Port 8002 als blockiert.\nI cannot join the server since yesterday evening.",
     "answered": "2026-12-16 09:12:40",
     "answer": "Danke für die Meldung! Bitte prüfe, ob deine Firewall den Launcher blockiert, und teste es danach noch einmal. Wenn es weiter hakt, antworte einfach hier.\n\nThanks for the report! Please check whether your firewall blocks the launcher and try again.",
     "messages": [
         {"from": "team", "at": "2026-12-16T09:12:40Z", "text": "Danke für die Meldung! Bitte prüfe, ob deine Firewall den Launcher blockiert, und teste es danach noch einmal. Wenn es weiter hakt, antworte einfach hier.\n\nThanks for the report! Please check whether your firewall blocks the launcher and try again."},
         {"from": "you", "at": "2026-12-16T18:40:00Z", "text": "Die Firewall war es nicht, Port 8002 ist immer noch blockiert."}]},
    {"ticket": "RoE-XY98ZT", "created": "2026-12-18 07:05:00", "status": "open", "category": "voice",
     "description": "Sprachchat bleibt stumm, sobald ich in einer Squad-Lobby bin.", "answered": "", "answer": "", "messages": []},
    {"ticket": "RoE-QW45ER", "created": "2026-12-01 20:44:31", "status": "closed", "category": "feedback",
     "description": "Wunsch: Die Rangliste sollte nach Region filterbar sein.", "answered": "2026-12-02 11:00:00", "answer": "Das ist inzwischen eingebaut, viel Spaß!",
     "messages": [{"from": "team", "at": "2026-12-02T11:00:00Z", "text": "Das ist inzwischen eingebaut, viel Spaß!"}]},
]})

# ---- Roadmap
def rm(i, typ, status, title, body, author, score, comments, days, version="", my=0):
    return {"id": i, "type": typ, "status": status, "title": title, "body": body, "author": author, "score": score, "comments": comments,
            "created": BASE - days * 86400, "version": version, "my_vote": my}
RM = [
    rm(1, "idea", "open", "Replay viewer in the launcher", "It would be great to open recorded matches directly from the launcher instead of the web page.", "Eisfuchs", 42, 3, 9, "", 1),
    rm(2, "bug", "open", "Chat scrolls to the top when a new whisper arrives", "Steps: open a whisper, scroll up, wait for a new line. The view jumps to the oldest line.", "Graupelhexe", 17, 2, 4),
    rm(3, "idea", "planned", "Dark and light theme switch", "A light theme for daytime use. Keep the orange accent.", "Little_Owl", 31, 1, 20),
    rm(4, "idea", "progress", "Friend groups and party invites", "Create a party in the launcher and invite friends into the same lobby with one click. Include a very long description so the card has to wrap over several lines and we can see how the layout behaves with a wall of text in every language. " * 2, RIVAL, 58, 6, 30),
    rm(5, "idea", "planned", "Show my K/D history as a chart", "A small chart on the profile page per season.", "Kaltwasser", 12, 0, 12),
    rm(6, "bug", "done", "Leaderboard did not load over IPv6", "Fixed by racing IPv4 and IPv6.", "Sturmlaeufer", 24, 1, 40, "0.31.0"),
    rm(7, "idea", "done", "Show the ping next to the server name", "Done.", "Pixel_Piratin", 19, 0, 55, "0.30.1"),
    rm(9, "idea", "open", "Per-server notification settings", "Mute friend notifications on some servers only.", "Zephyr_Nine", 5, 0, 1),
    rm(10, "bug", "open", "Banner preview is cut off on small windows", "On a 1280x720 window the banner preview in the profile editor is cropped on the right.", "OlgaTheWolf", 3, 0, 1),
    rm(8, "idea", "open", "فكرة: دعم اللغة العربية في كل الصفحات", "من الجيد أن تظهر كل الصفحات من اليمين إلى اليسار.", ARABIC, 7, 1, 2),
]
def view(name):
    if name == "ideas":
        r = [x for x in RM if x["status"] == "open"]
    elif name == "roadmap":
        r = [x for x in RM if x["status"] in ("planned", "progress")]
    else:
        r = [x for x in RM if x["status"] == "done"]
    return sorted(r, key=lambda x: -x["score"])
counts = {"ideas": len(view("ideas")), "roadmap": len(view("roadmap")), "done": len(view("done"))}
for v in ["ideas", "roadmap", "done"]:
    wjson(SITE + f"/api/roadmap.php__action=list&view={v}.json", {"ok": True, "items": view(v), "counts": counts})
for x in RM:
    comments = [{"author": "Nordlicht_Team", "staff": True, "body": "Thanks, we have this on our list.", "created": BASE - 3 * 86400},
                {"author": "Kaltwasser", "staff": False, "body": "+1, would use this every day.", "created": BASE - 2 * 86400}][: min(2, x["comments"]) or 0]
    wjson(SITE + f"/api/roadmap.php__action=get&id={x['id']}.json", {"ok": True, "item": x, "comment_list": comments})

# ================================================================ Belohnungen
RW = [
    ("rw_duo_cup_player", "badge", 10, L("Duo-Cup-Teilnehmer", "Duo Cup Player", "双人杯选手", "Участник Duo Cup", "مشارك في كأس الثنائيات"),
     L("Beim Duo Cup mitgespielt.", "Played in the Duo Cup.", "参加过双人杯。", "Играл в Duo Cup.", "شارك في كأس الثنائيات."), (40, 90, 160)),
    ("rw_duo_cup_top3", "badge", 20, L("Duo Cup Top 3", "Duo Cup Top 3", "双人杯前三", "Duo Cup: топ-3", "أفضل 3 في كأس الثنائيات"),
     L("Unter den ersten drei beim Duo Cup.", "Finished in the top three of the Duo Cup.", "双人杯前三名。", "Вошёл в тройку лучших Duo Cup.", "ضمن أفضل ثلاثة في كأس الثنائيات."), (190, 140, 30)),
    ("rw_early_tester", "badge", 30, L("Früher Tester", "Early Tester", "早期测试员", "Ранний тестер", "مختبر مبكر"),
     L("Hat den Launcher früh getestet.", "Tested the launcher early on.", "很早就测试了启动器。", "Тестировал лаунчер на раннем этапе.", "اختبر المشغّل مبكرًا."), (60, 150, 90)),
    ("rw_banner_ember", "banner", 10, L("Glutfeld", "Ember Field", "余烬之野", "Поле углей", "حقل الجمر"),
     L("Exklusives Titelbild für Turniersieger.", "Exclusive banner for tournament winners.", "赛事冠军专属横幅。", "Эксклюзивный баннер для победителей турниров.", "لافتة حصرية لفائزي البطولات."), (200, 80, 20)),
    ("rw_banner_tide", "banner", 20, L("Gezeitenkante", "Tide Edge", "潮汐之缘", "Край прилива", "حافة المد"),
     L("Exklusives Titelbild für Teilnehmer.", "Exclusive banner for participants.", "参赛者专属横幅。", "Эксклюзивный баннер для участников.", "لافتة حصرية للمشاركين."), (20, 90, 150)),
    ("rw_avatar_golem", "avatar", 10, L("Steingolem", "Stone Golem", "石头傀儡", "Каменный голем", "غولم حجري"),
     L("Exklusiver Avatar für Turniersieger.", "Exclusive avatar for tournament winners.", "赛事冠军专属头像。", "Эксклюзивный аватар для победителей турниров.", "صورة رمزية حصرية لفائزي البطولات."), (110, 110, 120)),
]
rj = []
for rid, kind, order, title, hint, col in RW:
    ext = "png"
    rj.append({"id": rid, "kind": kind, "order": order, "title": title, "hint": hint, "image": f"assets/rewards/{rid}.{ext}", "v": "1"})
    if kind == "badge":
        im = Image.new("RGB", (128, 128), (14, 20, 30))
        d = ImageDraw.Draw(im)
        d.ellipse([8, 8, 120, 120], fill=col, outline=(255, 255, 255), width=4)
        d.polygon([(64, 28), (74, 54), (102, 56), (80, 74), (88, 100), (64, 84), (40, 100), (48, 74), (26, 56), (54, 54)], fill=(255, 255, 255))
        save_png(SITE + f"/assets/rewards/{rid}.png", im, 32)
    elif kind == "banner":
        im = decorate(gradient(1600, 400, (10, 14, 24), col, (255, 190, 80)), zlib.crc32(rid.encode()) & 0xffff)
        save_png(SITE + f"/assets/rewards/{rid}.png", im, 48)
    else:
        im = decorate(gradient(256, 256, (30, 30, 40), col, (200, 200, 210)), zlib.crc32(rid.encode()) & 0xffff, "G", 140)
        save_png(SITE + f"/assets/rewards/{rid}.png", im, 48)
wjson(SITE + "/api/rewards.php.json", {"rewards": rj})
OWNED = ["rw_duo_cup_player", "rw_early_tester", "rw_banner_tide"]

# ================================================================ Profile / Postfach / Avatare
def profile(name, **kw):
    p = {"name": name, "launcher": True, "country": "de", "bio": "", "banner": "", "langs": ["de", "en"], "links": {}, "mail": "all", "since": "2025-03-14", "badges": []}
    p.update(kw)
    return p
me = profile(ME, country="de", banner="roe_polarlicht", langs=["de", "en", "ar"],
             bio="Spiele am liebsten Squad TPP.\nGrüße gehen raus an die Testabend-Runde!\n\nI mostly play squad TPP.",
             links={"twitch": "testpilot_live", "youtube": "@testpilot", "discord": "testpilot"},
             badges=[{"id": "rw_duo_cup_player", "note": "Duo Cup 2026", "at": "2026-12-18"}, {"id": "rw_early_tester", "note": "", "at": "2025-04-01"}])
rival = profile(RIVAL, country="jp", banner="rw_banner_ember", langs=["en", "ja", "zh", "ru", "ar"], since="2024-11-02",
                bio="Top 3 im Duo Cup. Ich stream gelegentlich:\nhttps ist hier absichtlich kein Link.\n" + "Lange Biografie zum Prüfen des Umbruchs. " * 6,
                links={"twitch": "rival_fox_tv", "x": "rival_fox", "steam": "76561198000000000", "tiktok": "@rivalfox", "instagram": "rival.fox"},
                badges=[{"id": "rw_duo_cup_top3", "note": "Platz 3", "at": "2026-12-18"}, {"id": "rw_duo_cup_player", "note": "", "at": "2026-12-18"}, {"id": "rw_early_tester", "note": "", "at": "2025-04-01"}])
P = SITE + "/api/profile.php__action="
wjson(P + "me.json", {"ok": True, "profile": me, "unread": 3, "owned": OWNED})
wjson(P + f"get&player={ME}.json", {"ok": True, "profile": me, "solitaire": {"best_ms": 187000, "days": 12}})
wjson(P + f"get&player={RIVAL}.json", {"ok": True, "profile": rival, "solitaire": {"best_ms": 142500, "days": 31}})
wjson(P + "unread.json", {"ok": True, "unread": 3, "owned": OWNED})
wjson(P + "blocks.json", {"ok": True, "blocks": ["Spam_Bot_9000"]})
wjson(P + "inbox.json", {"ok": True,
    "mail": [
        {"id": 1, "from": "Eisfuchs", "body": "Hast du Lust auf eine Runde Squad heute Abend?", "at": "2026-12-18T19:42:00Z", "read": False, "reported": False},
        {"id": 2, "from": RIVAL, "body": "GG im Finale! Revanche nächste Woche? " + "Lange Nachricht, damit der Umbruch sichtbar wird. " * 4, "at": "2026-12-18T21:03:00Z", "read": False, "reported": False},
        {"id": 3, "from": ARABIC, "body": "مرحبًا! هل ترغب في اللعب معًا؟", "at": "2026-12-17T10:15:00Z", "read": False, "reported": False},
        {"id": 4, "from": "Graupelhexe", "body": "Danke fürs Teilen der Einstellungen!", "at": "2026-12-12T08:00:00Z", "read": True, "reported": False},
    ],
    "sent": [
        {"id": 10, "to": "Eisfuchs", "body": "Klar, ab 20 Uhr bin ich dabei.", "at": "2026-12-18T19:50:00Z", "read": True},
    ]})

av = {}
for i, p in enumerate(PLAYERS):
    av[p[0]] = {"id": AV[(i * 5 + 3) % len(AV)]}
av[RIVAL] = {"id": "rw_avatar_golem"}
av[ME] = {"id": "kristallwolf"}
wjson(SITE + "/api/avatar.php__action=get.json", {"ok": True, "discord": False, "avatars": av})

# ---- Solitär (Lounge, online)
wjson(SITE + "/api/solitaire.php__action=day.json", {"ok": True, "seed": 20261218})
wjson(SITE + "/api/solitaire.php__action=board.json", {"ok": True, "total": 4, "rows": [
    {"name": RIVAL, "ms": 142500, "moves": 96}, {"name": "Eisfuchs", "ms": 151200, "moves": 104}, {"name": ME, "ms": 187000, "moves": 121}, {"name": "Little_Owl", "ms": 245000, "moves": 158}],
    "me": {"rank": 3, "ms": 187000, "moves": 121}})
wjson(SITE + "/api/solitaire.php__action=who.json", {"ok": True, "playing": [{"name": "Eisfuchs", "since": BASE - 300}], "away": [{"name": "Kaltwasser"}]})

# ================================================================ Account-Dienst (eine Zeile je Datei)
def acc(cmd, line):
    assert "\n" not in line
    wtext(f"account/{cmd}.txt", line + "\n")
acc("INFO", "OK players=43 matches=5 waiting=5 restarting=0 queue.solo-tpp=2,35 queue.squad-fpp=2,118 queue.solo-fpp=1,12 name=ROE-OS")
acc("STATS", "OK 1,eu,31,4,4,Europe%20SERVER,up,solo-tpp:2;squad-fpp:2 2,na,12,1,1,North%20America%20SERVER,up,solo-fpp:1 3,as,0,0,0,Asia%20SERVER,down")
acc("VERSION", "OK min=1.0 current=1.1 friends=1 chat=1")
acc("ROLE", "OK public")
acc("NAME", f"OK {ME}")
friends = {"limit": 200, "friends": [
    {"name": "Eisfuchs", "state": "match", "room": "", "map_title": "Dione", "mode_title": "Squad FPP", "launcher": True, "custom": False},
    {"name": "Graupelhexe", "state": "lobby", "room": "", "map_title": "", "mode_title": "", "launcher": True, "custom": False},
    {"name": "Sturmlaeufer", "state": "room", "room": "Anfaenger willkommen", "map_title": "Dione", "mode_title": "Duo TPP", "launcher": False, "custom": True},
    {"name": "Kaltwasser", "state": "searching", "room": "", "map_title": "", "mode_title": "Solo TPP", "launcher": True, "custom": False},
    {"name": CHINESE, "state": "lobby", "room": "", "map_title": "", "mode_title": "", "launcher": True, "custom": False},
    {"name": "Pixel_Piratin", "state": "offline", "room": "", "map_title": "", "mode_title": "", "launcher": True, "custom": False},
    {"name": "Mondscheinsonate", "state": "offline", "room": "", "map_title": "", "mode_title": "", "launcher": False, "custom": False},
    {"name": LONG, "state": "offline", "room": "", "map_title": "", "mode_title": "", "launcher": False, "custom": False},
], "requests_in": [{"name": "OlgaTheWolf"}, {"name": ARABIC}], "requests_out": [{"name": "Little_Owl"}]}
acc("FRIENDS", "OK " + json.dumps(friends, ensure_ascii=False, separators=(",", ":")))
T = BASE - 3600
def line(i, ch, frm, to, text, own=False, launcher=True, dt=0):
    return {"id": i, "at": T + dt, "channel": ch, "from": frm, "to": to, "text": text, "own": own, "launcher": launcher}
chat = {"name": ME, "cursor": 9012, "more": False, "gap": False, "lines": [
    line(9001, "world", "Eisfuchs", "", "Guten Abend zusammen! Wer hat Lust auf Squad?", dt=0),
    line(9002, "world", "Kaltwasser", "", "Ich suche gerade Solo TPP, die Warteschlange ist kurz.", dt=45),
    line(9003, "world", ARABIC, "", "مرحبًا بالجميع! هل من أحد يلعب الآن؟", dt=90, launcher=False),
    line(9004, "world", CHINESE, "", "大家好，今晚有人一起打排位吗？", dt=130),
    line(9005, "world", ME, "", "Bin gleich dabei, @Eisfuchs.", own=True, dt=180),
    line(9006, "world", "Sturmlaeufer", "", f"{ME} kommt auch? Dann sind wir vollzählig. " + "Das ist eine absichtlich lange Zeile, damit der Zeilenumbruch im Chatfenster geprüft werden kann, auch mit langen Wörtern wie Donaudampfschifffahrtsgesellschaft. " * 2, dt=240, launcher=False),
    line(9007, "world", "OlgaTheWolf", "", "Anyone for duo? I am on EU.", dt=300),
    line(9008, "whisper", "Eisfuchs", ME, "Hey, kurze Frage: spielst du heute Abend mit?", dt=320),
    line(9009, "whisper", ME, "Eisfuchs", "Klar, ab 20 Uhr bin ich dabei.", own=True, dt=350),
    line(9010, "whisper", "Eisfuchs", ME, "Super, dann mache ich eine Lobby auf.", dt=380),
    line(9011, "whisper", "Graupelhexe", ME, "Danke nochmal für die Tipps zur Einstellung!", dt=420),
    line(9012, "whisper", ARABIC, ME, "شكرًا لك!", dt=460, launcher=False),
]}
acc("CHAT", "OK " + json.dumps(chat, ensure_ascii=False, separators=(",", ":")))
print("fertig:", OUT)
