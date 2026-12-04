import io, math, sys, collections
from PIL import Image, ImageDraw, ImageFont
src, out = sys.argv[1], sys.argv[2].rstrip('/') + '/'
A, B = 'Конница Дарлтонов', 'Королевская стража'
frames = collections.OrderedDict(); water = []
with io.open(src, encoding='utf-8') as f:
    for l in f:
        if l.startswith('#;'):
            a = l.split(';')
            if a[1] in ('water', 'ford'): water.append((a[1], float(a[2]), float(a[3]), float(a[4]), float(a[5])))
            continue
        a = l.rstrip('\n').split(';')
        if a[1] != A and a[1] != B: continue
        t = float(a[0])
        frames.setdefault(t, {})[(a[1], int(a[2]))] = (float(a[3]), float(a[4]), float(a[5]), float(a[6]), float(a[7]), a[1] == A, a[12] == '1', a[13] == '1', a[15] == '1' or a[14] == '1')
ts = list(frames)
print('кадров', len(ts), 'бойцов в кадре', len(frames[ts[0]]))
# скорость и разгон по кадрам
LIM = 3.2
vel = {}; acc = {}
for i in range(1, len(ts)):
    dt = ts[i] - ts[i - 1]; cur, prv = frames[ts[i]], frames[ts[i - 1]]
    for k, p in cur.items():
        q = prv.get(k)
        if q is None: continue
        v = (math.hypot(p[0] - q[0], p[1] - q[1]) / dt)
        vel[(i, k)] = v
        v0 = vel.get((i - 1, k))
        if v0 is not None: acc[(i, k)] = abs(v - v0) / dt
