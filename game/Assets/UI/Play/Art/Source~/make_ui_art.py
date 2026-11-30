# Рисунок интерфейса игры: рамка панели и плитка кнопки для 9-срезов в USS (-unity-slice-*).
# Рисуется этим скриптом (Pillow), без чужих картинок и без генерации ИИ. Запуск:  python make_ui_art.py
# Пишет PNG на уровень выше (game/Assets/UI/Play/Art). Папка «Source~» Unity не импортирует.
#
# Картинки — в двойном разрешении (@2x): в USS стоит -unity-slice-scale: 0.5px, поэтому рамка остаётся чёткой
# при масштабе интерфейса до 200 %.
#   panel_frame.png   96 × 96, срез 28 (14 px панели): чернильный контур, тёмный зазор, золотая линия с ромбами по углам,
#                     заливка «тёмный пергамент» с затемнением к краям и мелким зерном
#   panel_thin.png    48 × 48, срез 12 (6 px): тонкая рамка для мелких плашек — контур и золотая линия, без ромбов
#   btn_tile.png      48 × 48, срез 16 (8 px): выпуклая плитка в серых тонах — цвет даёт USS
#                     (-unity-background-image-tint-color), по состояниям «обычная / наведена / включена / недоступна»
#   btn_tile_down.png то же, вдавленная — состояние «нажата»
import os
import random
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.dirname(HERE)
K = 4          # сглаживание: рисуем в 4 раза крупнее и уменьшаем
S = 2          # @2x


def mask(size, draw_fn):
    """маска формы: рисуем крупно, уменьшаем — края сглажены; координаты draw_fn — в px панели (@1x)"""
    big = Image.new('L', (size * K, size * K), 0)
    d = ImageDraw.Draw(big)
    u = S * K   # px панели → px крупного холста
    draw_fn(d, u)
    return big.resize((size, size), Image.LANCZOS)


def lerp(a, b, t):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(len(a)))


def clamp(v, lo=0.0, hi=1.0):
    return max(lo, min(hi, v))


def over(dst, src, a):
    """src поверх dst с непрозрачностью a (0…1); dst — (r, g, b, alpha 0…1)"""
    oa = a + dst[3] * (1 - a)
    if oa <= 0:
        return (0, 0, 0, 0)
    rgb = tuple((src[i] * a + dst[i] * dst[3] * (1 - a)) / oa for i in range(3))
    return rgb + (oa,)


def panel_frame():
    n = 96                      # @2x
    w = n / S                   # 48 px панели
    rnd = random.Random(1453)
    outer = mask(n, lambda d, u: d.rounded_rectangle([0, 0, w * u - 1, w * u - 1], radius=5 * u, fill=255))
    inner = mask(n, lambda d, u: d.rounded_rectangle([2 * u, 2 * u, (w - 2) * u - 1, (w - 2) * u - 1], radius=3.5 * u, fill=255))

    def gold_shape(d, u):
        a, b = 4.0, w - 4.0     # золотая линия: ось в 4 px от края, толщина 1 px
        d.rounded_rectangle([(a - .5) * u, (a - .5) * u, (b + .5) * u, (b + .5) * u], radius=2 * u, outline=255, width=int(1 * u))
        for cx in (8.5, w - 8.5):          # ромбы по углам, внутри линии
            for cy in (8.5, w - 8.5):
                r = 2.4
                d.polygon([(cx * u, (cy - r) * u), ((cx + r) * u, cy * u), (cx * u, (cy + r) * u), ((cx - r) * u, cy * u)], fill=255)
    gold = mask(n, gold_shape)

    ink = (18, 12, 6)
    edge, center = (19, 14, 9), (31, 25, 17)
    g_hi, g_mid, g_lo = (214, 174, 96), (160, 120, 52), (104, 76, 32)
    img = Image.new('RGBA', (n, n))
    px = img.load()
    for y in range(n):
        for x in range(n):
            fx, fy = (x + .5) / S, (y + .5) / S
            px_ = (0, 0, 0, 0.0)
            px_ = over(px_, ink, outer.getpixel((x, y)) / 255)
            d = min(fx, fy, w - fx, w - fy)
            t = clamp((d - 2) / 11) ** 0.8
            fill = lerp(edge, center, t)
            grain = rnd.uniform(-2.2, 2.2)
            fill = tuple(clamp(c + grain, 0, 255) for c in fill)
            ia = inner.getpixel((x, y)) / 255
            if ia > 0:
                # заливка непрозрачна: в линейном цвете Unity даже 5 % прозрачности тёмной панели видны как четверть —
                # сквозь окна итога и журнала читался интерфейс под ними (кадры сборки 0.3.29)
                base = over((ink[0], ink[1], ink[2], px_[3]), fill, ia)
                px_ = (base[0], base[1], base[2], px_[3] * (1 - ia) + 1.0 * ia if px_[3] > 0 else 0)
            ga = gold.getpixel((x, y)) / 255
            if ga > 0:
                k = clamp((fx + fy) / (2 * w))            # свет слева сверху
                gc = lerp(g_hi, g_mid, clamp(k * 2)) if k < .5 else lerp(g_mid, g_lo, clamp(k * 2 - 1))
                wear = rnd.uniform(0.78, 1.0)             # потёртая позолота
                px_ = over(px_, gc, ga * wear)
            px[x, y] = (int(round(px_[0])), int(round(px_[1])), int(round(px_[2])), int(round(clamp(px_[3]) * 255)))
    img.save(os.path.join(OUT, 'panel_frame.png'))
    return img


