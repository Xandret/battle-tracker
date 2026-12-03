// ═══════════ Icon.cs — значки интерфейса игры, нарисованные кодом (Painter2D) ═══════════
// Без файлов картинок: контуры в поле 24 × 24, цвет — из USS (color), размер — из USS (width, height).
// Значки приказов (Г145) заданы контурами SVG (таблица Paths): те же строки стоят в docs/ui-style/index.html, где их
// рисует браузер, — значок можно править и смотреть без Unity. Остальные значки — прежним кодом ниже.
// Приказы: move, attack, charge, hold, retreat, rally, cancel; рода войск: infantry, pike, archer, crossbow, cavalry,
// militia, guard; состояния: fight, flee, broken, gone.
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace Journal.Play
{
    [UxmlElement]
    public partial class Icon : VisualElement
    {
        string kind = "move";
        [UxmlAttribute]
        public string Kind { get => kind; set { kind = value; MarkDirtyRepaint(); } }

        // Контуры SVG в поле 24 × 24, по частям: «F:» — заливка, «E:» — заливка «чёт-нечет» (внутренний контур — вырез),
        // «S<толщина>:» — линия со скруглёнными концами. Команды M L H V C Z — как в SVG (только заглавные, абсолютные);
        // «O cx cy r» — круг (в SVG такой команды нет, предпросмотр переводит её в две дуги).
        static readonly Dictionary<string, string[]> Paths = new Dictionary<string, string[]>
        {
            // идти: сплошная стрелка вперёд-вправо и точка следа
            ["move"] = new[] { "F:M20 4 L20 13 L16.8 9.8 L8 18.6 L5.4 16 L14.2 7.2 L11 4 Z", "F:O 4.3 19.7 1.3" },
            // атаковать: два скрещённых меча — клинок, гарда, рукоять, навершие
            ["attack"] = new[]
            {
                "F:M7.15 15.15 L17.15 5.15 L21 3 L18.85 6.85 L8.85 16.85 Z", "S2:M5.2 14.2 L9.8 18.8", "S2:M7.5 16.5 L5 19", "F:O 4.2 19.8 1.4",
                "F:M16.85 15.15 L6.85 5.15 L3 3 L5.15 6.85 L15.15 16.85 Z", "S2:M18.8 14.2 L14.2 18.8", "S2:M16.5 16.5 L19 19", "F:O 19.8 19.8 1.4",
            },
            // натиск: копьё с флажком и полосы скорости
            ["charge"] = new[] { "S2.2:M4 20 L17 7", "F:M21.5 2.5 L18.9 7.9 L16.1 5.1 Z", "F:M15 9 L18.8 13.6 L12 12 Z", "S1.6:M2.5 9 L8 9", "S1.6:M2 13 L6 13" },
            // держать: щит с умбоном
            ["hold"] = new[]
            {
                "E:M12 2.5 L20 5.5 V12 C20 16.5 16.5 19.8 12 21.5 C7.5 19.8 4 16.5 4 12 V5.5 Z M12 4.9 L17.8 7.1 V12 C17.8 15.2 15.4 17.7 12 19.1 C8.6 17.7 6.2 15.2 6.2 12 V7.1 Z",
                "F:O 12 11.6 2.4",
            },
            // отступить: черта фронта и стрелка назад
            ["retreat"] = new[] { "F:M4 3.5 H20 V6 H4 Z", "F:M10.5 8.5 H13.5 V15.5 H17.5 L12 21.5 L6.5 15.5 H10.5 Z" },
            // сплотить: знамя с косицами на древке
            ["rally"] = new[] { "S2.2:M6 22 V3", "F:M7 3.5 H20 L16.5 8 L20 12.5 H7 Z" },
            ["cancel"] = new[] { "S3:M6.5 6.5 L17.5 17.5", "S3:M17.5 6.5 L6.5 17.5" },
            // на стену: зубчатая стена с аркой ворот
            ["wall"] = new[] { "E:M3 21 V7 H7 V10 H10.5 V7 H13.5 V10 H17 V7 H21 V21 Z M10 21 V16.5 C10 13.8 14 13.8 14 16.5 V21 Z" },
            // поединок: двое, клинки скрещены
            ["duel"] = new[] { "F:O 6 5.5 2.5", "F:O 18 5.5 2.5", "S2.4:M6 10 V21", "S2.4:M18 10 V21", "S1.6:M8 16 L16 8.5", "S1.6:M16 16 L8 8.5" },
        };

        // одна часть значка: разбор строки контура и рисование; x0, y0 — сдвиг поля 24 × 24, s — масштаб
        static void DrawPart(Painter2D p, string part, float x0, float y0, float s)
        {
            int colon = part.IndexOf(':');
            string tag = part.Substring(0, colon), d = part.Substring(colon + 1);
            int i = 0;
            float Num()
            {
                while (i < d.Length && (d[i] == ' ' || d[i] == ',')) i++;
                int from = i;
                while (i < d.Length && (char.IsDigit(d[i]) || d[i] == '.' || d[i] == '-')) i++;
                return float.Parse(d.Substring(from, i - from), CultureInfo.InvariantCulture);
            }
            Vector2 P(float px, float py) => new Vector2(x0 + px * s, y0 + py * s);
            float x = 0, y = 0;
            p.BeginPath();
            while (i < d.Length)
            {
                char c = d[i++];
                switch (c)
                {
                    case 'M': x = Num(); y = Num(); p.MoveTo(P(x, y)); break;
                    case 'L': x = Num(); y = Num(); p.LineTo(P(x, y)); break;
                    case 'H': x = Num(); p.LineTo(P(x, y)); break;
                    case 'V': y = Num(); p.LineTo(P(x, y)); break;
                    case 'C':
                    {
                        float x1 = Num(), y1 = Num(), x2 = Num(), y2 = Num(); x = Num(); y = Num();
                        p.BezierCurveTo(P(x1, y1), P(x2, y2), P(x, y)); break;
                    }
                    case 'O':
                    {
                        float cx = Num(), cy = Num(), r = Num();
                        p.MoveTo(P(cx + r, cy)); p.Arc(P(cx, cy), r * s, Angle.Degrees(0), Angle.Degrees(360)); p.ClosePath();
                        x = cx + r; y = cy; break;
                    }
                    case 'Z': p.ClosePath(); break;
                }
            }
            if (tag[0] == 'S')
            {
                p.lineWidth = (tag.Length > 1 ? float.Parse(tag.Substring(1), CultureInfo.InvariantCulture) : 1.8f) * s;
                p.Stroke();
            }
            else p.Fill(tag == "E" ? FillRule.OddEven : FillRule.NonZero);
        }

        public Icon() { generateVisualContent += Draw; AddToClassList("icon"); pickingMode = PickingMode.Ignore; }
        public Icon(string kind) : this() { Kind = kind; }

        void Draw(MeshGenerationContext ctx)
        {
            float w = contentRect.width, h = contentRect.height;
            if (w < 1 || h < 1) return;
            float s = Mathf.Min(w, h) / 24f, ox = (w - 24 * s) / 2, oy = (h - 24 * s) / 2;
            var p = ctx.painter2D;
            var col = resolvedStyle.color;
            p.strokeColor = col; p.fillColor = col;
            p.lineWidth = 1.8f * s; p.lineCap = LineCap.Round; p.lineJoin = LineJoin.Round;
            if (Paths.TryGetValue(kind ?? "", out var parts)) { foreach (var part in parts) DrawPart(p, part, ox, oy, s); return; }   // значки приказов — контурами SVG
            Vector2 P(float x, float y) => new Vector2(ox + x * s, oy + y * s);
            void Line(params float[] xy) { p.BeginPath(); p.MoveTo(P(xy[0], xy[1])); for (int i = 2; i < xy.Length; i += 2) p.LineTo(P(xy[i], xy[i + 1])); p.Stroke(); }
            void Poly(params float[] xy) { p.BeginPath(); p.MoveTo(P(xy[0], xy[1])); for (int i = 2; i < xy.Length; i += 2) p.LineTo(P(xy[i], xy[i + 1])); p.ClosePath(); p.Fill(); }
            void Dot(float x, float y, float r) { p.BeginPath(); p.Arc(P(x, y), r * s, Angle.Degrees(0), Angle.Degrees(360)); p.Fill(); }
            void Ring(float x, float y, float r, float a0 = 0, float a1 = 360) { p.BeginPath(); p.Arc(P(x, y), r * s, Angle.Degrees(a0), Angle.Degrees(a1)); p.Stroke(); }
            switch (kind)
            {
                case "f-skirmish":   // цепь: редкий ряд
                    foreach (float x in new[] { 3f, 9f, 15f, 21f }) Dot(x, 12, 1.6f); break;
                case "f-line":       // линия: два плотных ряда
                    for (float x = 4; x <= 20; x += 4) { Dot(x, 10, 1.4f); Dot(x, 14, 1.4f); } break;
                case "f-deep":       // глубокий строй: квадрат 4 × 4
                    for (float x = 6; x <= 18; x += 4) for (float y = 6; y <= 18; y += 4) Dot(x, y, 1.4f); break;
                case "f-column":     // колонна: узко и длинно
                    for (float y = 3; y <= 21; y += 4) { Dot(10, y, 1.4f); Dot(14, y, 1.4f); } break;
                case "wall":      // стена с зубцами
                    Line(3, 21, 3, 7, 6, 7, 6, 10, 9, 10, 9, 7, 15, 7, 15, 10, 18, 10, 18, 7, 21, 7, 21, 21, 3, 21); Line(3, 15, 21, 15); Line(12, 15, 12, 21); break;
                case "f-open":       // разомкнуть: редкие точки, стрелки в стороны
                    foreach (float x in new[] { 6f, 12f, 18f }) { Dot(x, 9, 1.3f); Dot(x, 15, 1.3f); }
                    Line(1, 12, 4, 12); Poly(1, 12, 3, 10.5f, 3, 13.5f); Line(20, 12, 23, 12); Poly(23, 12, 21, 10.5f, 21, 13.5f); break;
                case "f-close":      // сомкнуть: плотные точки, стрелки внутрь
                    for (float x = 8; x <= 16; x += 2.7f) { Dot(x, 10, 1.1f); Dot(x, 14, 1.1f); }
                    Line(1, 12, 5, 12); Poly(6, 12, 4, 10.5f, 4, 13.5f); Line(19, 12, 23, 12); Poly(18, 12, 20, 10.5f, 20, 13.5f); break;
                case "f-wedge":      // клин: острие вверх
                    Dot(12, 4, 1.4f); Dot(9.5f, 9, 1.4f); Dot(14.5f, 9, 1.4f); Dot(7, 14, 1.4f); Dot(12, 14, 1.4f); Dot(17, 14, 1.4f);
                    Dot(4.5f, 19, 1.4f); Dot(9.5f, 19, 1.4f); Dot(14.5f, 19, 1.4f); Dot(19.5f, 19, 1.4f); break;
                case "f-crescent":   // полумесяц: дуга крыльями вперёд
                    for (int i = 0; i <= 6; i++) { float a = Mathf.Lerp(200, 340, i / 6f) * Mathf.Deg2Rad; Dot(12 + 9 * Mathf.Cos(a), 17 + 9 * Mathf.Sin(a), 1.4f); }
                    for (int i = 0; i <= 4; i++) { float a = Mathf.Lerp(215, 325, i / 4f) * Mathf.Deg2Rad; Dot(12 + 5 * Mathf.Cos(a), 18 + 5 * Mathf.Sin(a), 1.2f); } break;
                case "f-square":     // каре: полый квадрат
                    for (float t = 5; t <= 19; t += 3.5f) { Dot(t, 5, 1.3f); Dot(t, 19, 1.3f); }
                    for (float t = 8.5f; t <= 15.5f; t += 3.5f) { Dot(5, t, 1.3f); Dot(19, t, 1.3f); } break;
                case "f-circle":     // круг: кольцо точек
                    for (int i = 0; i < 10; i++) { float a = i * 36 * Mathf.Deg2Rad; Dot(12 + 8 * Mathf.Cos(a), 12 + 8 * Mathf.Sin(a), 1.3f); } break;
                // ── инструменты редактора карт ──
                case "t-brush":   // кисть: ручка и мазок
                    Line(19, 3, 11, 13); p.BeginPath(); p.MoveTo(P(11, 13)); p.BezierCurveTo(P(7, 13), P(6, 17), P(4, 21)); p.BezierCurveTo(P(9, 21), P(13, 19), P(13, 15)); p.ClosePath(); p.Fill(); break;
                case "t-eraser":  // ластик наискось и черта
                    Line(9, 19, 3, 13, 12, 4, 20, 12, 13, 19, 9, 19); Line(7, 9, 15, 17); Line(13, 21, 21, 21); break;
                case "t-height":  // две горы
                    Line(2, 20, 9, 8, 13, 14, 16, 10, 22, 20, 2, 20); Line(7, 11.5f, 9, 13, 10.5f, 11); break;
                case "t-fill":    // ведро с каплей
                    Line(5, 11, 12, 4, 19, 11, 12, 18, 5, 11); Line(5, 11, 19, 11); Poly(20, 15, 18.5f, 18.5f, 20, 20, 21.5f, 18.5f); break;
                case "t-path":    // ломаная стены с точками
                    Line(3, 19, 9, 9, 15, 15, 21, 5); Dot(3, 19, 1.8f); Dot(9, 9, 1.8f); Dot(15, 15, 1.8f); Dot(21, 5, 1.8f); break;
                case "t-plot":    // многоугольник обводки
                    Line(5, 7, 15, 3, 21, 11, 16, 20, 6, 18, 5, 7); Dot(5, 7, 1.5f); Dot(15, 3, 1.5f); Dot(21, 11, 1.5f); Dot(16, 20, 1.5f); Dot(6, 18, 1.5f); break;
                case "t-gate":    // арка ворот в стене
                    Line(2, 21, 2, 8, 22, 8, 22, 21); p.BeginPath(); p.MoveTo(P(8, 21)); p.LineTo(P(8, 14)); p.BezierCurveTo(P(8, 10), P(16, 10), P(16, 14)); p.LineTo(P(16, 21)); p.Stroke();
                    Line(2, 5, 2, 8); Line(7, 5, 7, 8); Line(12, 5, 12, 8); Line(17, 5, 17, 8); Line(22, 5, 22, 8); break;
                case "t-prop":    // домик
                    Line(4, 11, 12, 4, 20, 11); Line(6, 10, 6, 20, 18, 20, 18, 10); Line(10, 20, 10, 14, 14, 14, 14, 20); break;
                case "t-edit":    // стрелка курсора
                    p.BeginPath(); p.MoveTo(P(5, 3)); p.LineTo(P(5, 19)); p.LineTo(P(9.5f, 15)); p.LineTo(P(12.5f, 21)); p.LineTo(P(15, 20)); p.LineTo(P(12, 14)); p.LineTo(P(18, 14)); p.ClosePath(); p.Stroke(); break;
                case "undo":
                    p.BeginPath(); p.Arc(P(13, 13), 7 * s, Angle.Degrees(200), Angle.Degrees(450)); p.Stroke(); Poly(3, 9, 9, 7, 7, 13); break;
                case "redo":
                    p.BeginPath(); p.Arc(P(11, 13), 7 * s, Angle.Degrees(90), Angle.Degrees(340)); p.Stroke(); Poly(21, 9, 15, 7, 17, 13); break;
                case "menu":
                    Line(4, 7, 20, 7); Line(4, 12, 20, 12); Line(4, 17, 20, 17); break;
                case "follow":    // отряд идёт за отрядом: два строя и стрелка между ними
                    Line(13, 5, 21, 5); Line(13, 8, 21, 8); Line(3, 17, 11, 17); Line(3, 20, 11, 20); Line(8, 14, 14, 10); Poly(16, 9, 11, 9.5f, 14, 13); break;
                case "duel":      // два бойца, клинки скрещены
                    Ring(6, 6, 2.4f); Ring(18, 6, 2.4f); Line(6, 10, 6, 21); Line(18, 10, 18, 21); Line(8, 15, 15, 8); Line(16, 15, 9, 8); break;
                case "move":      // стрелка вперёд со следом
                    Line(5, 19, 17, 7); Poly(19, 5, 11, 7, 17, 13); Line(4, 13, 8, 17); break;
                case "attack":    // скрещённые мечи
                    Line(5, 5, 18, 18); Line(19, 5, 6, 18); Line(15, 19, 19, 15); Line(5, 15, 9, 19); break;
                case "charge":    // копьё и полосы скорости
                    Line(4, 20, 18, 6); Poly(21, 3, 14, 6, 18, 10); Line(3, 11, 9, 11); Line(5, 15, 11, 15); break;
                case "hold":      // щит
                    p.BeginPath(); p.MoveTo(P(12, 3)); p.LineTo(P(20, 6)); p.LineTo(P(19, 13)); p.BezierCurveTo(P(18, 17), P(15, 20), P(12, 21));
                    p.BezierCurveTo(P(9, 20), P(6, 17), P(5, 13)); p.LineTo(P(4, 6)); p.ClosePath(); p.Stroke(); Line(12, 7, 12, 17); break;
                case "retreat":   // назад, лицом вперёд: стрелка вниз под чертой фронта
                    Line(5, 6, 19, 6); Line(12, 9, 12, 19); Poly(12, 22, 8, 16, 16, 16); break;
                case "rally":     // знамя на древке
                    Line(6, 21, 6, 3); Poly(6, 4, 19, 6, 15, 9, 19, 12, 6, 12); break;
                case "cancel":
                    Line(6, 6, 18, 18); Line(18, 6, 6, 18); break;
                case "infantry":  // меч остриём вверх
                    Line(12, 3, 12, 17); Line(8, 15, 16, 15); Line(12, 17, 12, 21); Poly(12, 2, 10.5f, 5, 13.5f, 5); break;
                case "guard":     // шлем
                    p.BeginPath(); p.MoveTo(P(5, 18)); p.LineTo(P(5, 11)); p.BezierCurveTo(P(5, 6), P(9, 4), P(12, 4)); p.BezierCurveTo(P(15, 4), P(19, 6), P(19, 11));
                    p.LineTo(P(19, 18)); p.ClosePath(); p.Stroke(); Line(12, 4, 12, 18); Line(8, 12, 16, 12); break;
                case "pike":      // длинная пика
                    Line(5, 21, 18, 4); Poly(20, 2, 15, 4, 18, 7); Line(7, 15, 11, 19); break;
                case "archer":    // лук со стрелой
                    p.BeginPath(); p.MoveTo(P(7, 3)); p.BezierCurveTo(P(17, 7), P(17, 17), P(7, 21)); p.Stroke(); Line(7, 3, 7, 21); Line(4, 12, 19, 12); Poly(21, 12, 17, 10, 17, 14); break;
                case "crossbow":  // арбалет
                    p.BeginPath(); p.MoveTo(P(4, 9)); p.BezierCurveTo(P(8, 5), P(16, 5), P(20, 9)); p.Stroke(); Line(12, 6, 12, 21); Line(4, 9, 12, 13, 20, 9); Line(10, 18, 14, 18); break;
                case "cavalry":   // подкова
                    p.BeginPath(); p.Arc(P(12, 11), 7 * s, Angle.Degrees(140), Angle.Degrees(400)); p.Stroke(); Line(6.6f, 15.5f, 6, 20); Line(17.4f, 15.5f, 18, 20);
                    Dot(7, 9, 0.9f); Dot(17, 9, 0.9f); Dot(12, 5, 0.9f); break;
                case "militia":   // вилы
                    Line(12, 10, 12, 22); Line(7, 3, 7, 8); Line(12, 3, 12, 8); Line(17, 3, 17, 8); Line(7, 8, 9, 10, 15, 10, 17, 8); break;
                case "fight":     // искра схватки
                    Line(12, 3, 12, 9); Line(12, 15, 12, 21); Line(3, 12, 9, 12); Line(15, 12, 21, 12); Line(6, 6, 9, 9); Line(18, 18, 15, 15); Line(18, 6, 15, 9); Line(6, 18, 9, 15); break;
                case "flee":      // сломанное знамя
                    Line(6, 21, 9, 12); Line(10, 10, 12, 3); Poly(12, 4, 20, 7, 12, 10); break;
                case "broken":    // треснувший щит
                    p.BeginPath(); p.MoveTo(P(12, 3)); p.LineTo(P(20, 6)); p.LineTo(P(19, 13)); p.BezierCurveTo(P(18, 17), P(15, 20), P(12, 21));
                    p.BezierCurveTo(P(9, 20), P(6, 17), P(5, 13)); p.LineTo(P(4, 6)); p.ClosePath(); p.Stroke(); Line(12, 3, 10, 9, 14, 13, 11, 21); break;
                case "gone":      // уход за край
                    Line(4, 12, 15, 12); Poly(19, 12, 13, 8, 13, 16); Line(20, 4, 20, 20); break;
                default:
                    Ring(12, 12, 8); break;
            }
        }

        public static string OfType(string tpl, string type)
        {
            switch (tpl)
            {
                case "guard": return "guard";
                case "militia": return "militia";
                case "pikemen": return "pike";
                case "crossbowmen": return "crossbow";
                case "archers": return "archer";
            }
            if (type == "cavalry") return "cavalry";
            if (type == "pike") return "pike";
            if (type == "archer") return "archer";
            return "infantry";
        }
    }
}