bad = collections.Counter(i for (i, k), a in acc.items() if a > LIM)
print('нарушений разгона по кадрам (первые 20):', [bad[i] for i in range(2, 22)])
# где стык: бойцы с противником
fr0 = frames[ts[len(ts) // 2]]
eng = [(p[0], p[1]) for p in fr0.values() if p[7]]
cx = sum(x for x, y in eng) / len(eng); cy = sum(y for x, y in eng) / len(eng)
print('центр схватки', round(cx), round(cy), 'бьются', len(eng))
try: font = ImageFont.truetype('arial.ttf', 15); fontB = ImageFont.truetype('arialbd.ttf', 18)
except Exception: font = fontB = ImageFont.load_default()

def draw(i, x0, y0, wm, hm, ppm, title, seats=True, trails=0):
    W, H = int(wm * ppm), int(hm * ppm)
    im = Image.new('RGB', (W, H), (226, 220, 200)); d = ImageDraw.Draw(im)
    def P(x, y): return ((x - x0) * ppm, (y - y0) * ppm)
    for kind, ax, ay, bx, by in water:
        if bx < x0 or ax > x0 + wm or by < y0 or ay > y0 + hm: continue
        d.rectangle([P(ax, ay), P(bx, by)], fill=(150, 185, 215) if kind == 'water' else (190, 205, 205))
    cur = frames[ts[i]]
    if trails:
        for k, p in cur.items():
            if not (x0 - 3 < p[0] < x0 + wm + 3 and y0 - 3 < p[1] < y0 + hm + 3): continue
            pts = [frames[ts[j]].get(k) for j in range(max(0, i - trails), i + 1)]
            pts = [P(q[0], q[1]) for q in pts if q]
            if len(pts) > 1: d.line(pts, fill=(120, 120, 150) if p[5] else (170, 120, 110), width=1)
    for k, p in cur.items():
        x, y, hd, hx, hy, isA, wrap, foe, reseat = p
        if not (x0 - 3 < x < x0 + wm + 3 and y0 - 3 < y < y0 + hm + 3): continue
        if seats and math.hypot(hx - x, hy - y) > 1.0:
            d.line([P(x, y), P(hx, hy)], fill=(90, 90, 90), width=1); sx, sy = P(hx, hy); d.ellipse([sx - 2, sy - 2, sx + 2, sy + 2], outline=(60, 60, 60))
        a = math.radians(hd); fx, fy = math.sin(a), -math.cos(a); rx, ry = math.cos(a), math.sin(a)
        L, Wd = 1.1, 0.35
        poly = [P(x + fx * L + rx * Wd * 0.5, y + fy * L + ry * Wd * 0.5), P(x + fx * L - rx * Wd * 0.5, y + fy * L - ry * Wd * 0.5), P(x + fx * 0.6 - rx * Wd, y + fy * 0.6 - ry * Wd), P(x - fx * L - rx * Wd, y - fy * L - ry * Wd), P(x - fx * L + rx * Wd, y - fy * L + ry * Wd), P(x + fx * 0.6 + rx * Wd, y + fy * 0.6 + ry * Wd)]
        col = (60, 95, 160) if isA else (170, 55, 45)
        if wrap: col = (40, 140, 150) if isA else (200, 120, 40)   # колонна бьётся
        if reseat and not wrap: col = (150, 110, 190) if isA else (215, 130, 150)   # идёт на новое место
        over = acc.get((i, k), 0) > LIM
        d.polygon(poly, fill=(245, 205, 40) if over else col, outline=(20, 20, 20) if foe else None)
    # масштаб и подпись
    d.rectangle([0, 0, W, 26], fill=(40, 40, 40)); d.text((8, 4), title, fill=(255, 255, 255), font=font)
    d.line([(W - 20 - 10 * ppm, H - 16), (W - 20, H - 16)], fill=(0, 0, 0), width=3); d.text((W - 20 - 10 * ppm, H - 38), '10 м', fill=(0, 0, 0), font=font)
    return im

mid = len(ts) // 2
# общий вид: вся колонна и стража
allp = [(p[0], p[1]) for p in frames[ts[mid]].values()]
ax0, ax1 = min(x for x, y in allp) - 10, max(x for x, y in allp) + 10; ay0, ay1 = min(y for x, y in allp) - 10, max(y for x, y in allp) + 10
ppm = min(1500 / (ax1 - ax0), 1000 / (ay1 - ay0))
im = draw(mid, ax0, ay0, ax1 - ax0, ay1 - ay0, ppm, f'{ts[mid]:.1f} с · синие — «Конница Дарлтонов», красные — «Королевская стража» · сине-зелёные и оранжевые — бьются · сиреневые и розовые — идут на новое место · жёлтые — разгон выше предела', seats=False)
im.save(out + 'column_overview.png')
# крупный план стыка: 56 × 36 м
wm, hm, ppm = 56, 36, 22
x0, y0 = cx - wm / 2, cy - hm / 2
legend = 'сине-зелёные и оранжевые — колонна бьётся · сиреневые и розовые — идут на новое место · жёлтые — разгон выше предела · контур — есть противник'
stills = []
for q, i in enumerate([mid - 12, mid - 4, mid + 4, mid + 12]):
    f = draw(i, x0, y0, wm, hm, ppm, f'{ts[i]:.1f} с · ' + legend, trails=5); f.save(out + f'column_close_{q + 1}.png'); stills.append(f)
gif = [draw(i, x0, y0, wm, hm, 16, f'{ts[i]:.1f} с · жёлтый — разгон выше предела', trails=3) for i in range(2, len(ts))]
gif[0].save(out + 'column_close.gif', save_all=True, append_images=gif[1:], duration=200, loop=0)
# хвост колонны: 56 × 36 м в глубине (30 м назад от стыка вдоль колонны Дарлтонов)
da = [p for p in frames[ts[mid]].values() if p[5]]
mx = sum(p[0] for p in da) / len(da); my = sum(p[1] for p in da) / len(da)
gif2 = [draw(i, mx - wm / 2, my - hm / 2, wm, hm, 16, f'{ts[i]:.1f} с · середина колонны · жёлтый — разгон выше предела', trails=3) for i in range(2, len(ts))]
gif2[0].save(out + 'column_middle.gif', save_all=True, append_images=gif2[1:], duration=200, loop=0)
draw(mid, mx - wm / 2, my - hm / 2, wm, hm, ppm, f'{ts[mid]:.1f} с · середина колонны · ' + legend, trails=5).save(out + 'column_middle.png')
# числа: где нарушения — по удалению от стыка
byd = collections.Counter(); tot = collections.Counter()
for (i, k), a in acc.items():
    p = frames[ts[i]][k]
    if not p[5]: continue
    b = int(math.hypot(p[0] - cx, p[1] - cy) // 20) * 20
    tot[b] += 1
    if a > LIM: byd[b] += 1
print('Дарлтоны: доля замеров с разгоном выше предела по удалению от стыка, м:', ' '.join(f'{b}-{b + 20}: {100 * byd[b] / tot[b]:.1f}% ({tot[b] // (len(ts) - 2)} коней)' for b in sorted(tot)))
# шаг вперёд: смещение за 0,2 с у нарушителей
st = sorted(vel[(i, k)] for (i, k), a in acc.items() if a > LIM)
print('скорость в момент нарушения: медиана %.1f м/с, 90%% %.1f м/с' % (st[len(st) // 2], st[int(len(st) * 0.9)]))
far = [math.hypot(p[0] - p[3], p[1] - p[4]) for p in frames[ts[mid]].values() if p[5]]
far.sort(); print('Дарлтоны: до своего места — медиана %.1f м, 90%% %.1f м, дальше 3 м — %d из %d' % (far[len(far) // 2], far[int(len(far) * 0.9)], sum(1 for v in far if v > 3), len(far)))