def btn_tile(down):
    n = 48
    w = n / S                   # 24 px
    rnd = random.Random(7 if down else 3)
    outer = mask(n, lambda d, u: d.rounded_rectangle([0, 0, w * u - 1, w * u - 1], radius=4 * u, fill=255))
    inner = mask(n, lambda d, u: d.rounded_rectangle([1.5 * u, 1.5 * u, (w - 1.5) * u - 1, (w - 1.5) * u - 1], radius=2.8 * u, fill=255))
    img = Image.new('RGBA', (n, n))
    px = img.load()
    for y in range(n):
        for x in range(n):
            fy = (y + .5) / S
            if down:    # вдавлена: тень сверху, свет снизу
                if fy < 8:
                    v = 150 + (212 - 150) * clamp((fy - 1.5) / 5) ** 0.7
                elif fy > w - 8:
                    v = 212 + (228 - 212) * clamp((fy - (w - 8)) / 6.5)
                else:
                    v = 212
            else:       # выпуклая: свет сверху, тень снизу
                if fy < 8:
                    v = 252 - (252 - 226) * clamp((fy - 1.5) / 6.5)
                    if fy < 2.6:
                        v = 255
                elif fy > w - 8:
                    v = 226 - (226 - 176) * clamp((fy - (w - 8)) / 6.5) ** 1.4
                else:
                    v = 226
            v = clamp(v + rnd.uniform(-2.5, 2.5), 0, 255)
            oa, ia = outer.getpixel((x, y)) / 255, inner.getpixel((x, y)) / 255
            c = 44 + (v - 44) * ia          # контур — тёмный, но не чёрный: оттенок тоже даёт USS
            px[x, y] = (int(c), int(c), int(c), int(round(oa * 255)))
    img.save(os.path.join(OUT, 'btn_tile_down.png' if down else 'btn_tile.png'))
    return img


def panel_thin():
    """тонкая рамка для мелких плашек: чернильный контур и золотая линия, без угловых ромбов; 48 × 48, срез 12 (6 px)"""
    n = 48
    w = n / S
    rnd = random.Random(1380)
    outer = mask(n, lambda d, u: d.rounded_rectangle([0, 0, w * u - 1, w * u - 1], radius=4 * u, fill=255))
    inner = mask(n, lambda d, u: d.rounded_rectangle([1.5 * u, 1.5 * u, (w - 1.5) * u - 1, (w - 1.5) * u - 1], radius=2.8 * u, fill=255))
    gold = mask(n, lambda d, u: d.rounded_rectangle([2.5 * u, 2.5 * u, (w - 2.5) * u, (w - 2.5) * u], radius=2 * u, outline=255, width=int(1 * u)))
    ink, fill0 = (18, 12, 6), (27, 21, 14)
    g_hi, g_lo = (190, 150, 76), (112, 82, 36)
    img = Image.new('RGBA', (n, n))
    px = img.load()
    for y in range(n):
        for x in range(n):
            fx, fy = (x + .5) / S, (y + .5) / S
            oa, ia, ga = outer.getpixel((x, y)) / 255, inner.getpixel((x, y)) / 255, gold.getpixel((x, y)) / 255
            grain = rnd.uniform(-2, 2)
            c = lerp(ink, tuple(v + grain for v in fill0), ia)
            a = oa if oa > 0 else 0
            if ga > 0:
                gc = lerp(g_hi, g_lo, clamp((fx + fy) / (2 * w)))
                c = lerp(c, gc, ga * rnd.uniform(0.75, 1.0))
            px[x, y] = tuple(int(round(clamp(v, 0, 255))) for v in c) + (int(round(clamp(a) * 255)),)
    img.save(os.path.join(OUT, 'panel_thin.png'))
    return img


if __name__ == '__main__':
    panel_frame()
    panel_thin()
    btn_tile(False)
    btn_tile(True)
    print('готово:', OUT)
