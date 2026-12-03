// ═══════════ MenView.cs — бойцы смотрелки из частей рисунка (В5–В13, облик В18) ═══════════
// Облик — как у Iron Kings, строго сверху и плоско (В18): перенос fMan / fCav пробы core/Tests/polygon-men-flat.js,
// части — из её атласов (atlas-export.js): меняется проба — меняем и здесь.
// Боец собран из частей атласа (поклажа, предплечья, тело-капсула, щит ребром, голова или шлем, оружие, кисти; конь —
// из ног, хвоста, шеи с головой, туловища и попоны), у каждого — комплект снаряжения отряда своего стиля (В16) по своему
// номеру. Цвет стороны в атласе — пурпурный, его красит шейдер Men. Каждый кадр по данным записи решается, что он делает:
// - рукопашная: передние у врага бьют (колют, рубят сбоку или сверху — каждый удар заново), щит идёт навстречу удару,
//   в миг удара у острия вспышка; задние напирают и поворачиваются к врагу;
// - стрелки: лук натягивают перед своей стрелой и отпускают в миг вылета; арбалет взводят через стремя;
// - под стрелами, что вот-вот упадут, поднимают щиты; древки (копья, пики) к бою опускают у врага, передние первыми;
// - бегство: бегом, щит за спиной, оглядываются, почти половина бросила оружие — оно лежит, где побежали;
//   сплотившиеся первые 4 с вскидывают оружие и подпрыгивают;
// - ноги и шаг — по фазе, набранной по пути (не скользят); конь — аллюр по скорости, стоящий переступает.
// Сглаживание (Б-вид): движок двигает бойцов рывками — выпады, расталкивание телами, у коней по полметра за кадр; рисуем
// бойца не там, где он в кадре, а там, куда его плавно ведёт пружина (в схватке мягче, у коня ещё мягче), — относительно
// середины отряда, чтобы на марше не отставал. Ноги и аллюр — по нарисованному ходу, а не по рывкам движка.
// Удар виден у цели (Iron Kings): попал — брызги крови и отброс павшего, на щит — искра у щита и толчок назад; у оружия
// в миг удара — след (смазанные копии). Всадник в рубке: конь переступает и доворачивает под удар, копьё после сшибки —
// меч. Сбитый конём (Г90) падает навзничь, лежит и встаёт.
// Сшибка (В20): конь, что шёл быстрее 4 м/с и за кадр потерял треть хода, — врезался: рывок вперёд и назад, голова вниз,
// всадника бросает вперёд, пыль из-под копыт, копьё ломается щепками — дальше меч. Сбитого отбрасывает на 0,7–1,4 м,
// кувырком; встаёт — возвращается в строй. Второй ряд: древковые (пики — до четвёртой шеренги) колют через плечо передних.
// Павшие: первые 0,15 с качаются от удара, потом ложатся головой по удару; всадник слетает с убитого коня;
// раненые (Г39) ползут рывками прочь от врага с кровавым следом или корчатся, потом затихают.
// Стрелы летят дугой, тень на земле отходит с высотой. Всё — сетками с шейдером Men.
// Оси: как в полигоне — метры карты, y вниз; курс h — поворот canvas (вперёд — −y); в мир Unity: X = x, Y = −y.
using System;
using System.Collections.Generic;
using System.Linq;
using Journal.Art;
using UnityEngine;

namespace Journal.Viewer
{
    // аффинное преобразование как у canvas: x' = a x + c y + e, y' = b x + d y + f
    public struct Aff
    {
        public float a, b, c, d, e, f;
        public static Aff At(float x, float y) => new Aff { a = 1, d = 1, e = x, f = y };
        public Aff T(float x, float y) => new Aff { a = a, b = b, c = c, d = d, e = e + a * x + c * y, f = f + b * x + d * y };
        public Aff R(float r) { float co = Mathf.Cos(r), s = Mathf.Sin(r); return new Aff { a = a * co + c * s, b = b * co + d * s, c = c * co - a * s, d = d * co - b * s, e = e, f = f }; }
        public Aff S(float x, float y) => new Aff { a = a * x, b = b * x, c = c * y, d = d * y, e = e, f = f };
        public Aff P(float tx, float ty, float rot, float sx, float sy) => T(tx, ty).R(rot).S(sx, sy);
    }

    public sealed class MenView
    {
        readonly ArtAtlas men, horses, dead;
        readonly Material menMat, horseMat, deadMat;
        readonly Mesh decalMesh = NewMesh(), deadMesh = NewMesh(), deadTopMesh = NewMesh(), horseMesh = NewMesh(), menMesh = NewMesh(), airMesh = NewMesh();
        readonly Batch decals = new Batch(), corpses = new Batch(), deadTop = new Batch(), horseB = new Batch(), menB = new Batch(), air = new Batch();
        Kit[][] kits; string[] looks;
        // полководец и стража (Алекс 10.10.2026): у отряда с полководцем — боец у знамени (полководец) и 4–12 ближайших к нему
        // (стража); выбраны по первому кадру; пал полководец — его место занимает ближайший живой из стражи
        bool unitMel;   // у отряда, который сейчас рисуется, есть бойцы в рукопашной (запись по бойцам)
        int[] cmdId; int[][] guardIds; HashSet<int>[] guardSet; Kit[] cmdKit; Kit[][] guardKits; HashSet<int> frameGuard;
        readonly Dictionary<int, Vector3> cmdAt = new Dictionary<int, Vector3>();   // отряд → где полководец в кадре (x, y, курс°) — личное знамя
        public Vector3? CmdAt(int ui) => cmdAt.TryGetValue(ui, out var v) ? v : (Vector3?)null;
        // круг поединка: утоптанная земля кольцом (стража стоит по нему)
        void DuelRing(DuelRec d, float t)
        {
            var px = men.Get("util/px"); var solid = new Vector4(0, 0, 1, 0);
            float a0 = Mathf.Clamp01((t - d.StartT) / 1.5f), fade = float.IsNaN(d.EndT) ? 1 : Mathf.Clamp01(1 - (t - d.EndT) / 3);
            var dust = new Color32(196, 170, 120, (byte)(110 * a0 * fade));
            for (int k = 0; k < 36; k++)
            {
                float a = k * Mathf.PI * 2 / 36, seg = d.R * Mathf.PI * 2 / 36 * 1.1f;
                deadTop.Quad(px, Aff.At(d.X + Mathf.Cos(a) * d.R, d.Y + Mathf.Sin(a) * d.R).R(a).S(5.5f, seg * 10), dust, solid);
            }
        }
        void PickCommand(int i)
        {
            cmdId[i] = -1; guardIds[i] = new int[0]; guardSet[i] = null; cmdKit[i] = null; guardKits[i] = null;
            if (rec.Units[i].Commander <= 0 || rec.Men.Count == 0 || rec.Frames.Count == 0) return;
            var mf = rec.Men[0][i]; var fr = rec.Frames[0][i];
            float h = fr[2] * Mathf.Deg2Rad, dep = (float)rec.Units[i].Depth;
            float bx = fr[0] + Mathf.Sin(h) * dep * 0.2f, by = fr[1] - Mathf.Cos(h) * dep * 0.2f;   // как знамя отряда
            var alive = new List<int>();
            for (int id = 1; id < mf.Xyh.Length / 3; id++) if (!float.IsNaN(mf.Xyh[3 * id])) alive.Add(id);
            if (alive.Count == 0) return;
            float D(int id, float x, float y) { float dx = mf.Xyh[3 * id] - x, dy = mf.Xyh[3 * id + 1] - y; return dx * dx + dy * dy; }
            int c = alive.OrderBy(id => D(id, bx, by)).First();
            float cx = mf.Xyh[3 * c], cy = mf.Xyh[3 * c + 1];
            int n = Mathf.Clamp(alive.Count / 10, 4, 12);
            cmdId[i] = c; guardIds[i] = alive.Where(id => id != c).OrderBy(id => D(id, cx, cy)).Take(n).ToArray();
            guardSet[i] = new HashSet<int>(guardIds[i]);
            string st = ForceStyle ?? rec.Units[i].Style;
            cmdKit[i] = Kits.Commander(rec.Units[i].Id, looks[i], st); guardKits[i] = Kits.Guard(rec.Units[i].Id, looks[i], st);
        }
        Recording rec;
        public bool Ok => men != null && horses != null && dead != null;

        // по отряду: доля «древки к бою» по кадрам (В13) и была ли рядом вражья линия в последнем проверенном кадре
        List<float>[] lowL; bool[] lowNear;
        // стрелы отряда по времени вылета — номера в rec.Arrows (дописываются по мере записи)
        List<int>[] arrowsOf; int arrowsSeen, rewindsSeen;

        static Mesh NewMesh() { var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.MarkDynamic(); return m; }

        public MenView(Transform parent)
        {
            men = ArtAtlas.Load("men"); horses = ArtAtlas.Load("horses"); dead = ArtAtlas.Load("dead");
            if (!Ok) return;
            var sh = Shader.Find("Journal/Men");
            menMat = Mat(sh, men); horseMat = Mat(sh, horses); deadMat = Mat(sh, dead);
            if (!lightSet) { Shader.SetGlobalFloat("_JLight", 1); lightSet = true; }
            // слои снизу вверх: кровь → павшие → их головы, оружие, щиты и упавшие стрелы → кони → бойцы → стрелы в воздухе, вспышки
            Layer(parent, "Кровь", decalMesh, menMat, 4);
            Layer(parent, "Павшие", deadMesh, deadMat, 5);
            Layer(parent, "Оружие павших и стрелы на земле", deadTopMesh, menMat, 6);
            Layer(parent, "Кони", horseMesh, horseMat, 9);
            Layer(parent, "Бойцы", menMesh, menMat, 10);
            Layer(parent, "Стрелы в полёте", airMesh, menMat, 20);
        }
        // материал атласа: рисунок и карта объёма (ArtNormals, <атлас>_n) — свет и блеск металла (В15)
        static bool lightSet;
        static Material Mat(Shader sh, ArtAtlas a)
        {
            var m = new Material(sh) { mainTexture = a.Tex };
            if (a.Normals != null) { m.SetTexture("_NormalTex", a.Normals); m.SetFloat("_JHasNormals", 1); }
            return m;
        }
        // свет вкл/выкл (сравнить с плоским рисунком полигона)
        public static bool Light { get => Shader.GetGlobalFloat("_JLight") > 0.5f; set { Shader.SetGlobalFloat("_JLight", value ? 1 : 0); lightSet = true; } }
        static void Layer(Transform parent, string name, Mesh mesh, Material mat, int order)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.sortingOrder = order;
        }

        // стиль облика всем отрядам (В16) — посмотреть запись в другом стиле; null — как в данных
        public static string ForceStyle;
        public void Restyle() { if (rec != null) SetRecording(rec); }

        public void SetRecording(Recording r)
        {
            rec = r;
            int n = r.Units.Count;
            kits = new Kit[n][]; looks = new string[n];
            cmdId = new int[n]; guardIds = new int[n][]; guardSet = new HashSet<int>[n]; cmdKit = new Kit[n]; guardKits = new Kit[n][];
            lowL = new List<float>[n]; lowNear = new bool[n]; arrowsOf = new List<int>[n]; arrowsSeen = 0; vis = new Vis[n][]; ucs = new UC[n];
            for (int i = 0; i < n; i++)
            {
                looks[i] = Kits.LookOf(r.Units[i].Tpl, r.Units[i].Type);
                kits[i] = Kits.Of(r.Units[i].Id, looks[i], ForceStyle ?? r.Units[i].Style);
                // полигон: станции с заданным оружием (двуручная секира, булава) — облик меняем здесь, движок оружия не знает
                if (r.Name != null && r.Name.StartsWith("Полигон") && ViewerScenes.PolyKit.TryGetValue(r.Units[i].Id, out var pk))
                    for (int j = 0; j < kits[i].Length; j++)
                    {
                        var k = kits[i][j].Copy(); k.Weapon = pk.w; k.Base = Kits.Base(pk.w);
                        if (pk.noShield) { k.ShieldTop = null; k.ShieldFlat = null; }
                        kits[i][j] = k;
                    }
                lowL[i] = new List<float>(); arrowsOf[i] = new List<int>();
                PickCommand(i);
            }
        }

        // ── сетка из четырёхугольников ──
        sealed class Batch
        {
            public readonly List<Vector3> V = new List<Vector3>(); public readonly List<Color32> C = new List<Color32>();
            public readonly List<Vector2> U = new List<Vector2>(); public readonly List<Vector4> P = new List<Vector4>(); public readonly List<int> I = new List<int>();
            public readonly List<Vector4> X = new List<Vector4>();   // куда в мире смотрят оси текстуры u, v — для света (В15)
            public void Clear() { V.Clear(); C.Clear(); U.Clear(); P.Clear(); X.Clear(); I.Clear(); }
            public void Quad(Part p, Aff m, Color32 col, Vector4 prm)
            {
                if (!p.Ok) return;
                int b = V.Count;
                Add(m, p.X0, p.Y0); Add(m, p.X1, p.Y0); Add(m, p.X1, p.Y1); Add(m, p.X0, p.Y1);
                U.Add(new Vector2(p.U0, p.V1)); U.Add(new Vector2(p.U1, p.V1)); U.Add(new Vector2(p.U1, p.V0)); U.Add(new Vector2(p.U0, p.V0));
                // u — вдоль +x части: (a, b) карты → мир (a, −b); v — к переду (−y части): (−c, −d) карты → мир (−c, d)
                float ul = Mathf.Sqrt(m.a * m.a + m.b * m.b), vl = Mathf.Sqrt(m.c * m.c + m.d * m.d);
                var ax = new Vector4(ul > 1e-6f ? m.a / ul : 1, ul > 1e-6f ? -m.b / ul : 0, vl > 1e-6f ? -m.c / vl : 0, vl > 1e-6f ? m.d / vl : 1);
                for (int k = 0; k < 4; k++) { C.Add(col); P.Add(prm); X.Add(ax); }
                I.Add(b); I.Add(b + 1); I.Add(b + 2); I.Add(b); I.Add(b + 2); I.Add(b + 3);
            }
            void Add(Aff m, float x, float y) => V.Add(new Vector3(m.a * x + m.c * y + m.e, -(m.b * x + m.d * y + m.f), 0));
            public void To(Mesh mesh)
            {
                mesh.Clear();
                mesh.SetVertices(V); mesh.SetColors(C); mesh.SetUVs(0, U); mesh.SetUVs(1, P); mesh.SetUVs(2, X); mesh.SetTriangles(I, 0);
                mesh.bounds = new Bounds(Vector3.zero, new Vector3(1e6f, 1e6f, 10));
            }
        }

        // ── позы и движения (как в полигоне) ──
        static float H(int a, int b) => (float)Kits.Hash(a, b);
        static float Frac(float v) => v - Mathf.Floor(v);
        static float Ease(float p) => p * p * (3 - 2 * p);
        static float[] Mix(float[] a, float[] b, float e) { var r = new float[5]; for (int i = 0; i < 5; i++) r[i] = a[i] + (b[i] - a[i]) * e; return r; }
        static Aff Pose(Aff m, float[] p) => m.P(p[0], p[1], p[2], p[3], p[4]);
        internal static bool Thrust(string w) => w == "spear" || w == "fork" || w == "pike" || w == "lance";
        // какой удар (fKind пробы): колющие колют; алебарда, нагината, секира — то сбоку, то сверху; мечи и сабли чаще рубят,
        // иногда колют; топоры, булавы, дубины — сверху и сбоку. Каждый удар выбирается заново — у соседей разный порядок
        static string Kind(string w, int s, int blow)
        {
            string b = Kits.Base(w);
            if (w == "halberd" || w == "naginata" || w == "daneaxe") return H(s * 7 + blow, 42) < 0.5f ? "swing" : "chop";
            if (Thrust(b)) return "thrust";
            if (b == "sword") return H(s * 7 + blow, 41) < 0.35f ? "thrust" : "swing";
            return H(s * 7 + blow, 42) < 0.5f ? "chop" : "swing";
        }

        // поза в покое: где оружие и щит, [x, y, поворот, масштаб поперёк, вдоль]; low — насколько опустили древки (В13):
        // 0 — стоймя (марш, покой), 1 — к бою: копья в 2 передних шеренгах, пики в 4, передняя — первой
        static (float[] W, float[] Sh) Rest(Kit k, int rank, float low)
        {
            float[] W = null, Sh = null;
            string w = k.Base;
            if (w == "spear" || w == "fork") W = Mix(new[] { 0.21f, -0.06f, 0.15f, 1, 0.2f }, new[] { 0.2f, -0.1f, 0, 1, 1 }, rank < 2 ? Ease(Mathf.Clamp01(low * 1.25f - rank * 0.2f)) : 0);
            else if (w == "pike") W = Mix(new[] { 0.15f, -0.04f, 0.1f, 1, 0.12f }, new[] { rank % 2 == 1 ? -0.3f : 0.12f, 0, 0, 1, 1 }, rank < 4 ? Ease(Mathf.Clamp01(low * 1.4f - rank * 0.13f)) : 0);
            else if (w == "lance") W = new[] { 0.22f, 0.05f, 0.05f, 1, 0.24f };
            else if (w != "bow" && w != "crossbow") W = new[] { 0.22f, -0.06f, 0.3f, 1, 0.65f };
            // щит в руке сверху виден ребром (В18): перед собой у левого плеча; у всадника — вдоль левого бока
            if (k.ShieldTop != null) Sh = k.Horse ? new[] { -0.29f, 0.05f, Mathf.PI / 2, 1, 1 } : k.ShieldShape == "buckler" ? new[] { -0.25f, -0.12f, -0.2f, 1, 1 } : new[] { -0.24f, -0.15f, -0.6f, 0.9f, 1 };
            return (W, Sh);
        }
        // удары (В8, В13): доля круга удара p 0…1
        // Кривая удара (разбор клипа автора, docs/combat-reference.md, Р1): замах → пауза → быстрый удар → оружие на цели →
        // возврат. p — секунды круга удара, касание — на 0,45 (миг удара из движка); вне движка — доля своего ритма.
        // Времена — наблюдение из клипа: замах 130–200 мс, пауза 150–200, удар 120–130, на цели 230–330, возврат 220–300
        static float ThrustOff(float p)   // колющие: остриё назад, пауза, выпад, держит на цели, возврат
        {
            if (p < 0.13f) return 0.2f * EaseOut(p / 0.13f);
            if (p < 0.33f) return 0.2f;
            if (p < 0.45f) return 0.2f - 0.7f * ((p - 0.33f) / 0.12f);
            if (p < 0.78f) return -0.5f;
            return -0.5f + 0.5f * Ease((p - 0.78f) / 0.22f);
        }
        static (float r, float sy) SwingAng(float p)   // рубящие сбоку: дуга вокруг кисти ~150° (Р2)
        {
            if (p < 0.18f) { float e = EaseOut(p / 0.18f); return (0.3f + 1.25f * e, 0.65f - 0.25f * e); }
            if (p < 0.33f) return (1.55f, 0.4f);
            // удар кончается на цели (оружие лежит на ней, как у образца), а не проносится сквозь неё
            if (p < 0.47f) { float e = (p - 0.33f) / 0.14f; return (1.55f - 1.75f * e, 0.4f + 0.6f * e); }
            if (p < 0.7f) return (-0.2f, 1);
            { float e = Ease((p - 0.7f) / 0.3f); return (-0.2f + 0.5f * e, 1 - 0.35f * e); }
        }
        static (float y, float sy) ChopPose(float p)   // сверху (В13): замах вверх — оружие к нам, видно коротким; удар вниз-вперёд
        {
            if (p < 0.2f) { float e = EaseOut(p / 0.2f); return (-0.08f + 0.1f * e, 0.65f - 0.5f * e); }
            if (p < 0.33f) return (0.02f, 0.15f);
            if (p < 0.46f) { float e = (p - 0.33f) / 0.13f; return (0.02f - 0.2f * e, 0.15f + 0.95f * e); }
            if (p < 0.66f) return (-0.18f, 1.1f);
            { float e = Ease((p - 0.66f) / 0.34f); return (-0.18f + 0.1f * e, 1.1f - 0.45f * e); }
        }
        // корпус в ударе (Р3): на замахе плечо уходит назад (+0,5), по удару — вперёд (−1), держит, возврат
        static float Twist(float p)
        {
            if (p < 0.18f) return 0.5f * EaseOut(p / 0.18f);
            if (p < 0.33f) return 0.5f;
            if (p < 0.46f) return 0.5f - 1.5f * ((p - 0.33f) / 0.13f);
            if (p < 0.7f) return -1;
            return -1 + Ease((p - 0.7f) / 0.3f);
        }
        static float EaseOut(float x) { x = Mathf.Clamp01(x); return 1 - (1 - x) * (1 - x); }
        // бегущий оглядывается через плечо (В13): почти половина — раз в 2–4 с на полсекунды
        static float LookBack(float t, int s)
        {
            if (H(s, 43) > 0.45f) return 0;
            float u = Frac(t / (2 + 2 * H(s, 44)) + H(s, 45));
            return u < 0.18f ? (H(s, 46) < 0.5f ? -0.9f : 0.9f) * Mathf.Sin(u / 0.18f * Mathf.PI) : 0;
        }
        // взгляд по сторонам: раз в несколько секунд боец поворачивает голову и плечи
        static float Glance(float t, int s)
        {
            int slot = Mathf.FloorToInt(t / 3 + H(s, 9) * 3);
            if (H(s * 7 + slot, 11) > 0.35f) return 0;
            return (H(s + slot, 12) - 0.5f) * 0.9f * Mathf.Sin(Frac(t / 3 + H(s, 9) * 3) * Mathf.PI);
        }
        static bool Drops(int s) => H(s, 21) < 0.45f;   // кто бросает оружие на бегу (В11)

        // конь из частей (В13): места ног, корень хвоста и шеи; аллюр по скорости — шаг, рысь, галоп
        static readonly float[,] HLeg = { { -0.17f, -0.5f }, { 0.17f, -0.5f }, { -0.17f, 0.66f }, { 0.17f, 0.66f } };   // ЛП, ПП, ЛЗ, ПЗ
        sealed class Gait { public float Amp, Nod, NodN, Tail, Bob; public float[] Off; }
        static readonly Gait Walk = new Gait { Amp = 0.15f, Off = new[] { 0.25f, 0.75f, 0, 0.5f }, Nod = 0.04f, NodN = 2, Tail = 0.1f, Bob = 0.008f };
        static readonly Gait Trot = new Gait { Amp = 0.22f, Off = new[] { 0, 0.5f, 0.5f, 0 }, Nod = 0.012f, NodN = 2, Tail = 0.07f, Bob = 0.025f };
        static readonly Gait Gallop = new Gait { Amp = 0.32f, Off = new[] { 0.4f, 0.5f, 0, 0.1f }, Nod = 0.06f, NodN = 1, Tail = 0.18f, Bob = 0.035f };
        readonly float[] legs = new float[4];
        // поза коня: ноги (сдвиг вперёд со знаком минус), кивок, хвост (рад), качка всадника. Г124 (по ролику Iron Kings): на ходу
        // голова кивает в такт шагу (фаза — по пройденному пути), хвост машет, на бегу сильнее; act — «на ходу» 0…1: после
        // остановки кивок и хвост гаснут плавно. Стоит дольше 1,5 с — у каждого свой распорядок по 5 с: щиплет траву
        // (graze 0…1 — голова вниз и вперёд), встряхивается (shake — голова мотается), машет хвостом, переступает
        void HorsePose(float v, float ph, float t, int s, float act, float still, out float nod, out float tail, out float bob, out float graze, out float shake)
        {
            var G = v < 0.35f ? null : v < 2.3f ? Walk : v < 4.8f ? Trot : Gallop;
            const float tau = 2 * Mathf.PI;
            float mNod = 0, mTail = 0;
            if (G != null)
            {
                for (int i = 0; i < 4; i++) legs[i] = -G.Amp * Mathf.Sin(tau * (ph - G.Off[i]));
                mNod = -G.Nod * Mathf.Sin(tau * G.NodN * ph); mTail = G.Tail * Mathf.Sin(tau * ph + 1); bob = G.Bob * Mathf.Sin(tau * 2 * ph);
            }
            else
            {
                legs[0] = legs[1] = legs[2] = legs[3] = 0; bob = 0;
                // догорающий шаг: кивок и хвост по последней фазе, гаснут с act
                mNod = -Walk.Nod * Mathf.Sin(tau * Walk.NodN * ph); mTail = Walk.Tail * 1.4f * Mathf.Sin(t * 4.5f + s);
            }
            float k = Mathf.Clamp01((still - 1.5f) / 1f) * (1 - act);   // покой набирается за секунду
            t = Time.time;   // покой — по часам экрана: между ходами время боя стоит, а конь живёт
            float iNod = 0.008f * Mathf.Sin(t * 0.8f + s), iTail = 0.04f * Mathf.Sin(t * 1.3f + s);   // дышит
            graze = 0; shake = 0;
            if (k > 0)
            {
                float tt = t + H(s, 33) * 20; int slot = Mathf.FloorToInt(tt / 5); float r = H(s * 17 + slot, 34), u = Frac(tt / 5);
                float pulse = Mathf.Sin(u * Mathf.PI);
                if (r < 0.24f) graze = k * Mathf.Clamp01(pulse * 2.5f);                                                  // щиплет траву
                else if (r < 0.34f && u > 0.3f && u < 0.5f) shake = k * 0.32f * Mathf.Sin((u - 0.3f) / 0.2f * Mathf.PI * 7) * Mathf.Sin((u - 0.3f) / 0.2f * Mathf.PI);   // встряхивается
                else if (r < 0.62f) iTail += k * 0.33f * Mathf.Sin(t * 7 + s) * pulse;                                   // машет хвостом
                else if (r < 0.8f) { legs[2] = -0.06f * pulse * k; }                                                       // переступает
                else if (r < 0.9f) { legs[3] = -0.06f * pulse * k; }
            }
            nod = Mathf.Lerp(iNod, mNod, act); tail = Mathf.Lerp(iTail, mTail, act);
        }
        // «дышащий» контур (Г124): у коня три заранее заданных чуть разных кадра по кругу, около 7 в секунду — штрих живой
        static Aff Boil(Aff a, int s, float t, float amt)
        {
            int k = (Mathf.FloorToInt(Time.time * 7 + H(s, 40) * 3) % 3 + 3) % 3;   // по часам экрана — дышит и на паузе
            float jx = (H(s * 3 + k, 41) - 0.5f) * amt, jy = (H(s * 3 + k, 42) - 0.5f) * amt, r = (H(s * 3 + k, 43) - 0.5f) * amt * 0.5f;
            return a.R(r).S(1 + jx, 1 + jy);
        }

        public void Hide() { foreach (var m in new[] { decalMesh, deadMesh, deadTopMesh, horseMesh, menMesh, airMesh }) m.Clear(); }

        // ── по кадру: схватки, стрелы над головой, древки к бою ──
        Dictionary<int, float>[] eng;                          // отряд → тело → куда враг (угол, рад)
        readonly HashSet<long> fire = new HashSet<long>();     // тела, куда через 1,5 с упадут стрелы: поднимают щиты
        readonly Dictionary<int, List<int>> grid = new Dictionary<int, List<int>>();
        readonly Stack<List<int>> listPool = new Stack<List<int>>();
        readonly List<float> gx = new List<float>(), gy = new List<float>(); readonly List<long> gk = new List<long>();
        static int Cell(float x, float y, float size) => (Mathf.FloorToInt(x / size) & 0xFFFF) << 16 | (Mathf.FloorToInt(y / size) & 0xFFFF);
        void GridClear() { foreach (var l in grid.Values) { l.Clear(); listPool.Push(l); } grid.Clear(); }
        void GridAdd(int key, int v) { if (!grid.TryGetValue(key, out var l)) grid[key] = l = listPool.Count > 0 ? listPool.Pop() : new List<int>(); l.Add(v); }

        void Engage(float[] fa, float[] fb, int a, int b)
        {
            var ia = rec.Units[a]; var ib = rec.Units[b];
            float db = (ib.Figs.Count > 0 ? (float)ib.Figs[0][1] : 5) / 2;
            for (int k = 0; 5 + 2 * k < fa.Length; k++)
            {
                float x = fa[4 + 2 * k], y = fa[5 + 2 * k];
                if (float.IsNaN(x)) continue;
                float best = float.MaxValue, bx = 0, by = 0;
                for (int j = 0; 5 + 2 * j < fb.Length; j++)
                {
                    float ex = fb[4 + 2 * j]; if (float.IsNaN(ex)) continue;
                    float dx = ex - x, dy = fb[5 + 2 * j] - y, d = dx * dx + dy * dy;
                    if (d < best) { best = d; bx = dx; by = dy; }
                }
                float reach = (k < ia.Figs.Count ? (float)ia.Figs[k][1] : 5) / 2 + db + 3;
                if (best < reach * reach) (eng[a] ??= new Dictionary<int, float>())[k] = Mathf.Atan2(by, bx);
            }
        }
        void PrepFrame(int f0, float t, Func<float, float, float, bool> In)
        {
            int n = rec.Units.Count;
            if (eng == null || eng.Length != n) eng = new Dictionary<int, float>[n];
            for (int i = 0; i < n; i++) eng[i]?.Clear();
            var F = rec.Frames[f0];
            if (rec.Fights.Count > 0)
            {
                var pairs = rec.Fights[Math.Min(f0, rec.Fights.Count - 1)];
                for (int q = 0; q + 1 < pairs.Length; q += 2) { Engage(F[pairs[q]], F[pairs[q + 1]], pairs[q], pairs[q + 1]); Engage(F[pairs[q + 1]], F[pairs[q]], pairs[q + 1], pairs[q]); }
            }
            // тела на экране — в сетку 10 м; стрелы, что упадут через 0–1,5 с рядом с телом, — щиты над головой
            fire.Clear(); GridClear(); gx.Clear(); gy.Clear(); gk.Clear();
            for (int ui = 0; ui < F.Length; ui++)
            {
                var a = F[ui];
                for (int k = 0; 5 + 2 * k < a.Length; k++)
                {
                    float x = a[4 + 2 * k], y = a[5 + 2 * k];
                    if (float.IsNaN(x) || !In(x, y, 12)) continue;
                    GridAdd(Cell(x, y, 10), gx.Count); gx.Add(x); gy.Add(y); gk.Add(ui * 100000L + k);
                }
            }
            if (gx.Count == 0) return;
            foreach (var ar in rec.Arrows)
            {
                if (ar.T0 > t || ar.T1 <= t || ar.T1 - t > 1.5f || float.IsInfinity(ar.T1) || !In(ar.X1, ar.Y1, 8)) continue;
                int cx = Mathf.FloorToInt(ar.X1 / 10), cy = Mathf.FloorToInt(ar.Y1 / 10);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        if (grid.TryGetValue(((cx + dx) & 0xFFFF) << 16 | ((cy + dy) & 0xFFFF), out var l))
                            foreach (var i in l) if (Mathf.Abs(gx[i] - ar.X1) < 6 && Mathf.Abs(gy[i] - ar.Y1) < 6) fire.Add(gk[i]);
            }
        }

        // древки к бою (В13): отряд в схватке или край врага ближе 30 м — опускают за 1,2 с, иначе поднимают за 2 с.
        // Отряд — отрезок своего фронта; зазор — между отрезками минус полглубины обоих; близость — раз в 3 кадра (0,6 с)
        static float SegDist(float ax, float ay, float bx, float by, float cx, float cy, float dx, float dy)
        {
            float Pt(float px, float py, float x0, float y0, float x1, float y1)
            {
                float vx = x1 - x0, vy = y1 - y0, L = vx * vx + vy * vy, u = L > 0 ? Mathf.Clamp01(((px - x0) * vx + (py - y0) * vy) / L) : 0;
                float ex = px - x0 - u * vx, ey = py - y0 - u * vy; return Mathf.Sqrt(ex * ex + ey * ey);
            }
            return Mathf.Min(Mathf.Min(Pt(ax, ay, cx, cy, dx, dy), Pt(bx, by, cx, cy, dx, dy)), Mathf.Min(Pt(cx, cy, ax, ay, bx, by), Pt(dx, dy, ax, ay, bx, by)));
        }
        float LowerAt(int ui, double ft)
        {
            var L = lowL[ui]; int N = rec.Frames.Count;
            if (L.Count < N)
            {
                float cur = L.Count > 0 ? L[L.Count - 1] : 0; var info = rec.Units[ui];
                for (int f = L.Count; f < N; f++)
                {
                    var p = rec.Frames[f][ui];
                    if (f % 3 == 0)
                    {
                        bool near = false;
                        float h = p[2] * Mathf.Deg2Rad, c = Mathf.Cos(h) * (float)info.Front / 2, s = Mathf.Sin(h) * (float)info.Front / 2;
                        for (int j = 0; j < rec.Units.Count && !near; j++)
                        {
                            var uj = rec.Units[j]; if (uj.Faction == info.Faction || rec.StateAt(j, f) == 2) continue;
                            var e = rec.Frames[f][j]; float he = e[2] * Mathf.Deg2Rad, ce = Mathf.Cos(he) * (float)uj.Front / 2, se = Mathf.Sin(he) * (float)uj.Front / 2;
                            if (SegDist(p[0] - c, p[1] - s, p[0] + c, p[1] + s, e[0] - ce, e[1] - se, e[0] + ce, e[1] + se) - (float)(info.Depth + uj.Depth) / 2 < 30) near = true;
                        }
                        lowNear[ui] = near;
                    }
                    bool fight = false;
                    if (rec.Fights.Count > 0) { var pr = rec.Fights[Math.Min(f, rec.Fights.Count - 1)]; for (int q = 0; q < pr.Length && !fight; q++) fight = pr[q] == ui; }
                    cur = lowNear[ui] || fight ? Mathf.Min(1, cur + (float)rec.Dt / 1.2f) : Mathf.Max(0, cur - (float)rec.Dt / 2);
                    L.Add(cur);
                }
            }
            int f0 = Mathf.Clamp((int)Math.Floor(ft), 0, N - 1), f1 = Math.Min(f0 + 1, N - 1);
            return L[f0] + (L[f1] - L[f0]) * (float)(ft - f0);
        }
        int StateSince(int ui, int f)
        {
            var L = rec.States?[ui]; if (L == null) return 0;
            int since = 0; for (int i = 0; i < L.Count && L[i] <= f; i += 2) since = L[i];
            return since;
        }
        // стрелы отряда — по времени вылета (в живой записи дописываются почти по порядку)
        void IndexArrows()
        {
            // запись укоротили (откат хода, приказы посреди хода — Г112) — указатель стрел заново: после отката стрел может
            // набраться больше прежнего, и старые номера указали бы на чужие стрелы или за край
            if (arrowsSeen > rec.Arrows.Count || rewindsSeen != rec.Rewinds) { foreach (var l0 in arrowsOf) l0.Clear(); arrowsSeen = 0; rewindsSeen = rec.Rewinds; }
            for (; arrowsSeen < rec.Arrows.Count; arrowsSeen++)
            {
                var ar = rec.Arrows[arrowsSeen]; if (ar.Unit < 0 || ar.Unit >= arrowsOf.Length) continue;
                var l = arrowsOf[ar.Unit]; int i = l.Count;
                while (i > 0 && rec.Arrows[l[i - 1]].T0 > ar.T0) i--;
                l.Insert(i, arrowsSeen);
            }
        }
        int LowerT0(List<int> idx, float t)   // первая стрела отряда с вылетом не раньше t
        {
            int lo = 0, hi = idx.Count;
            while (lo < hi) { int m = (lo + hi) >> 1; if (rec.Arrows[idx[m]].T0 < t) lo = m + 1; else hi = m; }
            return lo;
        }

        // ── кадр ──
        // Ap — фаза удара из движка (Б2; −1 — считать по своему ритму), Parry — сколько секунд назад принял удар на щит (−1 — нет)
        // MeleeFor — сколько секунд в схватке (−1 — нет), Down — сколько секунд лежит сбитый (−1 — стоит), Rise — сколько до подъёма
        // Impact — сколько секунд со сшибки коня (−1 — не было за 0,6 с); Second — второй ряд колет через плечо
        // Brace — защитник ждёт удара своего противника (0…1, к мигу удара — 1): щит или оружие навстречу
        // Z — высота над землёй (Г104: на стене 9 м, на башне 11)
        // Role — 1 полководец, 2 стража, 3 — свой командир отряда (Алекс 29.11.2026: он у каждого отряда), 0 — рядовой
        readonly Dictionary<int, int> arr0 = new Dictionary<int, int>(), side0 = new Dictionary<int, int>(), arrN = new Dictionary<int, int>();
        // щит бойца, нарисованного последним (DrawMan): середина, ось вдоль щита, поднят ли над головой — по ним ставятся стрелы в щите
        bool shOk, shRaise; float shX, shY, shAx, shAy;
        // Г138: сбитый щит и отбив острия — окна короче кадра записи, поэтому берём и следующий кадр (он знает то, что началось после этого)
        readonly Dictionary<int, (float at, float to)> ev1 = new Dictionary<int, (float, float)>(), ev2 = new Dictionary<int, (float, float)>(), ev3 = new Dictionary<int, (float, float)>();
        void Evs(MenFrame f, float t)
        {
            if (f.Ev == null) return;
            for (int k = 0; k < f.Ev.Length; k++)
            {
                float at = f.EvT[2 * k]; if (at > t) continue;
                int id = f.Ev[k] & 0xFFFFFF, kind = f.Ev[k] >> 24; var d = kind == 1 ? ev1 : kind == 2 ? ev2 : ev3;
                if (!d.TryGetValue(id, out var was) || was.at < at) d[id] = (at, f.EvT[2 * k + 1]);
            }
        }
        // Г138: комплект стрелка с запасным оружием в руке (лук убран); null — запасного нет
        readonly Dictionary<Kit, Kit> sideKits = new Dictionary<Kit, Kit>();
        Kit SideKit(Kit k)
        {
            if (sideKits.TryGetValue(k, out var s)) return s;
            if (k.Side != null && k.Side != "none") { s = k.Copy(); s.Weapon = k.Side; s.Base = Kits.Base(k.Side); s.BowPart = null; }
            return sideKits[k] = s;
        }
        struct ManP { public byte Role; public float X, Y, Face, Sp, Ph, Shot, Ap, Parry, MeleeFor, Down, Rise, Impact, Brace, Z, HeadYaw, Act, Still; public int Id, Seed, Rank, Fig, Blow; public bool Atk, Vis, Second, Mel, WPar, Low; public byte Kind, Hurt, Out, Side, ArrOut, ArrCnt; public int ArrK; public float LanceLost, SwordAt, Reach, ArrAge, ArrRel, SideAt, KnAt, KnTo, BtAt, TpAt, TpTo; public Kit Kit; }
        // Out — исход своего удара (Г138: 1 мимо, 2 на щит, 3 отбит, 4 на доспех, 5 ранен, 6 пал), Side — сторона удара (0 слева, 1 справа),
        // Reach — расстояние до цели удара, м (0 — неизвестно): оружие останавливается на цели, а не проходит сквозь неё (Алекс 01.12.2026)
        int curFi;   // кадр записи, который сейчас рисуем (для расстояния до противника)
        // Алекс 01.12.2026: пика — не дальше PikeCone от курса строя (иначе древки задних шеренг ложатся поперёк строя);
        // опущенное древко останавливается у первого врага на пути, а не проходит сквозь него
        const float PikeCone = 20 * Mathf.Deg2Rad;
        float curCourse; bool curCourseOk;   // курс строя — средний курс бойцов отряда
        int gridFrame = -1; readonly Dictionary<long, int> gHead = new Dictionary<long, int>(); readonly List<float> gX = new List<float>(), gY = new List<float>(); readonly List<int> gNext = new List<int>(), gFac = new List<int>();
        static long GKey(int cx, int cy) => (long)cx << 32 | (uint)cy;
        void BuildGrid(int fi)
        {
            gridFrame = fi; gHead.Clear(); gX.Clear(); gY.Clear(); gNext.Clear(); gFac.Clear();
            if (fi >= rec.Men.Count) return;
            var fr = rec.Men[fi];
            for (int u = 0; u < fr.Length; u++)
            {
                var mf = fr[u]; if (mf?.Xyh == null) continue; int fac = rec.Units[u].Faction;
                for (int id = 1; 3 * id + 1 < mf.Xyh.Length; id++)
                {
                    float x = mf.Xyh[3 * id]; if (float.IsNaN(x)) continue; float y = mf.Xyh[3 * id + 1];
                    long k = GKey(Mathf.FloorToInt(x / 2), Mathf.FloorToInt(y / 2));
                    gNext.Add(gHead.TryGetValue(k, out int h) ? h : -1); gHead[k] = gX.Count; gX.Add(x); gY.Add(y); gFac.Add(fac);
                }
            }
        }
        // ближайший враг на луче (dx, dy) от (x, y) не дальше len: расстояние вдоль луча, м; −1 — никого
        float FirstFoe(float x, float y, float dx, float dy, float len, int fac)
        {
            if (gridFrame != curFi) BuildGrid(curFi);
            float ex = x + dx * len, ey = y + dy * len, best = -1;
            int x0 = Mathf.FloorToInt((Mathf.Min(x, ex) - 0.4f) / 2), x1 = Mathf.FloorToInt((Mathf.Max(x, ex) + 0.4f) / 2), y0 = Mathf.FloorToInt((Mathf.Min(y, ey) - 0.4f) / 2), y1 = Mathf.FloorToInt((Mathf.Max(y, ey) + 0.4f) / 2);
            for (int cx = x0; cx <= x1; cx++) for (int cy = y0; cy <= y1; cy++)
            {
                if (!gHead.TryGetValue(GKey(cx, cy), out int i)) continue;
                for (; i >= 0; i = gNext[i])
                {
                    if (gFac[i] == fac) continue;
                    float px = gX[i] - x, py = gY[i] - y, f = px * dx + py * dy;
                    if (f < 0.3f || f > len || Mathf.Abs(px * dy - py * dx) > 0.42f) continue;
                    if (best < 0 || f < best) best = f;
                }
            }
            return best;
        }
        // Г138, бой двоих: Kind — вид удара из движка (1 колющий, 2 рубящий, 3 сверху; 0 — выбирает рисунок); WPar — удар отбит оружием;
        // Low — копьё или пика опущены (из движка); Hurt — ранен, но в строю: 1 + зона | сторона << 3; LanceLost, SwordAt — всадник сломал
        // или бросил копьё и когда меч в руке (NaN — копьё при нём)
        readonly Dictionary<int, int> ix0 = new Dictionary<int, int>(), ix1 = new Dictionary<int, int>(), hurt0 = new Dictionary<int, int>(), lance0 = new Dictionary<int, int>();
        readonly HashSet<int> low0 = new HashSet<int>();
        readonly List<(float x, float y, float face, float age)> stars = new List<(float, float, float, float)>(), glints = new List<(float, float, float, float)>();
        static void Idx(Dictionary<int, int> d, MenFrame f) { d.Clear(); if (f?.Eng == null || f.St == null) return; for (int k = 0; k < f.Eng.Length; k++) d[f.Eng[k]] = k; }
        // парные поединки: по кому и когда придётся ближайший удар (отряд << 32 | боец → миг удара), на кадр
        readonly Dictionary<long, float> incoming = new Dictionary<long, float>();
        int curUnit;   // отряд, которого бойцов сейчас рисуем (для MenMelee)
        void Incoming(int f0, float t)
        {
            incoming.Clear();
            for (int f = f0; f <= Math.Min(f0 + 1, rec.Men.Count - 1); f++)
                foreach (var mf in rec.Men[f])
                {
                    if (mf?.EngFoe == null) continue;
                    for (int k = 0; k < mf.EngFoe.Length; k++)
                    {
                        int foe = mf.EngFoe[k]; if (foe < 0) continue;
                        long key = (long)(foe >> 20) << 32 | (uint)(foe & 0xFFFFF);
                        foreach (float T in new[] { mf.EngSw[k], mf.EngNx[k] })
                        {
                            if (float.IsNaN(T) || T - t < -0.15f || T - t > 0.45f) continue;
                            if (!incoming.TryGetValue(key, out var was) || Math.Abs(T - t) < Math.Abs(was - t)) incoming[key] = T;
                        }
                    }
                }
        }
        readonly HashSet<int> figAtk = new HashSet<int>();
        readonly List<ManP> M = new List<ManP>();
        readonly Dictionary<int, float> figTop = new Dictionary<int, float>();
        readonly HashSet<long> fallenNow = new HashSet<long>();
        readonly Dictionary<int, (float sw, float nx, float pa)> mel0 = new Dictionary<int, (float, float, float)>(), mel1 = new Dictionary<int, (float, float, float)>();
        readonly List<(float x, float y, float face, float reach, float ap)> sparks = new List<(float, float, float, float, float)>();
        readonly List<(float x, float y, float face, float age)> clangs = new List<(float, float, float, float)>();   // удар на щит: искра у щита
        readonly Dictionary<int, (float at, float end)> down0 = new Dictionary<int, (float, float)>();
        // где боец нарисован (сглаживание): сдвиг от середины отряда и его скорость, где был, ход и фаза шага, доля «в схватке»,
        // с какого времени в схватке; Dx, Dy — нарисован минус место в движке (павший ляжет там, где его видели)
        // Fd, Ft — нарисованный курс и когда (курс не быстрее поворота тела); у коня (Г124): Hf — курс, сглаженный от дрожи, Hy —
        // поворот головы, Act — «на ходу» 0…1 (после остановки гаснет плавно), Stop — когда последний раз шёл
        struct Vis { public float T, Ex, Ey, Vx, Vy, Px, Py, Sp, Ph, Melee, Since, Dx, Dy, Cx, Cy, Fd, Ft, Hf, Hy, Act, Stop; }
        Vis[][] vis;
        // середина отряда для сглаживания бойцов — плавная (Г118, 14.10): между кадрами записи она шла по прямой, и на стыке
        // кадров её скорость менялась скачком (рамка строя в сшибке — до 19 м/с вбок за кадр); пружина бойцов считает от
        // середины и несла этот скачок всем бойцам разом — «рывок вбок» в мериле. Теперь середина — пружина за CenterSt с
        // (скорость непрерывна), скачок рамки уходит в смещения бойцов и гасится их пружиной. Скачок дальше 20 м — сразу
        struct UC { public bool On; public float T, X, Y, Vx, Vy; }
        UC[] ucs;
        // CenterMode: 0 — рамка строя по прямой между кадрами (до 14.10), 1 — рамка пружиной, 2 — середина самих бойцов (их пути
        // плавные, рамка же в сшибке перескакивает), 3 — середина бойцов пружиной CenterSt (в рубке среднее дрожит вместе с давкой).
        // Мерило Г118, учебное поле, 7 ходов: 0 — конь вбок 5,5 % / наиб. 22,8 (рывок 19 м/с на 20,4 с), 2 — 7,5 % / 15,1,
        // 3 при 0,3 с — 5,7 % / 13,1, назад наиб. 20,7 → 9,2, рывка нет
        public static int CenterMode = 3; public static float CenterSt = 0.3f;
        public static bool CenterSmooth { get => CenterMode == 1; set => CenterMode = value ? 1 : 0; }
        void SmoothCenter(int ui, float t, ref float x, ref float y)
        {
            if ((CenterMode != 1 && CenterMode != 3) || ucs == null || ui >= ucs.Length) return;
            ref var c = ref ucs[ui]; float dt = t - c.T, dx = x - c.X, dy = y - c.Y;
            if (!c.On || dt < 0 || dt > 0.5f || dx * dx + dy * dy > 400) { c = new UC { On = true, T = t, X = x, Y = y }; return; }
            if (dt > 0)
            {
                c.X = Mathf.SmoothDamp(c.X, x, ref c.Vx, CenterSt, Mathf.Infinity, dt);
                c.Y = Mathf.SmoothDamp(c.Y, y, ref c.Vy, CenterSt, Mathf.Infinity, dt);
                c.T = t;
            }
            x = c.X; y = c.Y;
        }
        Vis[] VisOf(int ui, int n)
        {
            var a = vis[ui];
            if (a == null || a.Length < n) { var b = new Vis[n + n / 4 + 16]; if (a != null) Array.Copy(a, b, a.Length); vis[ui] = a = b; }
            return a;
        }

        public void Draw(double t, Color32[] unitCol, Rect view, float ppm)
        {
            if (!Ok || rec == null || rec.Frames.Count == 0) return;
            decals.Clear(); corpses.Clear(); deadTop.Clear(); horseB.Clear(); menB.Clear(); air.Clear(); sparks.Clear(); clangs.Clear(); stars.Clear(); glints.Clear(); cmdAt.Clear();
            double ft = t / rec.Dt; int f0 = Math.Min((int)Math.Floor(ft), rec.Frames.Count - 1), f1 = Math.Min(f0 + 1, rec.Frames.Count - 1); float q = (float)(ft - f0);
            float t32 = (float)t;
            bool In(float x, float y, float pad) => x > view.xMin - pad && x < view.xMax + pad && y > view.yMin - pad && y < view.yMax + pad;
            IndexArrows();
            PrepFrame(f0, t32, In);
            if (rec.MenMelee) Incoming(f0, t32);
            // павшие между кадрами (Б2: в миг удара) — уже лежат, живыми их не рисуем
            fallenNow.Clear();
            for (int i = rec.Dead.Count - 1; i >= 0 && rec.Dead[i].Frame > f0; i--)
                if (rec.Dead[i].Frame == f0 + 1 && rec.Dead[i].T <= t32 && rec.Dead[i].Man > 0) fallenNow.Add((long)rec.Dead[i].Unit << 32 | (uint)rec.Dead[i].Man);
            DrawDead(t, f0, unitCol, In);
            DrawDropped(f0, unitCol, In);
            // ── бойцы ──
            var shadow = new Color32(24, 18, 8, 80); var soft = men.Get("util/soft");
            for (int ui = 0; ui < rec.Units.Count; ui++)
            {
                int st = rec.StateAt(ui, f0); if (st == 2 || f0 >= rec.Men.Count || !rec.Visible(ui, f0, BattleViewer.ViewSide)) continue;   // туман (Г18)
                DrawUnit(ui, rec.Men[f0][ui], rec.Men[Math.Min(f1, rec.Men.Count - 1)][ui], q, st, ft, t32, unitCol[ui], In, soft, shadow, ppm);
            }
            // вспышки ударов (В13): в миг удара у острия — звёздочка, за 0,1 с вырастает и гаснет
            var spark = men.Get("util/spark");
            foreach (var (x, y, face, reach, ap) in sparks)
            {
                float e = (ap - 0.42f) / 0.08f, k2 = 0.6f + 0.8f * e;
                air.Quad(spark, Aff.At(x, y).R(face).T(0.2f, reach).S(k2, k2), new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(1 - e))), Vector4.zero);
            }
            // удар на щит: у щита искра, за 0,12 с вырастает, поворачивается и гаснет
            var solidC = new Vector4(0, 0, 1, 0);
            foreach (var (x, y, face, age) in clangs)
            {
                float e = age / 0.12f, k2 = 0.45f + 0.8f * e;
                air.Quad(spark, Aff.At(x, y).R(face).T(-0.28f, -0.4f).R(e * 0.9f).S(k2, k2), new Color32(255, 238, 190, (byte)(255 * (1 - e))), solidC);
            }
            // Г138: отбит оружием — тёмная звезда между клинками, 0,33 с; принят на доспех — холодный блик, 0,15 с, крови нет
            foreach (var (x, y, face, age) in stars)
            {
                float e = age / 0.33f, k2 = 0.55f + 0.5f * e;
                air.Quad(spark, Aff.At(x, y).R(face).T(0.12f, -0.45f).R(e * 0.6f).S(k2, k2), new Color32(24, 20, 14, (byte)(235 * (1 - e * e))), solidC);
            }
            foreach (var (x, y, face, age) in glints)
            {
                float e = age / 0.15f, k2 = 0.5f + 0.6f * e;
                air.Quad(spark, Aff.At(x, y).R(face).T(0, -0.12f).S(k2, k2), new Color32(205, 228, 255, (byte)(255 * (1 - e))), solidC);
            }
            DrawLoose(t32, In, unitCol, ppm);
            DrawArrows(t32, In, ppm);
            decals.To(decalMesh); corpses.To(deadMesh); deadTop.To(deadTopMesh); horseB.To(horseMesh); menB.To(menMesh); air.To(airMesh);
        }

        // ── отряд: бойцы движка (Г75) с их местами и курсами; что каждый делает — по схваткам, стрелам и состоянию ──
        void DrawUnit(int ui, MenFrame m0, MenFrame m1, float q, int st, double ft, float t, Color32 col, Func<float, float, float, bool> In, Part soft, Color32 shadow, float ppm)
        {
            var info = rec.Units[ui]; var ks = kits[ui]; string look = looks[ui]; curUnit = ui; unitMel = false;
            bool horse = look == "lance" || look == "barded", flee = st == 1 || st == 3;
            int fi = Math.Min((int)ft, rec.Frames.Count - 1);
            bool cheer = st == 4 && (fi - StateSince(ui, fi)) * rec.Dt < 4;   // сплотились (БД4) — первые 4 с ликуют
            float rd = (float)info.RankDepth, low = LowerAt(ui, ft);
            int fd = 1; foreach (var fg in info.Figs) fd = Math.Max(fd, Mathf.RoundToInt((float)fg[1] / rd));
            // бойцы — с местом, курсом, скоростью и фазой шага (между кадрами — плавно)
            M.Clear();
            int n = m0.Xyh.Length / 3; bool anyVis = false;
            curFi = fi;
            if (rec.MenMelee) { Fill(mel0, m0); Fill(mel1, m1); Downs(m0); unitMel = mel0.Count > 0; }
            hurt0.Clear(); low0.Clear(); lance0.Clear(); ix0.Clear(); ix1.Clear(); arr0.Clear(); side0.Clear();
            arrN.Clear();
            if (m0.Arr != null) for (int k = 0; k < m0.Arr.Length; k++) { int ai = m0.Arr[k] & 0xFFFFFF; arr0[ai] = k; arrN[ai] = arrN.TryGetValue(ai, out var an) ? an + 1 : 1; }
            if (m0.Side != null) for (int k = 0; k < m0.Side.Length; k++) side0[m0.Side[k]] = k;
            ev1.Clear(); ev2.Clear(); ev3.Clear(); Evs(m0, t); Evs(m1, t);
            if (rec.Pairs)
            {
                Idx(ix0, m0); Idx(ix1, m1);
                if (m0.Hurt != null) foreach (int h in m0.Hurt) hurt0[h & 0xFFFFFF] = h;
                if (m0.Low != null) foreach (int l in m0.Low) low0.Add(l);
                if (m0.Lance != null) for (int k = 0; k < m0.Lance.Length; k++) lance0[m0.Lance[k]] = k;
            } else { mel0.Clear(); mel1.Clear(); down0.Clear(); }
            var efv = flee ? null : eng[ui];
            // середина отряда в кадре — бойцов сглаживаем относительно неё (на марше не отстают, дрожь в схватке гаснет)
            var ua = rec.Frames[fi][ui]; var ub = rec.Frames[Math.Min(fi + 1, rec.Frames.Count - 1)][ui];
            float ucx = ua[0] + (ub[0] - ua[0]) * q, ucy = ua[1] + (ub[1] - ua[1]) * q;
            if (CenterMode >= 2)
            {
                double sx = 0, sy = 0; int cnt = 0; var a0 = m0.Xyh; var a1 = m1.Xyh;
                for (int id = 1; 3 * id + 1 < a0.Length && 3 * id + 1 < a1.Length; id++)
                {
                    float x0 = a0[3 * id], x1 = a1[3 * id];
                    if (float.IsNaN(x0) || float.IsNaN(x1)) continue;
                    sx += x0 + (x1 - x0) * q; sy += a0[3 * id + 1] + (a1[3 * id + 1] - a0[3 * id + 1]) * q; cnt++;
                }
                if (cnt > 0) { ucx = (float)(sx / cnt); ucy = (float)(sy / cnt); }
            }
            SmoothCenter(ui, (float)t, ref ucx, ref ucy);
            var vs = VisOf(ui, n);
            // полководец пал — его место у ближайшего живого из стражи; есть в записи (движок, Г108) — из записи
            int cmd = cmdId[ui];
            if (cmd > 0 && (3 * cmd >= m0.Xyh.Length || float.IsNaN(m0.Xyh[3 * cmd])))
            { cmd = -1; foreach (var gid in guardIds[ui]) if (3 * gid < m0.Xyh.Length && !float.IsNaN(m0.Xyh[3 * gid])) { cmd = gid; break; } }
            var gset = guardSet[ui];
            // свой командир отряда (не именной полководец): в снаряжении своего отряда, с плащом или пером, чуть крупнее; свита — рядовые как есть
            bool leader = m0.Cmd >= 0 && info.Commander <= 0;
            if (leader)
            {
                cmd = m0.Cmd; gset = null;
                if (cmdKit[ui] == null) cmdKit[ui] = Kits.Leader(ks[0]);
            }
            else if (m0.Cmd >= 0)
            {
                cmd = m0.Cmd;
                if (m0.Guard != null) { if (frameGuard == null) frameGuard = new HashSet<int>(); frameGuard.Clear(); foreach (var g in m0.Guard) frameGuard.Add(g); gset = frameGuard; }
                if (cmdKit[ui] == null) { string sty = ForceStyle ?? info.Style; cmdKit[ui] = Kits.Commander(info.Id, look, sty); guardKits[ui] = Kits.Guard(info.Id, look, sty); }
            }
            for (int id = 1; id < n; id++)
            {
                float x = m0.Xyh[3 * id];
                if (float.IsNaN(x)) continue;
                float y = m0.Xyh[3 * id + 1], h = m0.Xyh[3 * id + 2], ph = m0.Ph != null ? m0.Ph[id] : 0, sp = 0;
                if (3 * id + 2 < m1.Xyh.Length && !float.IsNaN(m1.Xyh[3 * id]))
                {
                    float x1 = m1.Xyh[3 * id], y1 = m1.Xyh[3 * id + 1];
                    sp = Mathf.Sqrt((x1 - x) * (x1 - x) + (y1 - y) * (y1 - y)) / (float)rec.Dt;
                    x += (x1 - x) * q; y += (y1 - y) * q; h += Mathf.DeltaAngle(h, m1.Xyh[3 * id + 2]) * q;
                    if (m1.Ph != null && id < m1.Ph.Length) ph += (m1.Ph[id] - ph) * q;
                }
                if (fallenNow.Count > 0 && fallenNow.Contains((long)ui << 32 | (uint)id)) continue;
                int fig = m0.Fig[id], seed = info.Id * 7919 + id;
                bool fight = efv != null && efv.ContainsKey(fig) || mel0.ContainsKey(id);
                Smooth(ref vs[id], x, y, ucx, ucy, sp, ph, fight, horse, t, out x, out y, out sp, out ph);
                if (MotionProbe.On && lastSnap > 0) MotionProbe.Snap(ui, id, t, lastSnap, horse);   // Г118: сглаживание сброшено скачком
                float mfor = float.IsNaN(vs[id].Since) ? -1 : t - vs[id].Since, dn = -1, rise = 0;
                if (down0.TryGetValue(id, out var dw)) { dn = Mathf.Max(0, t - dw.at); rise = dw.end - t; }
                bool vis = In(x, y, 6); anyVis |= vis;
                float imp = horse && vis ? ImpactAge(ui, id, fi, t) : -1;
                float z0 = m0.Z != null && id < m0.Z.Length ? m0.Z[id] : 0, z1 = m1.Z != null && id < m1.Z.Length ? m1.Z[id] : 0;
                M.Add(new ManP { X = x, Y = y, Z = z0 + (z1 - z0) * q, Face = h * Mathf.Deg2Rad, Sp = sp, Ph = ph, Id = id, Seed = seed, Fig = fig, Vis = vis, Mel = mel0.ContainsKey(id), Low = low0.Contains(id), Hurt = (byte)(hurt0.TryGetValue(id, out var hz) ? 1 + (hz >> 24 & 3) | (hz >> 26 & 1) << 3 : 0),
                    ArrK = arr0.TryGetValue(id, out var ak) ? ak : -1, ArrCnt = (byte)(arrN.TryGetValue(id, out var acn) ? acn : 0), ArrAge = ak >= 0 && arr0.ContainsKey(id) ? t - m0.ArrT[2 * ak] : -1, ArrRel = arr0.ContainsKey(id) ? m0.ArrT[2 * arr0[id] + 1] * Mathf.Deg2Rad : 0, ArrOut = (byte)(arr0.ContainsKey(id) ? m0.Arr[arr0[id]] >> 26 & 7 : 0), SideAt = side0.TryGetValue(id, out var sk) ? m0.SideT[sk] : float.NaN, KnAt = ev1.TryGetValue(id, out var e1) ? e1.at : float.NaN, KnTo = e1.to, BtAt = ev2.TryGetValue(id, out var e2) ? e2.at : float.NaN, TpAt = ev3.TryGetValue(id, out var e3) ? e3.at : float.NaN, TpTo = e3.to,
                    LanceLost = lance0.TryGetValue(id, out var lk) ? m0.LanceT[2 * lk] : float.NaN, SwordAt = lance0.ContainsKey(id) ? m0.LanceT[2 * lance0[id] + 1] : float.NaN, Shot = float.NaN, Ap = -1, Parry = -1, MeleeFor = mfor, Down = dn, Rise = rise, Impact = imp,
                    Rank = (fig < info.Figs.Count ? (int)info.Figs[fig][3] : 0) * fd + m0.Row[id],
                    Role = (byte)(id == cmd ? (leader ? 3 : 1) : gset != null && gset.Contains(id) ? 2 : 0),
                    Kit = id == cmd ? cmdKit[ui] : gset != null && gset.Contains(id) ? guardKits[ui][id % guardKits[ui].Length] : ks[(int)(H(seed, 4) * ks.Length)] });
            }
            if (!anyVis) return;
            { float sx = 0, sy = 0; foreach (var mm in M) { sx += Mathf.Sin(mm.Face); sy += Mathf.Cos(mm.Face); } curCourseOk = sx * sx + sy * sy > 0.25f * M.Count * M.Count; curCourse = Mathf.Atan2(sx, sy); }
            // рукопашная: в теле у врага бьют передние (ближе к врагу, чем 1,6 шеренги от самого переднего); остальные напирают
            var ef = flee ? null : eng[ui];
            if (rec.MenMelee) MenMelee(m0, m1, q, t);
            else if (ef != null && ef.Count > 0)
            {
                figTop.Clear();
                foreach (var m in M) if (ef.TryGetValue(m.Fig, out var a)) { float pr = m.X * Mathf.Cos(a) + m.Y * Mathf.Sin(a); figTop[m.Fig] = figTop.TryGetValue(m.Fig, out var tp) ? Mathf.Max(tp, pr) : pr; }
                for (int i = 0; i < M.Count; i++)
                {
                    var m = M[i]; if (!ef.TryGetValue(m.Fig, out var a)) continue;
                    float toward = a + Mathf.PI / 2;
                    m.Atk = m.X * Mathf.Cos(a) + m.Y * Mathf.Sin(a) > figTop[m.Fig] - 1.6f * rd;
                    m.Face = m.Atk ? toward : m.Face + Mathf.DeltaAngle(m.Face * Mathf.Rad2Deg, toward * Mathf.Rad2Deg) * Mathf.Deg2Rad * 0.5f;
                    M[i] = m;
                }
            }
            // курс на экране — не быстрее поворота тела (Г118: в миг сшибки рисунок разом смотрел на врага — «вбок» до 19 м/с);
            // у коня (Г124) — сглаженный курс, голова ведёт поворот, «на ходу» гаснет после остановки
            for (int i = 0; i < M.Count; i++)
            {
                var m = M[i]; ref var v = ref vs[m.Id];
                float dt = t - v.Ft;
                bool fresh = v.Ft <= 0 || dt < 0 || dt > 0.5f;
                if (!fresh && dt > 0 && m.Down < 0)
                {
                    float maxd = (horse ? 100 : 200) * Mathf.Deg2Rad * dt, d = Mathf.DeltaAngle(v.Fd * Mathf.Rad2Deg, m.Face * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                    m.Face = v.Fd + Mathf.Clamp(d, -maxd, maxd);
                }
                if (horse)
                {
                    bool moving = m.Sp > 0.5f || m.Atk;
                    if (fresh) { v.Hf = m.Face; v.Hy = 0; v.Act = moving ? 1 : 0; v.Stop = moving ? t : t - 10; }
                    else if (dt > 0)
                    {
                        float prev = v.Hf;
                        v.Hf += Mathf.DeltaAngle(v.Hf * Mathf.Rad2Deg, m.Face * Mathf.Rad2Deg) * Mathf.Deg2Rad * (1 - Mathf.Exp(-dt / 0.25f));   // мелкая дрожь курса — мимо
                        float w = Mathf.DeltaAngle(prev * Mathf.Rad2Deg, v.Hf * Mathf.Rad2Deg) * Mathf.Deg2Rad / dt;   // рад/с
                        v.Hy += (Mathf.Clamp(w * 0.4f, -0.45f, 0.45f) - v.Hy) * (1 - Mathf.Exp(-dt / 0.15f));
                        v.Act += ((moving ? 1 : 0) - v.Act) * (1 - Mathf.Exp(-dt / (moving ? 0.35f : 1.2f)));
                        if (moving) v.Stop = t;
                    }
                    m.HeadYaw = v.Hy; m.Act = v.Act; m.Still = t - v.Stop;
                }
                v.Fd = m.Face; v.Ft = t;
                M[i] = m;
            }
            // Г118: мерило гладкости — каждый нарисованный боец (место и курс — как на экране), кроме падающих
            if (MotionProbe.On) foreach (var m in M) if (m.Down < 0) MotionProbe.Add(ui, m.Id, horse, t, m.X, m.Y, m.Face, m.Atk || m.MeleeFor >= 0);
            // второй ряд (В20): древковые второй шеренги (пики — до четвёртой) колют через плечо передних, если их колонна рубится
            if (!flee && !horse && look != "bow" && look != "crossbow")
            {
                figAtk.Clear();
                foreach (var m in M) if (m.Atk && m.Rank == 0) figAtk.Add(m.Fig);
                if (figAtk.Count > 0)
                    for (int i = 0; i < M.Count; i++)
                    {
                        var m = M[i]; string b = m.Kit.Base;
                        if (m.Atk || m.Down >= 0 || m.Rank < 1 || m.Rank > (b == "pike" ? 3 : 1) || !Thrust(b) || !figAtk.Contains(m.Fig)) continue;
                        m.Atk = true; m.Ap = -1; m.Second = true; M[i] = m;
                    }
            }
            // стрелки (В6): кто ближе всех к точке вылета стрелы, натягивает лук перед ней и отпускает в миг вылета
            bool shoot = look == "bow" || look == "crossbow", active = false;
            if (shoot)
            {
                var idx = arrowsOf[ui]; float back = look == "crossbow" ? 2.6f : 0.3f;
                int j3 = LowerT0(idx, t - 3);
                active = j3 < idx.Count && rec.Arrows[idx[j3]].T0 < t + 3;
                int from = LowerT0(idx, t - back);
                if (from < idx.Count && rec.Arrows[idx[from]].T0 <= t + 0.8f)
                {
                    GridClear();
                    for (int i = 0; i < M.Count; i++) if (M[i].Vis && M[i].Role == 0) GridAdd(Cell(M[i].X, M[i].Y, 2), i);   // полководец и стража не стреляют
                    for (int qq = from; qq < idx.Count && rec.Arrows[idx[qq]].T0 <= t + 0.8f; qq++)
                    {
                        var ar = rec.Arrows[idx[qq]];
                        int cx = Mathf.FloorToInt(ar.X0 / 2), cy = Mathf.FloorToInt(ar.Y0 / 2), best = -1; float bd = 1.5f;
                        for (int dx = -1; dx <= 1; dx++)
                            for (int dy = -1; dy <= 1; dy++)
                                if (grid.TryGetValue(((cx + dx) & 0xFFFF) << 16 | ((cy + dy) & 0xFFFF), out var l))
                                    foreach (var i in l) { float d = Mathf.Sqrt((M[i].X - ar.X0) * (M[i].X - ar.X0) + (M[i].Y - ar.Y0) * (M[i].Y - ar.Y0)); if (d < bd) { bd = d; best = i; } }
                        if (best < 0) continue;
                        var mb = M[best]; float dt = t - ar.T0;
                        if (float.IsNaN(mb.Shot) || Mathf.Abs(dt) < Mathf.Abs(mb.Shot)) { mb.Shot = dt; M[best] = mb; }
                    }
                }
            }
            // тени — до бойцов, влево вниз (свет справа сверху)
            if (ppm >= 8)
            {
                // мягкая тень (В18): форма — по телу, сдвиг — в мире, вправо вниз; у коня — в слое коней
                var hsoft = horses.Get("util/soft");
                foreach (var m in M)
                {
                    if (!m.Vis) continue;
                    if (!horse) { float k = 1 + 0.012f * m.Z; menB.Quad(soft, Aff.At(m.X + 0.045f * k, m.Y + 0.065f * k).R(m.Face).S(0.72f * k, 0.48f * k), shadow, new Vector4(0, 0, 1, 0)); }
                    else horseB.Quad(hsoft, Aff.At(m.X + 0.08f, m.Y + 0.1f).R(m.Face).S(0.9f, 2.25f), shadow, new Vector4(0, 0, 1, 0));
                }
            }
            // поединок (Г108): удары полководца — по записи поединка: замах до удара, удар, возврат; противник принимает на щит
            // или ранен (кровь); круг поединка — утоптанная земля
            foreach (var d in rec.Duels)
            {
                if (d.A != ui && d.B != ui || t < d.T0 || !float.IsNaN(d.EndT) && t > d.EndT + 3) continue;
                if (ui == d.A && !float.IsNaN(d.StartT)) DuelRing(d, t);
                for (int i = 0; i < M.Count; i++)
                {
                    var m = M[i]; if (m.Role != 1) continue;
                    float best = float.NaN; bool mine = false, hit = false;
                    foreach (var s in d.Strikes) { float dd = t - s.t; if (dd >= -0.45f && dd <= 0.55f && (float.IsNaN(best) || Mathf.Abs(dd) < Mathf.Abs(t - best))) { best = s.t; mine = s.unit == ui; hit = s.hit; } }
                    if (!float.IsNaN(best))
                    {
                        if (mine) { m.Atk = true; m.Ap = 0.45f + (t - best); m.Blow = Mathf.RoundToInt(best * 20); }
                        else if (!hit && t >= best && t - best < 0.35f) m.Parry = t - best;
                        else if (hit && t >= best && t - best < 0.45f && m.Vis) Spray(m.X, m.Y, m.Face + Mathf.PI / 2, t - best, Mathf.RoundToInt(best * 97) + ui, men.Get("util/disc"));   // удар — назад от лица
                        else if (!mine) m.Brace = Mathf.Clamp01(1 - (best - t) / 0.4f);
                    }
                    M[i] = m; break;
                }
            }
            // полководец (Алекс 10.10.2026): золотое кольцо под ногами — видно и издали; где он — личному знамени.
            // Г121: под мышью и выбранный — кольцо ярче и толще, вокруг свиты — второе, пунктиром (контур полководца со стражей)
            foreach (var m in M)
            {
                if (m.Role != 1 && m.Role != 3) continue;
                if (m.Role == 1) cmdAt[ui] = new Vector3(m.X, m.Y, m.Face * Mathf.Rad2Deg);
                if (!m.Vis || flee) break;
                int lit = Lit?.Invoke(ui) ?? 0;
                if (m.Role == 3 && lit == 0) break;   // свой командир: кольцо только у выбранного отряда и под мышью — золото на поле остаётся приметой полководца
                var px = men.Get("util/px"); float r = horse ? 2.6f : 1.3f, w = Mathf.Max(0.09f, (lit > 0 ? 3.6f : 2.2f) / ppm);
                byte al = (byte)(lit == 0 ? 230 : 200 + 55 * (0.5f + 0.5f * Mathf.Sin(t * 5)));
                var gold = lit > 0 ? new Color32(255, 214, 110, al) : new Color32(232, 186, 82, 230); var solid = new Vector4(0, 0, 1, 0);
                var cm = m;
                void Ring(float rr, float ww, int n, bool dash)
                {
                    for (int k = 0; k < n; k++)
                    {
                        if (dash && (k & 1) == 1) continue;
                        float a = k * Mathf.PI * 2 / n, seg = rr * Mathf.PI * 2 / n * (dash ? 0.8f : 1.08f);
                        deadTop.Quad(px, Aff.At(cm.X + Mathf.Cos(a) * rr, cm.Y + Mathf.Sin(a) * rr).R(a).S(ww * 10, seg * 10), gold, solid);
                    }
                }
                Ring(r, w, 24, false);
                if (lit > 0)
                {
                    float far = 0; foreach (var g in M) if (g.Role == 2 && g.Vis) far = Mathf.Max(far, Mathf.Sqrt((g.X - m.X) * (g.X - m.X) + (g.Y - m.Y) * (g.Y - m.Y)));
                    if (far > r + 0.5f) Ring(far + (horse ? 1.6f : 0.8f), w * 0.7f, 48, true);
                }
                break;
            }
            for (int i = 0; i < M.Count; i++)
            {
                var m = M[i]; if (!m.Vis) continue;
                bool engaged = ef != null && ef.ContainsKey(m.Fig), fireHere = fire.Contains(ui * 100000L + m.Fig);
                if ((m.Role == 1 || m.Role == 2) && !horse && (look == "bow" || look == "crossbow")) DrawMan(m, "sword", false, flee, cheer, engaged, false, false, false, low, t, col, ppm);   // полководец и стража стрелков — с мечом
                else if (shoot && !float.IsNaN(m.SideAt) && t >= m.SideAt - 0.5f && SideKit(m.Kit) != null) { m.Kit = SideKit(m.Kit); DrawMan(m, "sword", false, flee, cheer, engaged, false, false, false, low, t, col, ppm); }   // Г138: стрелок в рукопашной — с клинком
                else DrawMan(m, look, horse, flee, cheer, engaged, fireHere, shoot, active, low, t, col, ppm);
                // Г138: стрела по зонам. На щит — искра и стрела торчит в щите; на доспех — холодный блик, стрела отскочила
                if (m.ArrAge >= 0 && m.Down < 0)
                {
                    if (m.ArrOut == 2 && m.Kit.ShieldTop != null) { if (m.ArrAge < 0.12f) clangs.Add((m.X, m.Y, m.Face, m.ArrAge)); }
                    else if (m.ArrAge < 0.15f) glints.Add((m.X, m.Y, m.Face, m.ArrAge));
                }
                // стрелы в щите — до трёх, на самом щите: у опущенного торчат из его плоскости навстречу выстрелу, у поднятого над
                // головой видны сверху короткими (стрела вошла почти отвесно)
                if (m.ArrCnt > 0 && shOk && m.Down < 0 && ppm >= 16)
                    for (int j = 0; j < m.ArrCnt; j++)
                    {
                        int k = m.ArrK - j; if (k < 0 || (m0.Arr[k] >> 26 & 7) != 2) continue;
                        float at = m0.ArrT[2 * k], age = t - at, rel = m0.ArrT[2 * k + 1] * Mathf.Deg2Rad; if (age < 0) continue;
                        int hs = m.Seed + Mathf.RoundToInt(at * 37);
                        float dxa = Mathf.Sin(rel), dya = -Mathf.Cos(rel), wa = Mathf.Max(0.03f, 1.3f / ppm), fade = Mathf.Clamp01((25 - age) / 3), len = shRaise ? 0.17f : 0.42f;
                        Aff ab;
                        if (shRaise) ab = Aff.At(m.X, m.Y).R(m.Face).T(-0.03f + (H(hs, 71) - 0.5f) * 0.3f, -0.05f + (H(hs, 72) - 0.5f) * 0.3f);
                        else { float off = (H(hs, 71) - 0.5f) * 0.3f; ab = Aff.At(shX + shAx * off, shY + shAy * off).R(m.Face); }
                        Strip(air, ab, 0, 0, dxa * len, dya * len, wa, new Color32(196, 166, 118, (byte)(255 * fade)));
                        Strip(air, ab, dxa * len * 0.72f, dya * len * 0.72f, dxa * len, dya * len, wa * 2.4f, new Color32(236, 232, 220, (byte)(255 * fade)));
                    }
            }
        }

        // ── рукопашная по бойцам (Б2): противник, удар и щит — из движка ──
        // Боец смотрит на своего противника — это курс из движка (Г94); удар проигрывается вокруг своего времени в движке: замах — до (по NextSwing),
        // вспышка — в миг удара (тогда же падает ударенный), возврат — после; принял удар на щит — щит рывком навстречу
        void MenMelee(MenFrame m0, MenFrame m1, float q, float t)
        {
            if (mel0.Count == 0 && mel1.Count == 0) return;
            for (int i = 0; i < M.Count; i++)
            {
                var m = M[i];
                bool a0 = mel0.TryGetValue(m.Id, out var e0), a1 = mel1.TryGetValue(m.Id, out var e1);
                if (!a0 && !a1) continue;
                if (rec.Pairs) { Pair(ref m, m0, m1, t); M[i] = m; continue; }
                // курс — из движка как есть (Г94: Man.Facing в схватке уже смотрит на противника и поворачивается плавно)
                // ближний удар к t: −0,45 с — замах, 0 — удар, +0,55 с — возврат
                float best = float.NaN;
                void Try(float T) { if (float.IsNaN(T)) return; float d = t - T; if (d >= -0.45f && d <= 0.55f && (float.IsNaN(best) || Mathf.Abs(d) < Mathf.Abs(t - best))) best = T; }
                if (a0) { Try(e0.sw); Try(e0.nx); }
                if (a1) { Try(e1.sw); Try(e1.nx); }
                if (!float.IsNaN(best)) { m.Atk = true; m.Ap = 0.45f + (t - best); m.Blow = Mathf.RoundToInt(best * 20); }
                float pa = a1 && !float.IsNaN(e1.pa) && e1.pa <= t ? e1.pa : a0 ? e0.pa : float.NaN;
                if (!float.IsNaN(pa) && t - pa >= 0 && t - pa < 0.35f) m.Parry = t - pa;
                // противник замахнулся на него: за 0,4 с до удара — щит (или оружие) навстречу, после удара 0,15 с — опускает
                if (incoming.TryGetValue((long)curUnit << 32 | (uint)m.Id, out var tin)) { float dd = tin - t; m.Brace = dd >= 0 ? 1 - dd / 0.4f : Mathf.Max(0, 1 + dd / 0.15f); }
                if (m.Parry >= 0 && m.Parry < 0.12f && m.Vis && m.Kit.ShieldTop != null) clangs.Add((m.X, m.Y, m.Face, m.Parry));
                M[i] = m;
            }
        }
        // Г138, бой двоих: удар известен с начала замаха — свой (St) и входящий (In). Время удара раскладывается на кривую рисунка:
        // замах и пауза — до касания (0…0,45), оружие на цели — до конца удержания, потом возврат (до 1). Защитник выносит щит или
        // оружие к мигу касания и держит, пока оружие врага на нём; в миг касания — вспышка по исходу
        void Pair(ref ManP m, MenFrame m0, MenFrame m1, float t)
        {
            bool has = false; float T0 = 0, T1 = 0, Th = 0, T2 = 0; int si = 0;
            // до противника: оружие не длиннее этого — и в ударе, и в стойке между ударами
            {
                int foe = ix0.TryGetValue(m.Id, out int kf) && m0.EngFoe != null ? m0.EngFoe[kf] : ix1.TryGetValue(m.Id, out kf) && m1.EngFoe != null ? m1.EngFoe[kf] : -1;
                if (foe >= 0 && curFi < rec.Men.Count)
                {
                    var ff = rec.Men[curFi][foe >> 20]; int fid = foe & 0xFFFFF;
                    if (ff != null && 3 * fid + 1 < ff.Xyh.Length && !float.IsNaN(ff.Xyh[3 * fid])) { float fx = ff.Xyh[3 * fid] - m.X, fy = ff.Xyh[3 * fid + 1] - m.Y; m.Reach = Mathf.Sqrt(fx * fx + fy * fy); }
                }
            }
            if (ix0.TryGetValue(m.Id, out int k0) && !float.IsNaN(m0.St[4 * k0]) && t <= m0.St[4 * k0 + 3]) { has = true; T0 = m0.St[4 * k0]; T1 = m0.St[4 * k0 + 1]; Th = m0.St[4 * k0 + 2]; T2 = m0.St[4 * k0 + 3]; si = m0.StI[k0]; }
            else if (ix1.TryGetValue(m.Id, out int k1) && !float.IsNaN(m1.St[4 * k1]) && t >= m1.St[4 * k1] && t <= m1.St[4 * k1 + 3]) { has = true; T0 = m1.St[4 * k1]; T1 = m1.St[4 * k1 + 1]; Th = m1.St[4 * k1 + 2]; T2 = m1.St[4 * k1 + 3]; si = m1.StI[k1]; }
            if (has && t >= T0)
            {
                int kind = si & 3; float he = kind == 0 ? 0.78f : kind == 1 ? 0.7f : 0.66f;
                m.Atk = true; m.Kind = (byte)(1 + kind); m.Blow = Mathf.RoundToInt(T1 * 20); m.Out = (byte)(si >> 5 & 7); m.Side = (byte)(si >> 2 & 1);
                m.Ap = t < T1 ? 0.45f * (t - T0) / Mathf.Max(0.05f, T1 - T0) : t < Th ? 0.45f + (he - 0.45f) * (t - T1) / Mathf.Max(0.02f, Th - T1) : he + (1 - he) * Mathf.Clamp01((t - Th) / Mathf.Max(0.05f, T2 - Th));
            }
            bool inc = false; float iT1 = 0, iTh = 0; int ii = 0;
            if (ix0.TryGetValue(m.Id, out int j0) && !float.IsNaN(m0.In[2 * j0])) { inc = true; iT1 = m0.In[2 * j0]; iTh = m0.In[2 * j0 + 1]; ii = m0.InI[j0]; }
            else if (ix1.TryGetValue(m.Id, out int j1) && !float.IsNaN(m1.In[2 * j1])) { inc = true; iT1 = m1.In[2 * j1]; iTh = m1.In[2 * j1 + 1]; ii = m1.InI[j1]; }
            if (!inc) return;
            int outc = ii & 7; float dd = iT1 - t;
            if (dd >= 0) { if (dd < 0.47f && outc != 1) m.Brace = Mathf.Clamp01(1 - (dd - 0.07f) / 0.4f); return; }   // на месте за 70 мс до касания
            float age = -dd;
            if (outc == 2 || outc == 3) { m.Brace = t < iTh ? 1 : Mathf.Max(0, 1 - (t - iTh) / 0.17f); if (age < 0.35f) { m.Parry = age; m.WPar = outc == 3 || m.Kit.ShieldTop == null; } }
            if (!m.Vis) return;
            if (outc == 2 && age < 0.12f && m.Kit.ShieldTop != null) clangs.Add((m.X, m.Y, m.Face, age));
            else if ((outc == 3 || outc == 2 && m.Kit.ShieldTop == null) && age < 0.33f) stars.Add((m.X, m.Y, m.Face, age));
            else if (outc == 4 && age < 0.15f) glints.Add((m.X, m.Y, m.Face, age));
            else if (outc == 5 && age < 0.45f) Spray(m.X, m.Y, m.Face + Mathf.PI / 2, age, m.Seed + Mathf.RoundToInt(iT1 * 31), men.Get("util/disc"));
        }
        void Downs(MenFrame f)
        {
            down0.Clear();
            if (f?.Down == null) return;
            for (int k = 0; k < f.Down.Length; k++) down0[f.Down[k]] = (f.DownAt[k], f.DownEnd[k]);
        }

        // сглаживание бойца: пружина (SmoothDamp) к месту в движке — относительно середины отряда; время пружины — у пешего
        // 0,05 с на марше и 0,2 с в схватке, у коня 0,08 и 0,4; в схватку входит за 0,3 с, выходит за 1 с. Перемотка, пауза
        // дольше 0,5 с или рывок дальше 6 м — сразу на место. Ход и фаза шага — по нарисованному пути
        public static bool LagClamp = true;   // Г118: выключатель — для замера «до/после» на одном бою
        // Г121: подсветка полководца со свитой — 0 нет, 1 отряд под мышью, 2 выбран (задаёт игра)
        public static Func<int, int> Lit;
        static float lastSnap;   // Г118: последний Smooth сбросил сглаживание скачком на столько м (0 — нет)
        static void Smooth(ref Vis v, float x, float y, float cx, float cy, float sp, float ph, bool fight, bool horse, float t,
                           out float ox, out float oy, out float osp, out float oph)
        {
            float dtv = t - v.T, ex = x - cx, ey = y - cy;
            // Г118: середина отряда (рамка строя) скачет, когда строй пересчитывается (до 10 м за кадр), а сами бойцы идут
            // плавно; сглаживание — от середины, и весь отряд прыгал вслед за ней. Скачок середины (быстрее, чем ходит строй: пеший
            // 11 м/с, конный 26 м/с — полторы нормы) — сдвиг
            // сглаженного места на тот же скачок обратно: нарисованный боец остаётся, где был
            if (v.T > 0 && dtv > 0 && dtv <= 0.5f)
            {
                float dcx = cx - v.Cx, dcy = cy - v.Cy, dc = Mathf.Sqrt(dcx * dcx + dcy * dcy);
                if (dc > 0.2f && dc / dtv > (horse ? 26 : 11)) { v.Ex -= dcx; v.Ey -= dcy; }
            }
            v.Cx = cx; v.Cy = cy;
            float jump2 = (ex - v.Ex) * (ex - v.Ex) + (ey - v.Ey) * (ey - v.Ey);
            lastSnap = v.T > 0 && dtv >= 0 && dtv <= 0.5f && jump2 > 36 ? Mathf.Sqrt(jump2) : 0;
            if (v.T <= 0 || dtv < 0 || dtv > 0.5f || jump2 > 36)
            {
                v.Ex = ex; v.Ey = ey; v.Vx = v.Vy = 0; v.Sp = sp; v.Ph = ph; v.Px = x; v.Py = y; v.T = t;
                v.Melee = fight ? 1 : 0; v.Since = fight ? t : float.NaN;
            }
            else if (dtv > 0)
            {
                v.Melee = Mathf.MoveTowards(v.Melee, fight ? 1 : 0, dtv / (fight ? 0.3f : 1f));
                if (fight && float.IsNaN(v.Since)) v.Since = t; else if (!fight && v.Melee <= 0) v.Since = float.NaN;
                float st = Mathf.Lerp(horse ? 0.08f : 0.05f, horse ? 0.4f : 0.2f, v.Melee);
                v.Ex = Mathf.SmoothDamp(v.Ex, ex, ref v.Vx, st, Mathf.Infinity, dtv);
                v.Ey = Mathf.SmoothDamp(v.Ey, ey, ref v.Vy, st, Mathf.Infinity, dtv);
                // Г118: сглаживание гасит дрожь, но не отстаёт — дальше LagMax от места в движке боец подтягивается сразу на край
                // (раньше быстрый всадник в схватке отставал на метры от неподвижной середины отряда, на 6 м сглаживание
                // сбрасывалось — и он прыгал: «телепорт» вбок и назад)
                float lx = ex - v.Ex, ly = ey - v.Ey, lag = Mathf.Sqrt(lx * lx + ly * ly), lagMax = horse ? 0.8f : 0.5f;
                if (LagClamp && lag > lagMax) { float k = 1 - lagMax / lag; v.Ex += lx * k; v.Ey += ly * k; }
                float nx = cx + v.Ex, ny = cy + v.Ey, d = Mathf.Sqrt((nx - v.Px) * (nx - v.Px) + (ny - v.Py) * (ny - v.Py));
                v.Sp += (d / dtv - v.Sp) * (1 - Mathf.Exp(-dtv / 0.2f));
                float stride = horse ? (v.Sp < 2.3f ? 1.7f : v.Sp < 4.8f ? 2.8f : 5f) : v.Sp > 2.6f ? 2.4f : 1.4f;
                v.Ph += d / stride; v.Px = nx; v.Py = ny; v.T = t;
            }
            ox = cx + v.Ex; oy = cy + v.Ey; osp = v.Sp; oph = v.Ph; v.Dx = ox - x; v.Dy = oy - y;
        }

        static void Fill(Dictionary<int, (float, float, float)> d, MenFrame f)
        {
            d.Clear();
            if (f?.Eng == null) return;
            for (int k = 0; k < f.Eng.Length; k++) d[f.Eng[k]] = (f.EngSw[k], f.EngNx[k], f.EngPa[k]);
        }

        // ── один боец: как в drawMen полигона ──
        const float KnockBack = 0.3f, BeatSec = 0.18f, BeatHit = 0.11f;   // возврат сбитого щита; взмах отбива и миг касания в нём
        void DrawMan(ManP m, string look, bool horse, bool flee, bool cheer, bool engaged, bool fireHere, bool shoot, bool active, float low, float t, Color32 col, float ppm)
        {
            var kit = m.Kit; int s = m.Seed; float ph0 = H(s, 5); bool walking = m.Sp > 0.8f; shOk = false;
            if (m.Down >= 0 && m.Rise > 0 && !horse) { DrawDown(m, col); return; }
            float rot = 0, ox = 0, oy = 0, step = 0, ap = -1; int blow = 0;
            if (m.Atk && m.Ap >= 0) { ap = m.Ap; blow = m.Blow; }   // Б2: удар — когда он в движке
            else if (m.Atk) { float per = 1.1f + 0.9f * H(s, 7), u0 = t / per + H(s, 8); ap = Frac(u0); blow = Mathf.FloorToInt(u0); }
            if (walking && !m.Atk) { step = Mathf.Sin(m.Ph * 6.283f); rot += (m.Sp > 2.6f ? 0.11f : 0.07f) * step; }   // бегом плечи ходят сильнее
            else if (!m.Atk) { rot += 0.035f * Mathf.Sin(t * 0.9f + ph0 * 6.283f) + (engaged ? 0 : Glance(t, s)); ox = 0.02f * Mathf.Sin(t * 0.6f + ph0 * 9); }
            if (engaged && !m.Atk) oy = -0.03f - 0.03f * Mathf.Sin(t * 3 + ph0 * 6.283f);   // задние напирают
            // В21 (Алекс 01.12.2026): между ударами боец не стоит — переступает к противнику и от него, смещается вбок, корпус ходит;
            // шаги неровные (две несоизмеримые частоты), у каждого свой такт
            float idleStep = 0;
            if (m.Mel && !m.Atk && !horse)
            {
                float a1 = t * 2.1f + ph0 * 6.283f, a2 = t * 1.3f + ph0 * 11;
                rot += 0.13f * Mathf.Sin(t * 2.3f + ph0 * 6.283f) + 0.06f * Mathf.Sin(a2 * 1.7f);
                ox += 0.03f * Mathf.Sin(t * 1.7f + ph0 * 4) + 0.045f * Mathf.Sin(a2);
                oy += 0.06f * Mathf.Sin(a1) * (0.55f + 0.45f * Mathf.Sin(t * 0.47f + ph0 * 9));
                idleStep = 0.45f * Mathf.Cos(a1) * (0.55f + 0.45f * Mathf.Sin(t * 0.47f + ph0 * 9)) + 0.2f * Mathf.Cos(a2);
            }
            // в рукопашной по бойцам копьё и пику опускает тот, кто сам в схватке или бьёт; остальные держат древко вверх —
            // иначе в свалке оно торчит сквозь своих (как у образца: опущены только те ряды, что достают до врага)
            int rk = m.Rank; float lw = low; bool poleMel = unitMel && !horse && Thrust(kit.Base);
            if (rec.Pairs && !horse && Thrust(kit.Base)) { poleMel = false; if (m.Low || m.Atk) { rk = 0; lw = 1; } else rk = 99; }   // Г138: кто опустил копьё — говорит движок
            if (poleMel) { if (m.Atk) { rk = 0; lw = 1; } else rk = 99; }
            var (PW, PSh) = Rest(kit, rk, lw);
            // в схватке, но сейчас не бьёт — древко наискось перед собой, вполдлины (остриё к врагу, не через строй)
            if (poleMel && !m.Atk && m.Mel && PW != null) PW = new[] { 0.2f, -0.08f, 0.12f, 1, kit.Base == "pike" ? 0.3f : 0.42f };
            var bas = Aff.At(m.X, m.Y).R(m.Face);
            if (m.Z > 0) { float k = 1 + 0.012f * m.Z; bas = bas.S(k, k); }
            if (m.Role > 0) { float k = m.Role == 1 ? 1.5f : m.Role == 3 ? 1.25f : 1.1f; bas = bas.S(k, k); }   // Г121 (Алекс): полководец в полтора раза крупнее, стража — на 10 %   // на стене (Г104): ближе к глазу — на 11–13 % крупнее

            // издали (меньше 16 px/м, В18) — как у образца: капсула со шлемом; из оружия — древки передних шеренг и опущенное копьё
            if (ppm < 16)
            {
                var fm = bas.T(ox, oy);
                if (horse)
                {
                    horseB.Quad(horses.Get(kit.HorseHead), bas.T(0, -0.5f), col, Vector4.zero);
                    horseB.Quad(horses.Get($"hbody/{kit.Coat}"), bas, col, Vector4.zero);
                    horseB.Quad(horses.Get(kit.HorseCover), bas, col, Mt(kit.CoverTint, Vector4.zero));
                    fm = bas.T(0, 0.03f);
                }
                menB.Quad(men.Get(kit.Body), fm, Col(kit.BodyCol, col), BodyP(kit, Vector4.zero));
                menB.Quad(men.Get(kit.Head), fm.T(0, -0.03f), kit.HeadTint ? Col(kit.HeadCol, col) : col, kit.HeadTint ? Tint1 : Mt(kit.HelmTint, Vector4.zero));
                bool pole = !flee && Thrust(kit.Base) && (horse ? walking || m.Atk : m.Rank < 2);
                if (pole && PW != null) menB.Quad(men.Get("weapon/" + kit.Weapon), Pose(fm, horse ? new[] { 0.2f, 0.25f, -0.04f, 1, 1 } : PW), col, Vector4.zero);
                return;
            }
            // бегство (В11): бегом, щит за спиной, оружие несут как придётся или бросили; оглядываются (В13)
            if (flee && !horse)
            {
                rot += LookBack(t, s);
                var Mf = bas.T(ox, -0.05f).R(rot);
                string w = Drops(s) || kit.Base == "bow" || kit.Weapon == "crossbow" ? null : kit.Weapon;
                var Wf = w == null ? null : Thrust(Kits.Base(w)) ? new[] { 0.2f, 0.05f, 0.4f + 0.05f * step, 1, 0.25f } : new[] { 0.2f, 0.05f, 0.6f, 1, 0.5f };
                Flat(kit, bas, Mf, 0.11f * step, w, Wf, null, step, 0, 0, false, true, false, col, Vector4.zero);
                return;
            }
            // всадник (В18): конь по частям — аллюр по скорости, стоящий переступает и машет хвостом; шея уходит под грудь;
            // поводья — от удил к рукам; всадник в седле, ноги по бокам, копьё на скаку опущено
            if (horse)
            {
                bool run = walking || m.Atk;
                // в рубке конь не стоит столбом: переступает и доворачивает корпус под удар всадника
                bool fightH = m.Atk && m.Sp < 1.2f;
                HorsePose(fightH ? 1f : m.Sp, fightH ? t * 0.9f + ph0 : m.Ph, t, s, fightH ? 1 : m.Act, m.Still, out var nod, out var tail, out var bob, out var graze, out var shake);
                float sw = m.Atk && ap >= 0 ? Mathf.Sin(ap * 6.283f) : 0;
                if (sw != 0) bas = bas.R(0.12f * sw);
                // сшибка: за 0,5 с рывок вперёд и назад, голова вниз, всадника бросает вперёд; пыль из-под копыт
                float jolt = m.Impact >= 0 && m.Impact < 0.5f ? Mathf.Sin(m.Impact / 0.5f * Mathf.PI) * (1 - m.Impact / 0.5f) : 0;
                if (jolt > 0) { bas = bas.T(0, -0.3f * jolt); nod += 0.14f * jolt; }
                if (m.Impact >= 0 && m.Impact < 0.6f) Dust(bas, 0, -0.6f, m.Impact, 0.6f, s);
                var z = Vector4.zero; var white = new Color32(255, 255, 255, 255);
                var hbo = Boil(bas, s, t, 0.025f);   // тело и попона «дышат»
                for (int i = 0; i < 4; i++) horseB.Quad(horses.Get((kit.Socks >> i & 1) != 0 ? $"hleg/{kit.Coat}/s" : $"hleg/{kit.Coat}"), bas.T(HLeg[i, 0], HLeg[i, 1] + legs[i]), white, z);
                horseB.Quad(horses.Get($"htail/{kit.Coat}"), bas.T(0, 0.84f).R(tail), white, z);
                // голова ведёт поворот (Г124): от шеи — на сглаженный поворот курса, в покое — вниз к траве, встряхивается
                float gs = 1 - 0.1f * graze;
                horseB.Quad(horses.Get(kit.HorseHead), Boil(bas.T(0, -0.5f + nod - 0.16f * graze).R(m.HeadYaw + shake), s + 7, t, 0.03f).S(gs, gs), col, z);
                horseB.Quad(horses.Get($"hbody/{kit.Coat}"), hbo, white, z);
                horseB.Quad(horses.Get(kit.HorseCover), hbo, col, Mt(kit.CoverTint, z));
                if (ppm >= 30) for (int sd = -1; sd <= 1; sd += 2) Strip(menB, bas, sd * 0.1f, -1.19f + nod, sd * 0.07f, -0.13f, 0.9f / ppm, new Color32(74, 48, 32, 255));
                var R0 = bas.T(0, 0.03f - bob * 0.5f); var Mr = R0.T(ox + 0.05f * sw + 0.03f * shake, -0.18f * jolt).R(rot * 0.35f + 0.15f * sw + 0.1f * m.HeadYaw);   // всадник глядит в поворот
                // копьё — на сшибку: ломается щепками (через 0,15 с после удара — меч); без сшибки — меч после 0,5 с рубки на месте
                string hw = kit.Weapon, hb = kit.Base;
                float draw = 1;   // Г138: копьё — только на натиск; сломал или бросил — из движка, меч достаёт видимым движением до SwordAt
                if (rec.Pairs)
                {
                    if (hb == "lance" && !float.IsNaN(m.LanceLost) && t >= m.LanceLost)
                    {
                        if (t - m.LanceLost < 0.5f) Splinters(bas, t - m.LanceLost, s);
                        draw = float.IsNaN(m.SwordAt) ? 1 : Mathf.Clamp01((t - m.LanceLost) / Mathf.Max(0.2f, m.SwordAt - m.LanceLost)); hw = "sword"; hb = "sword";
                    }
                }
                else
                {
                    if (hb == "lance" && m.Impact >= 0 && m.Impact < 0.5f) Splinters(bas, m.Impact, s);
                    if (hb == "lance" && (m.Impact >= 0.15f || m.Atk && m.MeleeFor > 0.5f && m.Sp < 3)) { hw = "sword"; hb = "sword"; }
                }
                var W = hb == "lance" || PW == null ? PW : draw < 1 ? new[] { 0.24f, 0.12f - 0.18f * Ease(draw), 2.2f - 1.9f * Ease(draw), 1, 0.2f + 0.45f * Ease(draw) } : new[] { 0.22f, -0.06f, 0.3f, 1, 0.65f };
                if (hb == "lance") { if (run) W = new[] { 0.2f, 0.25f + (m.Atk ? ThrustOff(ap) : 0), -0.04f, 1, 1 }; }
                else if (m.Atk && W != null) { var (r2, sy2) = SwingAng(ap); W = new[] { 0.22f, -0.08f, r2, 1, sy2 }; if (ap > 0.3f && ap < 0.56f) Smear(Mr, hw, "swing", hb, ap, W, col); }
                if (m.Reach > 0.3f && W != null) W = Stop(W, hw, 0, m.Reach - StopAt(m.Atk ? ap : -1, hb == "lance" ? "thrust" : "swing", m.Out, hb == "lance" ? 0.75f : 0.45f), 0.5f);
                Flat(kit, R0, Mr, 0, hw, W, PSh, 0, 0, 0, false, false, true, col, Vector4.zero);
                if (!rec.MenMelee && m.Atk && ap >= 0.42f && ap < 0.5f) sparks.Add((m.X, m.Y, m.Face, hb == "lance" ? -2.6f : -0.75f, ap));
                return;
            }
            // стрелок: состояние лука — по времени до своего выстрела
            int bowSt = 0, xb = 0; float lean = 0;
            if (shoot && !m.Atk)
            {
                if (!float.IsNaN(m.Shot))
                {
                    float dt = m.Shot;
                    if (kit.Base == "bow") bowSt = dt < -0.45f ? 1 : dt < -0.2f ? 2 : dt < 0 ? 3 : dt < 0.22f ? 4 : 1;
                    else xb = dt < 0 ? 0 : dt < 0.25f ? 1 : 2;
                }
                else if (active) { bowSt = H(s, 14) < 0.5f ? 1 : 0; xb = H(s, 14) < 0.5f ? 0 : 2; }
                if (bowSt >= 2) rot -= 0.14f;
                // арбалет взводят через стремя (В13): нагнулся к стремени (2), тянет тетиву крюком к поясу (3) — и снова
                if (xb == 2) { xb = Frac(t * 0.45f + ph0) < 0.5f ? 2 : 3; lean = xb == 2 ? 0.1f : 0.04f; rot += 0.04f * Mathf.Sin(t * 4 + ph0 * 6); }
                if (xb == 1) oy += 0.04f;
            }
            // удар (В13): копья и пики колют; меч то рубит, то колет; топор, булава и дубина — то сбоку, то сверху;
            // каждый удар выбирается заново (хешем по номеру удара) — у соседей разный порядок
            string wk = m.Atk && shoot ? (kit.Side != "none" ? kit.Side : null) : kit.Weapon;
            string kind = !m.Atk || wk == null ? null : m.Kind == 1 ? "thrust" : m.Kind == 2 ? "swing" : m.Kind == 3 ? "chop" : Kind(wk, s, blow);
            // вид удара из движка годится не всякому оружию: копьём, пикой и вилами только колют (иначе древко вертится вокруг руки);
            // топором, булавой и дубиной не колют; алебарда, нагината и секира — как сказал движок
            if (kind != null && wk != "halberd" && wk != "naginata" && wk != "daneaxe")
            {
                string kb = Kits.Base(wk);
                if (Thrust(kb)) kind = "thrust";
                else if (kind == "thrust" && (kb == "axe" || kb == "mace" || kb == "club")) kind = (blow & 1) == 0 ? "swing" : "chop";
            }
            if (m.Second && kind == "swing") kind = "chop";   // из-за спин — только колоть и сверху
            // В21, шаг 5 (Алекс 01.12.2026) — только рисунок, исход считает движок:
            // финт — треть ударов «мимо»: замах, начало удара — и назад; удар щитом — пятая часть несмертельных ударов бойца со щитом
            // (смертельный — всегда оружием); двуручное без щита рубит широкой дугой — с проносом, если не остановлено щитом, оружием или доспехом
            int hb5 = s + blow * 7919;
            bool feint = m.Kind > 0 && kind != null && m.Out == 1 && H(hb5, 61) < 0.33f;
            bool bash = m.Kind > 0 && kind != null && !feint && !shoot && m.Out >= 1 && m.Out <= 5 && PSh != null && kit.ShieldShape != "buckler" && H(hb5, 62) < 0.2f;
            int wide = !bash && kind == "swing" && PSh == null && (wk == "halberd" || wk == "naginata" || wk == "daneaxe") ? (m.Out == 1 || m.Out >= 5 || m.Kind == 0 ? 2 : 1) : 0;
            float fb = feint && ap > 0.39f ? 1 - Ease((ap - 0.39f) / 0.22f) : 1;   // финт: с 0,39 круга всё возвращается назад
            float apb = feint ? Mathf.Min(ap, 0.39f) : ap;
            if (m.Atk && ap >= 0) { oy -= m.Ap < 0 && ap > 0.3f && ap < 0.55f ? 0.06f : 0;   // Б2: выпад к противнику уже в X/Y движка (Г78)
                 float stepIn = feint ? 0.07f : bash ? 0.4f : 0.16f;
                 // дистанция пары теперь по длине оружия отряда (Д6): у кого оружие короче (или бьёт щитом) — шагает в удар настолько, чтобы достать
                 if (!feint && m.Reach > 0.3f && wk != null) stepIn = Mathf.Clamp(m.Reach - (bash ? 0.76f : 0.42f - men.Get("weapon/" + wk).Y0), stepIn, 1.1f);
                 if (m.Ap >= 0) oy -= stepIn * (ap < 0.3f || ap > 0.62f ? 0 : ap < 0.43f ? Ease((ap - 0.3f) / 0.13f) : 1 - Ease((ap - 0.43f) / 0.19f));   // поединок: шаг в удар, в такт ему
                 rot += (bash ? -0.45f : wide > 0 ? (m.Kind > 0 && m.Side == 0 ? -0.8f : 0.8f) : kind == "swing" ? (m.Kind > 0 && m.Side == 0 ? -0.5f : 0.5f) : kind == "chop" ? -0.22f : 0.3f) * Twist(apb) * fb; }   // Р3: корпус 15–30° по удару
            if (cheer && !m.Atk) oy -= 0.05f * Mathf.Max(0, Mathf.Sin(t * 9 + ph0 * 6.283f));   // ликуют — подпрыгивают
            // Алекс 30.11.2026: тело от удара в рукопашной не отбрасывает — отлетает щит (Р5)
            bool guard = m.Brace > 0 && (!m.Atk || ap < 0.22f || ap > 0.66f);   // ждёт удара, сам сейчас не бьёт
            if (guard) oy += 0.05f * m.Brace;
            var Mm = bas.T(ox, oy - lean).R(rot);
            float st = step != 0 ? step : m.Atk ? Mathf.Sin(ap * 6.283f) * 0.6f : idleStep;   // ноги: на ходу и в бою шагают, между ударами переступают
            // щит: под стрелами — над головой; в рукопашной — вперёд, навстречу удару врага (прикрывается между своими ударами)
            bool raise = fireHere && !m.Atk && PSh != null && kit.ShieldShape != "buckler" && H(s, 13) < 0.85f;
            var Sh = PSh;
            if (Sh != null)
            {
                if (raise) Sh = new[] { -0.03f, -0.05f, -0.1f, 1, 0.9f };
                else if (bash)
                {
                    // удар щитом: щит отводится, идёт вперёд кромкой и плоскостью, держит на противнике, возвращается; не дальше противника
                    float f = -ThrustOff(ap), fwd = 0.28f + 0.16f * f;
                    if (m.Reach > 0.3f) fwd = Mathf.Min(fwd, m.Reach - 0.4f + oy);
                    Sh = Mix(Sh, new[] { -0.06f, -fwd, -0.1f - 0.3f * Mathf.Min(0, f), Sh[3] * 1.08f, Sh[4] }, Ease(Mathf.Clamp01(Mathf.Min(ap / 0.1f, (1 - ap) / 0.12f))));
                }
                else if (m.Parry >= 0 && !m.WPar) { float c = 1 - m.Parry / 0.35f; c = c * c; float push = Mathf.Sin(Mathf.Clamp01(m.Parry / 0.3f) * Mathf.PI); Sh = new[] { -0.07f + 0.07f * c, -0.27f - 0.1f * push, -0.1f + 0.4f * c, Sh[3] * 1.05f, Sh[4] }; }   // Р5: принял — толкает щитом от себя и возвращает   // Б2: принял удар
                else if (m.Atk) { float c = Mathf.Max(0, Mathf.Sin((ap + 0.5f) * 6.283f)); Sh = new[] { Sh[0] + 0.04f + 0.05f * c, Sh[1] - 0.06f - 0.09f * c, Sh[2] + 0.15f + 0.2f * c, Sh[3], Sh[4] }; }
                else if (m.Mel)
                {
                    float pr = Mathf.Max(0, Mathf.Sin(t * 0.9f + ph0 * 9)); pr = pr * pr; pr = pr * pr; pr = pr * pr;   // изредка — щит вперёд, прощупать
                    Sh = new[] { Sh[0] + 0.035f * Mathf.Sin(t * 1.9f + ph0 * 7) + 0.05f * pr, Sh[1] - 0.03f - 0.03f * Mathf.Sin(t * 1.4f + ph0 * 5) - 0.07f * pr, Sh[2] + 0.2f * Mathf.Sin(t * 1.15f + ph0 * 8) + 0.25f * pr, Sh[3], Sh[4] };
                }
                if (guard && m.Parry < 0) Sh = Mix(Sh, new[] { -0.07f, -0.3f, -0.1f, Sh[3] * 1.05f, Sh[4] }, Ease(Mathf.Clamp01(m.Brace * 1.25f)));   // Р5: щит на месте за ~70 мс до касания   // щит — перед собой, навстречу удару
                // Г138, Д8: щит сбит ударом — отлетает в сторону и назад, боец открыт; после окна возвращает щит на место
                if (!float.IsNaN(m.KnAt) && t >= m.KnAt && t < m.KnTo + KnockBack && !raise)
                {
                    float k = t < m.KnTo ? Mathf.Clamp01((t - m.KnAt) / 0.06f) : 1 - (t - m.KnTo) / KnockBack; k = 1 - (1 - k) * (1 - k);
                    Sh = Mix(Sh, horse ? new[] { -0.44f, 0.16f, Mathf.PI / 2 + 0.7f, Sh[3], Sh[4] } : new[] { -0.4f, 0.0f, -1.45f, Sh[3], Sh[4] }, k);
                    if (t - m.KnAt < 0.3f && m.Vis) stars.Add((m.X, m.Y, m.Face, t - m.KnAt));
                }
            }
            // оружие
            string wpn = wk, wb = Kits.Base(wk); var W2 = PW;
            if (m.Atk && shoot) W2 = wpn != null ? new[] { 0.22f, -0.06f, 0.3f, 1, 0.65f } : null;
            if (m.Atk && wpn != null && W2 != null)
            {
                var Wb = W2; int sd = m.Kind > 0 ? m.Side : 1;
                if (bash) W2 = Mix(Wb, new[] { Wb[0] + 0.04f, Wb[1] + 0.12f, Wb[2] + 0.25f, Wb[3], Wb[4] }, Mathf.Sin(ap * Mathf.PI));   // оружие в это время отведено
                else if (feint) W2 = Mix(Wb, StrikeW(kind, wb, apb, Wb, sd, wide), fb);
                else W2 = StrikeW(kind, wb, ap, Wb, sd, wide);
                if (!bash && !feint && ap > 0.3f && ap < (wide == 2 ? 0.66f : 0.56f) && !(m.Reach > 0.3f && kind == "thrust")) Smear(Mm, wpn, kind, wb, ap, Wb, col, sd, wide);   // след выпада у цели не рисуем: он прошёл бы сквозь неё
                if (!rec.MenMelee && ap >= 0.42f && ap < 0.5f) sparks.Add((m.X, m.Y, m.Face, kind == "thrust" ? (wb == "pike" ? -3.7f : Thrust(wb) ? -1.35f : -0.85f) : -0.75f, ap));
            }
            else if ((guard && Sh == null || m.WPar && m.Parry >= 0) && W2 != null && !Thrust(wb)) W2 = Mix(W2, new[] { 0.08f, -0.3f, -1.15f, 1, 0.7f }, m.WPar && m.Parry >= 0 ? 1 : Ease(m.Brace));   // без щита — оружие поперёк, принять удар
            else if (cheer && W2 != null) W2 = new[] { W2[0], W2[1] - 0.05f, W2[2] * 0.3f - 0.1f, 1, Mathf.Min(W2[4], 0.3f) + 0.08f * Mathf.Sin(t * 9 + ph0 * 6.283f) };   // вскинули оружие
            else if (W2 != null && m.Mel && !m.Atk) W2 = new[] { W2[0], W2[1] + 0.03f * Mathf.Sin(t * 2.9f + ph0 * 5), W2[2] + 0.1f * Mathf.Sin(t * 3.4f + ph0 * 6.283f), W2[3], W2[4] };   // Р9: остриё ходит
            else if (W2 != null && step != 0) W2 = new[] { W2[0], W2[1], W2[2] + 0.03f * step, W2[3], W2[4] };
            // Г138, отбив наконечника: в начале замаха оружие идёт поперёк — справа налево по чужому древку; искра в миг касания
            if (!float.IsNaN(m.BtAt) && W2 != null && wpn != null && t >= m.BtAt && t < m.BtAt + BeatSec + 0.1f)
            {
                float a = t - m.BtAt, u = Mathf.Clamp01(a / BeatSec), env = Mathf.Clamp01(Mathf.Min(a / 0.05f, (BeatSec + 0.1f - a) / 0.1f));
                W2 = Mix(W2, new[] { 0.1f, -0.26f, Mathf.Lerp(0.55f, -1.05f, u * u * (3 - 2 * u)), 1, 0.8f }, env);
                if (a >= BeatHit && a < BeatHit + 0.3f && m.Vis) stars.Add((m.X, m.Y, m.Face, a - BeatHit));
            }
            // оружие не проходит сквозь противника (Алекс 01.12.2026) — ни в ударе, ни в стойке: остриё не дальше, чем «до врага минус запас»
            bool poleLow = rec.Pairs && !horse && W2 != null && wpn != null && Thrust(wb) && (m.Low || m.Atk);
            // пика — не дальше PikeCone от курса строя (с поворотом корпуса и качанием древка)
            if (poleLow && wb == "pike" && curCourseOk)
            {
                float d = Mathf.DeltaAngle(curCourse * Mathf.Rad2Deg, (m.Face + rot + W2[2]) * Mathf.Rad2Deg) * Mathf.Deg2Rad, c = Mathf.Clamp(d, -PikeCone, PikeCone) - d;
                if (c != 0) W2 = new[] { W2[0], W2[1], W2[2] + c, W2[3], W2[4] };
            }
            if (m.Reach > 0.3f && W2 != null && wpn != null)
            {
                bool lng = Thrust(wb) || wb == "halberd" || wb == "naginata";
                W2 = Stop(W2, wpn, oy, m.Reach - StopAt(m.Atk && !bash && !feint ? ap : -1, kind, m.Out, lng ? 0.75f : 0.45f), lng ? 0.5f : 0.25f);
            }
            // опущенное древко — до первого врага на пути (от кисти вдоль древка): круче к земле, а если мало — кисть назад
            if (poleLow)
            {
                var hp = Mm.T(W2[0], W2[1]).R(W2[2]); float len0 = -men.Get("weapon/" + wpn).Y0;
                float f1 = len0 > 0.5f ? FirstFoe(hp.e, hp.f, -hp.c, -hp.d, len0 * W2[4] + 0.2f, rec.Units[curUnit].Faction) : -1;
                if (f1 > 0)
                {
                    float want = Mathf.Max(0.1f, f1 - 0.2f), sy = Mathf.Max(Mathf.Min(W2[4], 0.3f), Mathf.Min(W2[4], want / len0));
                    W2 = new[] { W2[0], W2[1] + Mathf.Max(0, sy * len0 - want), W2[2], W2[3], sy };
                }
            }
            // Г138: остриё отбито — древко уходит вбок в миг касания и возвращается к концу окна (в это время боец не колет)
            if (!float.IsNaN(m.TpAt) && W2 != null && wpn != null && t >= m.TpAt + BeatHit && t < m.TpTo)
            {
                float a = t - m.TpAt - BeatHit, back = Mathf.Max(0.15f, m.TpTo - m.TpAt - BeatHit - 0.07f);
                float e = a < 0.07f ? a / 0.07f : 1 - (a - 0.07f) / back; e = e * e * (3 - 2 * e);
                W2 = new[] { W2[0], W2[1], W2[2] + (wb == "pike" ? 0.2f : 0.42f) * e, W2[3], W2[4] };
            }
            if (Sh != null && kit.ShieldTop != null) { var sa = Pose(Mm, Sh); float sl = Mathf.Sqrt(sa.a * sa.a + sa.b * sa.b); shOk = sl > 1e-4f; shRaise = raise; shX = sa.e; shY = sa.f; shAx = sa.a / Mathf.Max(1e-4f, sl); shAy = sa.b / Mathf.Max(1e-4f, sl); }
            // плоский боец (В18); стрелок в рукопашной держит запасное оружие одной рукой
            float sway = walking && !m.Atk ? (m.Sp > 2.6f ? 0.11f : 0.07f) * step : 0;
            Flat(kit, bas.T(ox, oy), Mm, sway, wpn, wpn != null ? W2 : null, Sh, st, bowSt, xb, raise, false, false, col, Vector4.zero);
            if (m.Hurt != 0)   // Г138: ранен, но в строю — красная отметина на месте попадания (голова, бок, ноги)
            {
                int hzn = (m.Hurt & 7) - 1; float hsd = (m.Hurt & 8) != 0 ? 0.14f : -0.14f;
                menB.Quad(men.Get("util/disc"), Mm.T(hzn == 0 ? 0 : hsd, hzn == 0 ? -0.03f : hzn == 2 ? 0.08f : 0).S(hzn == 0 ? 0.11f : 0.14f, 0.11f), new Color32(150, 20, 20, 235), new Vector4(0, 0, 1, 0));
            }
        }

        // оружие в ударе: доля круга удара ap → поза (как Rest: x, y, поворот, масштаб поперёк, вдоль); Wb — поза в покое
        // двуручное, широкая дуга (В21): замах за плечо (~115°), удар через цель; through — пронос ещё на ~70° за цель (мимо, ранен, пал),
        // иначе оружие встаёт на щите, оружии или доспехе. Хват — у середины корпуса, обеими руками
        static (float r, float sy) WideAng(float p, bool through)
        {
            if (p < 0.18f) { float e = EaseOut(p / 0.18f); return (0.3f + 1.7f * e, 0.7f - 0.2f * e); }
            if (p < 0.33f) return (2.0f, 0.5f);
            float hit = through ? -0.3f : -0.15f;
            if (p < 0.47f) { float e = (p - 0.33f) / 0.14f; return (2.0f + (hit - 2.0f) * e, 0.5f + 0.5f * e); }
            if (!through) { if (p < 0.7f) return (hit, 1); float e = Ease((p - 0.7f) / 0.3f); return (hit + 0.45f * e, 1 - 0.3f * e); }
            if (p < 0.62f) { float e = EaseOut((p - 0.47f) / 0.15f); return (hit - 1.25f * e, 1 - 0.15f * e); }
            if (p < 0.78f) return (hit - 1.25f, 0.85f);
            { float e = Ease((p - 0.78f) / 0.22f); return (hit - 1.25f + 1.85f * e, 0.85f - 0.15f * e); }
        }
        static float[] StrikeW(string kind, string wb, float ap, float[] Wb, int side = 1, int wide = 0)
        {
            var w = StrikeRaw(kind, wb, ap, Wb);
            if (wide > 0 && kind == "swing") { var (rw, sw) = WideAng(ap, wide == 2); w = new[] { 0.12f, -0.06f, rw, 1, sw }; }
            if (side == 0 && kind == "swing") w = new[] { wide > 0 ? -0.02f : 0.08f, w[1], -w[2], w[3], w[4] };   // рубящий слева: та же дуга зеркально, обратным хватом
            float k = Mathf.Min(ap / 0.1f, (1 - ap) / 0.12f);   // первые 0,1 с и последние 0,12 с — из позы покоя и в неё, без скачка
            return k >= 1 ? w : Mix(Wb, w, Ease(Mathf.Clamp01(k)));
        }
        static float[] StrikeRaw(string kind, string wb, float ap, float[] Wb)
        {
            if (kind == "thrust") return Thrust(wb) ? new[] { Wb[0], (wb == "pike" ? 0 : -0.1f) + ThrustOff(ap), 0, 1, 1 } : new[] { 0.16f, -0.14f + 0.8f * ThrustOff(ap), 0.04f, 1, 1 };
            if (kind == "chop") { var (y2, sy2) = ChopPose(ap); return new[] { 0.2f, y2, 0.1f, 1, sy2 }; }
            var (r2, s2) = SwingAng(ap); return new[] { 0.22f, -0.08f, r2, 1, s2 };
        }
        // след удара: три полупрозрачные копии оружия на 0,03 круга позади — ярче всего в миг удара (ap ≈ 0,43)
        // Запас до противника, м, по доле удара: в стойке rest; колющий — отводит остриё ещё на 0,2, выпад до цели, держит, возврат
        // (остриё длинного оружия всё время упирается в этот предел, так что он и есть движение выпада); прочие — у цели только в миг удара.
        // У цели: у тела 0,17; на щите 0,46; на отбившем оружии 0,55; мимо — недолёт 0,3
        static float StopAt(float ap, string kind, int outc, float rest)
        {
            if (ap < 0) return rest;
            float hit = outc == 2 ? 0.46f : outc == 3 ? 0.55f : outc == 1 ? 0.3f : 0.17f;
            if (kind == "thrust")
            {
                float back = rest + 0.2f;
                if (ap < 0.13f) return rest + 0.2f * EaseOut(ap / 0.13f);
                if (ap < 0.33f) return back;
                if (ap < 0.45f) return back + (hit - back) * ((ap - 0.33f) / 0.12f);
                if (ap < 0.78f) return hit;
                return hit + (rest - hit) * Ease((ap - 0.78f) / 0.22f);
            }
            if (ap < 0.33f) return rest;
            if (ap < 0.45f) return rest + (hit - rest) * ((ap - 0.33f) / 0.12f);
            if (ap < 0.7f) return hit;
            return hit + (rest - hit) * Ease((ap - 0.7f) / 0.3f);
        }
        // Оружие вперёд не дальше lim (м от бойца): сначала рука уходит назад (не больше back), остальное — древко круче к земле
        // (сверху оно короче; не меньше 0,4 своей длины)
        float[] Stop(float[] W, string wpn, float oy, float lim, float back)
        {
            var wp = men.Get("weapon/" + wpn);
            float c = Mathf.Max(0, Mathf.Cos(W[2])), len = -wp.Y0 * c;
            float over = -(oy + W[1]) + len * W[4] - lim;
            if (over <= 0 || len < 0.05f) return W;
            float b = Mathf.Min(over, back), sy = Mathf.Max(Mathf.Min(W[4], 0.4f), W[4] - (over - b) / len);
            b += Mathf.Max(0, over - b - (W[4] - sy) * len);   // не хватило укорочения — рука ещё назад
            return new[] { W[0], W[1] + b, W[2], W[3], sy };
        }
        void Smear(Aff Mm, string wpn, string kind, string wb, float ap, float[] Wb, Color32 col, int side = 1, int wide = 0)
        {
            var p = men.Get("weapon/" + wpn);
            float env = Mathf.Clamp01(1 - Mathf.Abs(ap - 0.43f) / 0.13f);
            for (int g = 1; g <= 3; g++)
            {
                float apg = ap - 0.03f * g, a = (0.45f - 0.12f * g) * env;
                if (apg < 0.3f || a <= 0.02f) continue;
                var c = col; c.a = (byte)(255 * a);
                menB.Quad(p, Pose(Mm, StrikeW(kind, wb, apg, Wb, side, wide)), c, Vector4.zero);
            }
        }
        // сбит с ног конём (Г90): падает навзничь (прочь от курса) за 0,25 с, лежит, за 0,35 с до подъёма встаёт
        // Отброс (В20): летит назад 0,7–1,4 м за 0,35 с, кувыркаясь (в полёте крупнее), на земле — пыль; встаёт — возвращается
        // к своему месту (в движке он лежит там, где сбит)
        void DrawDown(ManP m, Color32 col)
        {
            var kit = m.Kit;
            float e = Mathf.Min(Ease(Mathf.Clamp01(m.Down / 0.25f)), Mathf.Clamp01(m.Rise / 0.35f));
            float a = Mathf.Atan2(Mathf.Cos(m.Face), -Mathf.Sin(m.Face)) + (H(m.Seed, 91) - 0.5f) * 0.6f;
            float fl = Mathf.Clamp01(m.Down / 0.35f), back = Mathf.Clamp01(m.Rise / 0.6f), D = (0.7f + 0.7f * H(m.Seed, 90)) * (1 - (1 - fl) * (1 - fl)) * back;
            float x = m.X + Mathf.Cos(a) * D, y = m.Y + Mathf.Sin(a) * D, air0 = 1 + 0.18f * Mathf.Sin(fl * Mathf.PI), spin = (H(m.Seed, 92) - 0.5f) * 1.4f * (1 - fl);
            if (m.Down > 0.25f && m.Down < 0.85f) Dust(Aff.At(x, y), 0, 0, m.Down - 0.25f, 0.6f, m.Seed);
            // В21 (Алекс 01.12.2026): сбитый с ног — тем же видом сверху, что и стоящий (как павшие и раненые): его отбрасывает и крутит,
            // оружие и щит лежат рядом, краски чуть темнее; фигуры в рост с руками и ногами больше нет
            var cm = Aff.At(x, y).R(m.Face + spin * 2.2f + (H(m.Seed, 93) - 0.5f) * 1.2f * e).S(air0, air0);
            var dp = new Vector4(0, 0.22f * e, 0, 0);
            string w = kit.Base == "bow" || kit.Weapon == "crossbow" ? (kit.Side != "none" ? kit.Side : null) : kit.Weapon;
            if (w != null) deadTop.Quad(men.Get("weapon/" + w), cm.T(0.38f, 0.1f).R(2.6f + (H(m.Seed, 94) - 0.5f) * 0.9f).S(LyingScale(w), LyingScale(w)), Lying(col, w), dp);
            if (kit.ShieldFlat != null) deadTop.Quad(men.Get(kit.ShieldFlat), cm.T(-0.46f, 0.06f).R(H(m.Seed, 95) * 6.283f).S(0.85f, 0.85f), Col(kit.ShieldCol, col), dp);
            deadTop.Quad(men.Get(kit.Body), cm, Col(kit.BodyCol, col), BodyP(kit, dp));
            deadTop.Quad(men.Get(kit.Head), cm.T(0, -0.03f), kit.HeadTint ? Col(kit.HeadCol, col) : col, kit.HeadTint ? new Vector4(0, dp.y, 0, 1) : Mt(kit.HelmTint, dp));
        }

        // сшибка (В20): конь две пятых секунды шёл быстрее 6 м/с не в схватке, потом две пятых — медленнее 0,6 того и уже
        // в схватке — врезался. Возраст удара (с); −1 — не было за 0,6 с. Без состояния — по кадрам записи (и при перемотке)
        float ImpactAge(int ui, int id, int f0, float t)
        {
            int last = Math.Min(f0 + 1, rec.Men.Count - 2);   // кадр вперёд есть: счёт идёт впереди показа
            for (int f = last; f >= Math.Max(3, f0 - 3); f--)
            {
                float b = Mathf.Min(SpeedAt(ui, id, f - 3), SpeedAt(ui, id, f - 2));
                if (b < 6 || SpeedAt(ui, id, f - 1) > 0.6f * b || SpeedAt(ui, id, f) > 0.6f * b) continue;
                if (InEng(ui, id, f - 3) || !InEng(ui, id, f) && !InEng(ui, id, f + 1)) continue;
                return t - (f - 1) * (float)rec.Dt;
            }
            return -1;
        }
        bool InEng(int ui, int id, int f) { var e = rec.Men[f][ui].Eng; return e != null && Array.IndexOf(e, id) >= 0; }
        float SpeedAt(int ui, int id, int f)
        {
            var a = rec.Men[f][ui].Xyh; var b = rec.Men[f + 1][ui].Xyh;
            if (3 * id + 1 >= a.Length || 3 * id + 1 >= b.Length || float.IsNaN(a[3 * id]) || float.IsNaN(b[3 * id])) return 0;
            float dx = b[3 * id] - a[3 * id], dy = b[3 * id + 1] - a[3 * id + 1];
            return Mathf.Sqrt(dx * dx + dy * dy) / (float)rec.Dt;
        }
        // пыль: два-три клуба в осях m у (x, y), растут и гаснут за life с
        void Dust(Aff m, float x, float y, float age, float life, int seed)
        {
            if (age < 0 || age >= life) return;
            float u = age / life; var soft = men.Get("util/soft"); var solid = new Vector4(0, 0, 1, 0);
            for (int k = 0; k < 3; k++)
            {
                float ox = (H(seed, 100 + k) - 0.5f) * 1.2f, oy = (H(seed, 103 + k) - 0.5f) * 0.6f, r = (0.5f + 0.5f * H(seed, 106 + k)) * (0.5f + 1.2f * u);
                decals.Quad(soft, m.T(x + ox * (0.6f + u), y + oy).S(r * 1.6f, r * 1.6f), new Color32(146, 122, 82, (byte)(190 * (1 - u) * (1 - u))), solid);
            }
        }
        // щепки сломанного копья: от острия вперёд и в стороны, кувыркаются, падают за 0,5 с
        void Splinters(Aff bas, float age, int seed)
        {
            float u = age / 0.5f, fly = 1 - (1 - u) * (1 - u); var px = men.Get("util/px"); var solid = new Vector4(0, 0, 1, 0);
            for (int k = 0; k < 6; k++)
            {
                float ang = (H(seed, 110 + k) - 0.5f) * 2.2f, dist = (0.6f + 1.4f * H(seed, 116 + k)) * fly;
                var at = bas.T(0.2f + Mathf.Sin(ang) * dist, -2.4f - Mathf.Cos(ang) * dist).R(ang + 8 * u * (H(seed, 122 + k) - 0.5f));
                air.Quad(px, at.S(0.5f, 2.5f + 2 * H(seed, 128 + k)), new Color32(120, 84, 48, (byte)(255 * (1 - u * u))), solid);
            }
        }

        // ── плоский боец (В18), как fMan пробы: ступни или ноги в седле, поклажа, предплечья, тело, щит ребром, голова,
        // оружие, кисти. M0 — оси бойца без покачивания, Mm — с покачиванием и выпадом; sway — на сколько качнуло плечи
        // (голова качается меньше); raise — щит над головой под стрелами, slung — щит за спиной (бегство); dim — приглушение ──
        static readonly Vector4 Tint1 = new Vector4(0, 0, 0, 1);
        static readonly float[] RaiseSh = { -0.03f, -0.05f, -0.1f, 1, 0.9f };
        // цвет части: свой (RGB) или цвет стороны, сдвинутый к белому или чёрному
        static Color32 Col(Tint t, Color32 team)
        {
            if (t.Rgb >= 0) return new Color32((byte)(t.Rgb >> 16), (byte)(t.Rgb >> 8 & 255), (byte)(t.Rgb & 255), 255);
            if (t.Tone == 0) return team;
            return Color32.Lerp(team, t.Tone > 0 ? new Color32(255, 255, 255, team.a) : new Color32(0, 0, 0, team.a), Mathf.Abs(t.Tone));
        }
        void Flat(Kit k, Aff M0, Aff Mm, float sway, string wpn, float[] W, float[] Sh, float feet, int bowSt, int xb, bool raise, bool slung, bool mounted, Color32 team, Vector4 dim)
        {
            var B = menB; var tint = new Vector4(0, dim.y, 0, 1);
            if (mounted) B.Quad(men.Get(k.Rider), M0, Col(k.Cloth, team), dim);
            else if (feet != 0) { var bt = men.Get("boot"); B.Quad(bt, M0.T(-0.085f, 0.02f + 0.15f * feet), team, dim); B.Quad(bt, M0.T(0.085f, 0.02f - 0.15f * feet), team, dim); }
            string bw = Kits.Base(wpn);
            bool bowRest = bw == "bow" && bowSt == 0;   // лук в покое — опущен у левого бока вдоль тела; поперёк — когда стреляет
            Vector2? hr, hl; bool showL;
            if (bowRest) { hr = null; hl = new Vector2(-0.36f, 0.02f); showL = true; }
            else (hr, hl, showL) = HandsOf(bw, W, raise ? RaiseSh : slung ? null : Sh, bowSt, xb);
            if (k.Back != null) B.Quad(men.Get(k.Back), Mm, Col(k.BackCol, team), dim);
            if (slung && k.ShieldFlat != null) B.Quad(men.Get(k.ShieldFlat), Mm.T(0, 0.15f).S(0.7f, 0.7f), Col(k.ShieldCol, team), dim);
            // В21 (Алекс 01.12.2026): рук и кистей нет — оружие и щит у корпуса, как у образца; руки остаются только у стрелков
            bool arms = bw == "bow" || wpn == "crossbow";
            if (!arms) { hr = null; hl = null; }
            var arm = men.Get("arm"); var sleeve = Col(k.Sleeve, team);
            for (int side = 1; side >= -1; side -= 2)
            {
                var h = side > 0 ? hr : hl; if (h == null) continue;
                float ex = side * ElbX, dx = h.Value.x - ex, dy = h.Value.y - ElbY, L = Mathf.Sqrt(dx * dx + dy * dy);
                if (L >= 0.02f) B.Quad(arm, Mm.T(ex, ElbY).R(Mathf.Atan2(dx, -dy)).S(1, L / FaLen), sleeve, tint);
            }
            B.Quad(men.Get(k.Body), Mm, Col(k.BodyCol, team), BodyP(k, dim));
            if (Sh != null && !raise && !slung && k.ShieldTop != null) B.Quad(men.Get(k.ShieldTop), Pose(Mm, Sh), Col(k.ShieldCol, team), dim);
            var hm = Mm.T(0, -0.03f).R(-0.4f * sway);
            B.Quad(men.Get(k.Head), hm, k.HeadTint ? Col(k.HeadCol, team) : team, k.HeadTint ? tint : Mt(k.HelmTint, dim));
            if (k.Plume != null) Plume(B, k, hm, dim);
            if (raise && k.ShieldFlat != null) B.Quad(men.Get(k.ShieldFlat), Mm.T(-0.03f, -0.05f).R(-0.1f).S(0.95f, 0.95f), Col(k.ShieldCol, team), dim);   // щит над головой
            if (bowRest && k.BowPart != null) B.Quad(men.Get(k.BowPart + "0"), Mm.T(-0.08f, 0.02f).R(-Mathf.PI / 2).S(0.8f, 0.8f), team, dim);
            else if (bw == "bow" && k.BowPart != null) B.Quad(men.Get(k.BowPart + bowSt), Mm, team, dim);
            else if (wpn == "crossbow") B.Quad(men.Get("xbow/" + xb), Mm, team, dim);
            else if (W != null && wpn != null)
            {
                var wm = Pose(Mm, W); var wp = men.Get("weapon/" + wpn);
                B.Quad(wp, wm, team, dim);
                if (k.Pennon != -1 && (wpn == "lance" || wpn == "spear" || wpn == "halberd")) Pennon(B, k, wm, wp, team, dim);
            }
            var hand = men.Get(k.Hand);
            if (hr != null) B.Quad(hand, Mm.T(hr.Value.x, hr.Value.y), team, dim);
            if (hl != null && showL) B.Quad(hand, Mm.T(hl.Value.x, hl.Value.y), team, dim);
        }
        // приметы стиля (Kits.Flavor): металл в цвет — четвёртый режим шейдера (w = 2, цвет в x числом 0xRRGGBB)
        static Vector4 Mt(int rgb, Vector4 dim) => rgb < 0 ? dim : new Vector4(rgb, dim.y, 0, 2);
        static Vector4 BodyP(Kit k, Vector4 dim) => k.ArmTint >= 0 && k.Layout != "cloth" && k.Layout != "dou" ? Mt(k.ArmTint, dim) : dim;
        static Color32 Rgb(int c) => new Color32((byte)(c >> 16), (byte)(c >> 8 & 255), (byte)(c & 255), 255);
        // плюмаж на шлеме (вид сверху): кисть — комок на макушке, перо — лежит назад, конский хвост — длинный и узкий
        void Plume(Batch B, Kit k, Aff h, Vector4 dim)
        {
            var disc = men.Get("util/disc"); var solid = new Vector4(0, dim.y, 1, 0);
            var c = Rgb(k.PlumeRgb); var d = Color32.Lerp(c, new Color32(0, 0, 0, 255), 0.35f);
            switch (k.Plume)
            {
                case "tassel": B.Quad(disc, h.T(0, 0.04f).S(0.15f, 0.15f), d, solid); B.Quad(disc, h.T(0, 0.03f).S(0.11f, 0.11f), c, solid); break;
                case "plume": B.Quad(disc, h.T(0, 0.2f).S(0.17f, 0.4f), d, solid); B.Quad(disc, h.T(0.01f, 0.18f).S(0.12f, 0.34f), c, solid); break;
                case "horsetail": B.Quad(disc, h.T(0, 0.3f).S(0.1f, 0.5f), d, solid); B.Quad(disc, h.T(0, 0.26f).S(0.07f, 0.42f), c, solid); B.Quad(disc, h.T(0, 0.02f).S(0.08f, 0.08f), c, solid); break;
            }
        }
        // флажок у острия копья: полотнище вбок от древка и раздвоенный конец
        void Pennon(Batch B, Kit k, Aff wm, Part wp, Color32 team, Vector4 dim)
        {
            if (!wp.Ok) return;
            var px = men.Get("util/px"); var solid = new Vector4(0, dim.y, 1, 0);
            var c = k.Pennon == -2 ? team : Rgb(k.Pennon); var d = Color32.Lerp(c, new Color32(0, 0, 0, 255), 0.4f);
            float y = wp.Y0 + 0.32f;
            B.Quad(px, wm.T(0.15f, y + 0.02f).S(2.9f, 2.6f), d, solid);
            B.Quad(px, wm.T(0.14f, y).S(2.5f, 2.2f), c, solid);
            B.Quad(px, wm.T(0.33f, y - 0.06f).S(1.3f, 0.9f), c, solid);
            B.Quad(px, wm.T(0.33f, y + 0.07f).S(1.3f, 0.9f), c, solid);
        }
        // тонкая полоска (поводья) из белого квадрата: от (x0, y0) к (x1, y1) в осях m, ширина w метров
        void Strip(Batch B, Aff m, float x0, float y0, float x1, float y1, float w, Color32 c)
        {
            float dx = x1 - x0, dy = y1 - y0, L = Mathf.Sqrt(dx * dx + dy * dy);
            B.Quad(men.Get("util/px"), m.T((x0 + x1) / 2, (y0 + y1) / 2).R(Mathf.Atan2(dx, -dy)).S(w / 0.1f, L / 0.1f), c, new Vector4(0, 0, 1, 0));
        }

        // ── руки (В15), как handsOf полигона: правая — на рукояти; копьё, пика, вилы без щита — двумя руками (левая впереди
        // по древку); левая — за щитом (не видна), на луке или ложе арбалета; без всего — у бедра ──
        static readonly float[] BowD = { 0, 0.15f, 0.55f, 1, 0 };
        const float ElbX = 0.215f, ElbY = 0, FaLen = 0.3f;
        static Vector2 OnPose(float[] T, float x, float y)
        {
            float c = Mathf.Cos(T[2]), sn = Mathf.Sin(T[2]), px = x * T[3], py = y * T[4];
            return new Vector2(T[0] + px * c - py * sn, T[1] + px * sn + py * c);
        }
        internal static (Vector2? r, Vector2? l, bool showL) HandsOf(string weapon, float[] W, float[] Sh, int bowSt = 0, int xb = 0)
        {
            if (weapon == "bow")
            {
                float d = BowD[bowSt], ty = -0.2f - 0.02f * d, cy = -0.56f - 0.1f * d;
                return (new Vector2(0.02f, Mathf.Min(0.05f, ty + 0.36f * d + 0.03f)), new Vector2(0, (ty + cy) / 2), true);
            }
            if (weapon == "crossbow") return (xb >= 2 ? new Vector2(0.05f, xb == 2 ? -0.4f : -0.2f) : new Vector2(0.05f, -0.02f), new Vector2(0.05f, xb >= 2 ? -0.46f : -0.3f), true);
            Vector2? r = W != null ? new Vector2(W[0], W[1]) : (Vector2?)null;
            if (W != null && Sh == null && (weapon == "pike" || weapon == "spear" || weapon == "fork")) return (r, OnPose(W, 0, -0.4f), true);
            return (r, Sh != null ? new Vector2(Sh[0], Sh[1]) : new Vector2(-0.235f, -0.07f), Sh == null);
        }

        // ── павшие и кровь (В8, В13) ──
        static readonly Color32 Blood = new Color32(123, 18, 18, 255);
        const float DismountSec = 9;
        // пеший облик всадника: то же тело и щит, в руке клинок вместо копья
        readonly Dictionary<Kit, Kit> footKits = new Dictionary<Kit, Kit>();
        Kit FootKit(Kit k)
        {
            if (footKits.TryGetValue(k, out var f)) return f;
            f = k.Copy(); f.Horse = false; if (Kits.Base(f.Weapon) == "lance" || Thrust(Kits.Base(f.Weapon))) { f.Weapon = "sword"; f.Base = "sword"; }
            return footKits[k] = f;
        }
        void DrawDead(double t, int f0, Color32[] unitCol, Func<float, float, float, bool> In)
        {
            var solid = new Vector4(0, 0, 1, 0); var disc = men.Get("util/disc");
            for (int i = 0; i < rec.Dead.Count; i++)
            {
                var dd = rec.Dead[i];
                if (dd.Frame > f0 + 1 || dd.Frame == f0 + 1 && !(dd.T <= t) || !In(dd.X, dd.Y, 3)) continue;   // Б2: лежит с мига удара
                int seed = dd.Frame * 131 + dd.Unit * 7919 + Mathf.RoundToInt(dd.X * 13) + Mathf.RoundToInt(dd.Y * 7);
                float age = (float)(t - dd.T), grow = Mathf.Min(1, 0.25f + age / 1.2f), a = dd.Dir * Mathf.Deg2Rad;
                // где его видели живым (сглаживание), отброс по удару 0,25–0,65 м за 0,3 с; у места удара — брызги
                float X0 = dd.X, Y0 = dd.Y;
                var va = dd.Man > 0 && vis != null ? vis[dd.Unit] : null;
                if (va != null && dd.Man < va.Length && va[dd.Man].T > 0) { X0 += va[dd.Man].Dx; Y0 += va[dd.Man].Dy; }
                float kd = dd.Part == 3 || dd.Killed ? 0 : (0.25f + 0.4f * H(seed, 58)) * Ease(Mathf.Min(1, age / 0.3f));
                float X = X0 + Mathf.Cos(a) * kd, Y = Y0 + Mathf.Sin(a) * kd;
                if (age < 0.45f && dd.Part != 3) Spray(X0, Y0, a, age, seed, disc);
                float big = dd.Part == 3 ? 1.7f : dd.Part == 0 ? 0.65f : dd.Part == 2 ? 0.85f : 1;
                if (!dd.Killed && dd.Part != 3) big *= 0.55f;   // раненый: лужа до полуширины тела
                for (int k = 0; k < 3; k++)
                {
                    float r = (0.15f + 0.13f * H(seed, k)) * big * grow, off = (0.3f + 0.35f * H(seed, k + 7)) * grow;
                    float ox = Mathf.Cos(a) * off + (H(seed, k + 3) - 0.5f) * 0.3f, oy = Mathf.Sin(a) * off + (H(seed, k + 5) - 0.5f) * 0.3f;
                    decals.Quad(disc, Aff.At(X + ox, Y + oy).R(a).S(2 * r, 2 * r * (0.65f + 0.35f * H(seed, k + 9))), Blood, solid);
                }
                // павший с известным номером — в своём комплекте (тот же выбор, что у живого бойца)
                var u = kits[dd.Unit]; var kit = dd.Man > 0 ? u[(int)(H(rec.Units[dd.Unit].Id * 7919 + dd.Man, 4) * u.Length)] : u[(int)(H(seed, 50) * u.Length)];
                var col = unitCol[dd.Unit];
                // Г138: пал конь, а всадник жив (выбыл, не убит) — слетает, 1,3 с лежит, встаёт и пешком, прихрамывая, уходит в тыл;
                // через DismountSec пропадает (последние 1,5 с тает). В счёте боя он выбывший: в строй не возвращается
                if (dd.Part == 3 && kit.Horse && !dd.Killed && age > 0.55f + 1.3f)
                {
                    float he0 = 1, wt = age - 1.85f;
                    var fm0 = Aff.At(X, Y).R(a + Mathf.PI / 2 + (H(seed, 52) - 0.5f) * 0.5f);
                    corpses.Quad(dead.Get(kit.DeadHorse), fm0.S(1, he0).T(0, -0.6f), col, new Vector4(0, 0.38f, 0, 0));
                    if (wt < DismountSec)
                    {
                        var land = fm0.T(-0.9f, 0.3f); float rear = (dd.Facing + 180 + (H(seed, 61) - 0.5f) * 50) * Mathf.Deg2Rad;
                        float up = Mathf.Clamp01(wt / 0.6f), go = Mathf.Max(0, wt - 0.6f), dist = 1.15f * go, ph = go * 1.5f;
                        float wx = land.e + Mathf.Sin(rear) * dist, wy = land.f - Mathf.Cos(rear) * dist;
                        byte al = (byte)(255 * Mathf.Clamp01((DismountSec - wt) / 1.5f)); var c2 = col; c2.a = al;
                        var fk = FootKit(kit); var (W0, S0) = Rest(fk, 0, 0);
                        float limp = go > 0 ? Mathf.Sin(ph * 6.283f) : 0;
                        var wm = Aff.At(wx, wy).R(Mathf.LerpAngle(dd.Facing, dd.Facing + 180 + (H(seed, 61) - 0.5f) * 50, Ease(up)) * Mathf.Deg2Rad + 0.09f * limp).S(0.6f + 0.4f * up, 0.6f + 0.4f * up);
                        Flat(fk, wm, wm, 0, fk.Weapon, W0, S0, go > 0 ? limp * (limp > 0 ? 1 : 0.45f) : 0, 0, 0, false, false, false, c2, Vector4.zero);
                    }
                    continue;
                }
                bool rider = dd.Part == 3 && kit.Horse, wounded = !dd.Killed && !rider;
                // удар (В13): первые 0,15 с боец ещё стоит — его качнуло по удару; потом падает
                if (age < 0.15f && !rider)
                {
                    float k2 = age / 0.15f, d = dd.Dir * Mathf.Deg2Rad;
                    float sx = X + Mathf.Cos(d) * 0.05f * k2, sy = Y + Mathf.Sin(d) * 0.05f * k2;
                    var (W, Sh) = Rest(kit, 0, 0);
                    var sm = Aff.At(sx, sy).R(dd.Facing * Mathf.Deg2Rad + (H(seed, 55) - 0.5f) * 0.6f * k2);
                    Flat(kit, sm, sm, 0, kit.Weapon, W, Sh, 0, 0, 0, false, false, false, col, Vector4.zero);
                    continue;
                }
                int v = (int)(H(seed, 51) * 2);
                float p = Mathf.Min(1, (age - 0.15f) / 0.35f), e = 1 - (1 - p) * (1 - p);
                var dp = new Vector4(0, wounded ? 0 : 0.38f, 0, 0); var dpt = new Vector4(0, dp.y, 0, 1);   // раненый — краски живые
                var fm = Aff.At(X, Y).R(a + Mathf.PI / 2 + (H(seed, 52) - 0.5f) * 0.5f);
                if (rider)
                {
                    // убитый конь лежит; всадник слетает с него (В13): за 0,55 с — в сторону от туши, в полёте крупнее
                    float he = 1 - Mathf.Pow(1 - Mathf.Min(1, age / 0.5f), 2);
                    corpses.Quad(dead.Get(kit.DeadHorse), fm.S(1, 0.4f + 0.6f * he).T(0, -0.6f), col, new Vector4(0, 0.38f, 0, 0));
                    float fl = Mathf.Min(1, age / 0.55f), k3 = 1 + 0.3f * Mathf.Sin(fl * Mathf.PI);
                    fm = fm.T(-0.9f * Ease(fl), 0.3f * Ease(fl)).S(k3, k3);
                }
                float flip = 1;
                if (wounded)
                {
                    // раненый — как у автора Iron Kings (Алекс 30.11.2026): тот же вид сверху на месте, краски живые, на месте
                    // попадания — красная отметина, лужа вдвое меньше, чем у убитого; оружие выпало к ноге остриём назад, щит рядом
                    // плашмя; покачивается и через 4–12 с затихает. Фигуры в рост и следа ползущего больше нет
                    float life = Mathf.Min(Mathf.Max(0, age - 0.5f), 4 + 8 * H(seed, 54));
                    var wb0 = Aff.At(X, Y).R(dd.Facing * Mathf.Deg2Rad + 0.1f * Mathf.Sin(life * 2.3f + seed) + (H(seed, 52) - 0.5f) * 0.4f * e);
                    string w = kit.Base == "bow" || kit.Weapon == "crossbow" ? kit.Side : kit.Weapon;
                    if (w != null && w != "none") deadTop.Quad(men.Get("weapon/" + w), wb0.T(0.36f, 0.12f).R(2.7f + (H(seed, 56) - 0.5f) * 0.8f).S(LyingScale(w), LyingScale(w)), Lying(col, w), dp);
                    if (kit.ShieldFlat != null) deadTop.Quad(men.Get(kit.ShieldFlat), wb0.T(-0.45f, 0.05f).R(H(seed, 57) * 6.283f).S(0.85f, 0.85f), Col(kit.ShieldCol, col), dp);
                    deadTop.Quad(men.Get(kit.Body), wb0, Col(kit.BodyCol, col), BodyP(kit, dp));
                    deadTop.Quad(men.Get(kit.Head), wb0.T(0, -0.03f), kit.HeadTint ? Col(kit.HeadCol, col) : col, kit.HeadTint ? dpt : dp);
                    float mx = dd.Part == 0 ? 0 : (H(seed, 59) < 0.5f ? -0.14f : 0.14f), my = dd.Part == 0 ? -0.03f : dd.Part == 2 ? 0.08f : 0, mr = dd.Part == 0 ? 0.11f : 0.14f;
                    deadTop.Quad(disc, wb0.T(mx, my).S(mr, mr * 0.8f), new Color32(150, 20, 20, 235), solid);
                    continue;
                }
                // падение: тело «ложится» от ног — голова туда, куда толкнул удар
                var cm = fm.S(flip, 0.25f + 0.75f * e).T(0, -0.8f);
                if (!wounded)
                {
                    // убитый — как у автора Iron Kings (Алекс 30.11.2026, Р10): тело остаётся на месте тем же видом сверху и темнеет
                    // за 0,35 с; фигуры в рост нет. Оружие и щит — рядом плашмя
                    cm = (rider ? fm : Aff.At(X, Y)).R((rider ? 0 : dd.Facing * Mathf.Deg2Rad) + (H(seed, 52) - 0.5f) * 0.7f * e);
                    dp = new Vector4(0, 0.68f * p, 0, 0); dpt = new Vector4(0, dp.y, 0, 1);
                    deadTop.Quad(men.Get(kit.Body), cm, Col(kit.BodyCol, col), BodyP(kit, dp));
                    deadTop.Quad(men.Get(kit.Head), cm.T(0, -0.03f), kit.HeadTint ? Col(kit.HeadCol, col) : col, kit.HeadTint ? dpt : dp);
                    cm = cm.T(0, 0.3f);   // оружие и щит ниже считаются от этой точки
                }
                if (!wounded)
                {
                    string w = kit.Base == "bow" || kit.Weapon == "crossbow" ? (kit.Side != "none" ? kit.Side : null) : kit.Weapon;
                    var wm = cm.T(0.45f + 0.15f * H(v * 131 + 7, 5), -0.25f + 0.5f * H(v * 131 + 7, 6)).R(H(v * 131 + 7, 7) * 6.283f);
                    if (w != null) deadTop.Quad(men.Get("weapon/" + w), wm.S(LyingScale(w), LyingScale(w)), Lying(col, w), dp);
                    else if (kit.BowPart != null) deadTop.Quad(men.Get(kit.BowPart + "0"), wm, col, dp);
                    if (kit.ShieldFlat != null) deadTop.Quad(men.Get(kit.ShieldFlat), cm.T(-0.48f - 0.15f * H(v * 131 + 7, 8), -0.1f + 0.4f * H(v * 131 + 7, 9)).R(H(v * 131 + 7, 10) * 6.283f).S(0.85f, 0.85f), Col(kit.ShieldCol, col), dp);
                    if (dd.Part == 0 && p >= 1) deadTop.Quad(disc, cm.T(0, -0.33f).S(0.2f, 0.2f), new Color32(123, 18, 18, 204), solid);
                }
            }
        }

        // брызги удара (Iron Kings): 7 капель разлетаются по удару за 0,45 с и гаснут; первые 0,1 с — красная вспышка
        void Spray(float x, float y, float a, float age, int seed, Part disc)
        {
            float u = age / 0.45f, fly = 1 - (1 - u) * (1 - u); var solid = new Vector4(0, 0, 1, 0);
            for (int k = 0; k < 7; k++)
            {
                float ang = a + (H(seed, 70 + k) - 0.5f) * 1.1f, dist = (0.3f + 1.1f * H(seed, 77 + k)) * fly, r = (0.04f + 0.05f * H(seed, 84 + k)) * (1 - 0.5f * u);
                air.Quad(disc, Aff.At(x + Mathf.Cos(ang) * dist, y + Mathf.Sin(ang) * dist).S(2 * r, 2 * r), new Color32(150, 20, 20, (byte)(255 * (1 - u * u))), solid);
            }
            if (age < 0.1f) { float e = age / 0.1f, k2 = 0.6f + 0.9f * e; air.Quad(men.Get("util/spark"), Aff.At(x, y).R(a + Mathf.PI / 2).S(k2, k2), new Color32(255, 70, 50, (byte)(230 * (1 - e))), solid); }
        }

        // лежащее оружие сверху короче: пика и копьё лежат, видны целиком, но рисунок рассчитан на стоящих — ужимаем
        // древковое на земле — полупрозрачное: в свалке лежащие копья не должны спорить с копьями в руках
        static Color32 Lying(Color32 c, string w) { var b = Kits.Base(w); if (b == "pike" || b == "lance" || b == "spear" || b == "fork") c.a = 120; return c; }
        static float LyingScale(string w) { var b = Kits.Base(w); return b == "pike" || b == "lance" ? 0.4f : b == "spear" || b == "fork" ? 0.7f : 0.9f; }

        // брошенное на бегу (В11): кто бросил оружие (почти половина), — оно лежит там, где отряд побежал
        void DrawDropped(int f0, Color32[] unitCol, Func<float, float, float, bool> In)
        {
            var dp = new Vector4(0, 0.38f, 0, 0);
            for (int ui = 0; ui < rec.Units.Count; ui++)
            {
                var L = rec.States?[ui]; if (L == null || L.Count < 4) continue;
                var info = rec.Units[ui]; var ks = kits[ui];
                for (int i = 2; i + 1 < L.Count && L[i] <= f0; i += 2)
                {
                    bool fl = L[i + 1] == 1 || L[i + 1] == 3, was = L[i - 1] == 1 || L[i - 1] == 3;
                    if (!fl || was || L[i] >= rec.Men.Count) continue;   // начало бегства
                    var mf = rec.Men[L[i]][ui]; int n = mf.Xyh.Length / 3;
                    for (int id = 1; id < n; id++)
                    {
                        float x = mf.Xyh[3 * id]; if (float.IsNaN(x)) continue;
                        float y = mf.Xyh[3 * id + 1]; int seed = info.Id * 7919 + id;
                        if (!Drops(seed) || !In(x, y, 3)) continue;
                        var kit = ks[(int)(H(seed, 4) * ks.Length)];
                        string w = kit.Base == "bow" || kit.Weapon == "crossbow" ? (kit.Side != "none" ? kit.Side : null) : kit.Weapon;
                        var at = Aff.At(x, y).R(H(seed, 22) * 6.283f);
                        if (w != null) deadTop.Quad(men.Get("weapon/" + w), at.S(0.9f, Kits.Base(w) == "pike" ? 0.5f : 0.9f), unitCol[ui], dp);
                        else if (kit.BowPart != null) deadTop.Quad(men.Get(kit.BowPart + "0"), at, unitCol[ui], dp);
                    }
                }
            }
        }

        // вода под точкой: глубокая (7), брод (8), ров (16)
        bool Wet(float x, float y)
        {
            var mp = rec.Map; if (mp == null) return false;
            int cx = (int)(x / mp.Cell), cy = (int)(y / mp.Cell); if (cx < 0 || cy < 0 || cx >= mp.W || cy >= mp.H) return false;
            int k = mp.T[cy * mp.W + cx]; return k == 7 || k == 8 || k == 16;
        }
        // ── стрелы: упавшие — торчат, в полёте — дугой с тенью ──
        // Г138: кони без всадников — уходят от боя рысью и через LooseSec пропадают (последние 1,5 с тают)
        void DrawLoose(float t, Func<float, float, float, bool> In, Color32[] unitCol, float ppm)
        {
            float ta = rec.LooseMps / Mathf.Max(0.1f, rec.LooseAcc);
            foreach (var h in rec.Loose)
            {
                float tau = t - h.T0; if (tau < 0 || tau > rec.LooseSec || h.Unit >= kits.Length) continue;
                float v = Mathf.Min(rec.LooseMps, rec.LooseAcc * tau), sd = tau < ta ? 0.5f * rec.LooseAcc * tau * tau : 0.5f * rec.LooseAcc * ta * ta + rec.LooseMps * (tau - ta);
                float a = h.Dir * Mathf.Deg2Rad, x = h.X + Mathf.Sin(a) * sd, y = h.Y - Mathf.Cos(a) * sd, pathFace = float.NaN;
                // путь из записи (обходит отряды и лес): место — между точками кадров, курс — по отрезку, сглажен с соседним
                if (h.P != null && h.P.Count >= 4)
                {
                    float fp = Mathf.Max(0, t / (float)rec.Dt - h.F0); int n2 = h.P.Count / 2, i0 = Mathf.Min((int)fp, n2 - 2); float q = Mathf.Clamp01(fp - i0);
                    x = Mathf.Lerp(h.P[2 * i0], h.P[2 * i0 + 2], q); y = Mathf.Lerp(h.P[2 * i0 + 1], h.P[2 * i0 + 3], q);
                    float hx = h.P[2 * i0 + 2] - h.P[2 * i0], hy = h.P[2 * i0 + 3] - h.P[2 * i0 + 1];
                    if (hx * hx + hy * hy > 1e-4f)
                    {
                        float h0 = Mathf.Atan2(hx, -hy) * Mathf.Rad2Deg, h1 = h0;
                        if (i0 + 2 < n2) { float jx = h.P[2 * i0 + 4] - h.P[2 * i0 + 2], jy = h.P[2 * i0 + 5] - h.P[2 * i0 + 3]; if (jx * jx + jy * jy > 1e-4f) h1 = Mathf.Atan2(jx, -jy) * Mathf.Rad2Deg; }
                        pathFace = Mathf.LerpAngle(h0, h1, q);
                    }
                }
                if (!In(x, y, 3)) continue;
                var u = kits[h.Unit]; int seed = rec.Units[h.Unit].Id * 7919 + h.Man; var kit = u[(int)(H(seed, 4) * u.Length)];
                if (!kit.Horse) continue;
                float face = (float.IsNaN(pathFace) ? h.Facing + Mathf.Clamp(Mathf.DeltaAngle(h.Facing, h.Dir), -120 * tau, 120 * tau) : pathFace) * Mathf.Deg2Rad;
                byte al = (byte)(255 * Mathf.Clamp01((rec.LooseSec - tau) / 1.5f));
                var col = unitCol[h.Unit]; col.a = al; var white = new Color32(255, 255, 255, al); var z = Vector4.zero;
                var bas = Aff.At(x, y).R(face);
                if (ppm < 16) { horseB.Quad(horses.Get(kit.HorseHead), bas.T(0, -0.5f), col, z); horseB.Quad(horses.Get($"hbody/{kit.Coat}"), bas, col, z); continue; }
                HorsePose(v, sd / 2.4f + H(seed, 5), t, seed, 1, 0, out var nod, out var tail, out var bob, out var graze, out var shake);
                horseB.Quad(horses.Get("util/soft"), Aff.At(x + 0.08f, y + 0.1f).R(face).S(0.9f, 2.25f), new Color32(0, 0, 0, (byte)(al * 0.35f)), new Vector4(0, 0, 1, 0));
                for (int i = 0; i < 4; i++) horseB.Quad(horses.Get((kit.Socks >> i & 1) != 0 ? $"hleg/{kit.Coat}/s" : $"hleg/{kit.Coat}"), bas.T(HLeg[i, 0], HLeg[i, 1] + legs[i]), white, z);
                horseB.Quad(horses.Get($"htail/{kit.Coat}"), bas.T(0, 0.84f).R(tail), white, z);
                horseB.Quad(horses.Get(kit.HorseHead), bas.T(0, -0.5f + nod), col, z);
                horseB.Quad(horses.Get($"hbody/{kit.Coat}"), bas, white, z);
                horseB.Quad(horses.Get(kit.HorseCover), bas, col, Mt(kit.CoverTint, z));   // попона и седло остаются
            }
        }
        void DrawArrows(float t, Func<float, float, float, bool> In, float ppm)
        {
            var px = men.Get("util/px"); var solid = new Vector4(0, 0, 1, 0);
            var shaft = new Color32(42, 31, 22, 255); var fletch = new Color32(232, 226, 210, 255); var shade = new Color32(20, 16, 10, 56);
            float thin = Mathf.Max(1, 0.9f / ppm / 0.035f);   // древко не тоньше ~1 px: вдали иначе стрел не видно
            if (ppm >= 2.5f)
                foreach (var ar in rec.Arrows)
                {
                    if (ar.T1 > t || ar.End > 2 && ar.End != 5 || !In(ar.X1, ar.Y1, 1)) continue;
                    if (ar.End == 5)
                    {
                        // в постройку (Г103): торчит из стены назад, к стрелку — настильная длинно, с крыши (круто сверху) коротко; оперение на конце
                        ArrowAt(ar, ar.T1 - 0.02f, out _, out _, out _, out var fa, out var fp);
                        float Lb = Mathf.Max(0.18f, 0.7f * Mathf.Cos(fp)), cx = ar.X1 - Mathf.Cos(fa) * Lb / 2, cy = ar.Y1 - Mathf.Sin(fa) * Lb / 2;
                        var mb = Aff.At(cx, cy).R(fa + Mathf.PI / 2);
                        deadTop.Quad(px, mb.S(0.4f * thin, Lb * 10), shaft, solid);
                        if (ppm >= 8) deadTop.Quad(px, Aff.At(ar.X1 - Mathf.Cos(fa) * Lb * 0.9f, ar.Y1 - Mathf.Sin(fa) * Lb * 0.9f).R(fa + Mathf.PI / 2).S(0.9f, 1.3f), fletch, solid);
                        continue;
                    }
                    if (Wet(ar.X1, ar.Y1)) continue;   // в воду, брод или ров — ушла под воду, не торчит
                    float ang = Mathf.Atan2(ar.Y1 - ar.Y0, ar.X1 - ar.X0), L = ar.End == 1 ? 0.3f : ar.End == 2 ? 0.7f : 0.4f;
                    float x = ar.X1, y = ar.Y1;
                    if (ar.End == 2) { int s = (int)(ar.T0 * 1000); x += (H(s, 1) - 0.5f) * 0.7f; y += (H(s, 2) - 0.5f) * 0.7f; ang += (H(s, 3) - 0.5f) * 2.5f; }
                    var m = Aff.At(x - Mathf.Cos(ang) * L / 2, y - Mathf.Sin(ang) * L / 2).R(ang + Mathf.PI / 2);
                    var old = shaft; old.a = (byte)Mathf.Lerp(255, 90, Mathf.Clamp01((t - ar.T1 - 5) / 20));   // старые стрелы бледнеют: поле не зарастает штрихами
                    deadTop.Quad(px, m.S(0.35f * thin, L * 10), old, solid);
                }
            foreach (var ar in rec.Arrows)
            {
                if (ar.T0 > t || ar.T1 <= t) continue;   // в живой записи стрелы идут не по порядку вылета
                if (!ArrowAt(ar, t, out var x, out var y, out var z, out var ang, out var pitch) || !In(x, y, 3)) continue;
                float L = 0.8f * Mathf.Max(0.25f, Mathf.Cos(pitch)) * (1 + Mathf.Max(0, z) * 0.012f);
                var m = Aff.At(x, y).R(ang + Mathf.PI / 2);
                float sx = -0.6f * z * 0.55f, sy = 0.8f * z * 0.55f;
                air.Quad(px, Aff.At(x + sx, y + sy).R(ang + Mathf.PI / 2).S(0.5f * thin, L * 10), shade, solid);
                air.Quad(px, m.S(0.45f * thin, L * 10), shaft, solid);
                if (ppm >= 8) air.Quad(px, m.T(0, L * 0.38f).S(0.9f, 1.4f), fletch, solid);
            }
        }

        // Полёт стрелы: конец известен — по краям из движка (высота — парабола с той же скоростью вверх, путь по земле —
        // с замедлением); ещё летит (живая запись, T1 = ∞) — бросок от вылета, пока движок не допишет конец (не дольше 10 с)
        public static bool ArrowAt(ArrowRec a, float t, out float x, out float y, out float z, out float ang, out float pitch)
        {
            if (float.IsInfinity(a.T1))
            {
                float tt = t - a.T0;
                x = a.X0 + a.VX * tt; y = a.Y0 + a.VY * tt; z = a.Z0 + a.VZ * tt - 4.905f * tt * tt;
                ang = Mathf.Atan2(a.VY, a.VX); pitch = Mathf.Atan2(a.VZ - 9.81f * tt, Mathf.Sqrt(a.VX * a.VX + a.VY * a.VY));
                return tt >= 0 && tt < 10 && z > -0.5f;
            }
            float tau = Mathf.Max(1e-3f, a.T1 - a.T0), u = Mathf.Clamp01((t - a.T0) / tau), dx = a.X1 - a.X0, dy = a.Y1 - a.Y0, D = Mathf.Sqrt(dx * dx + dy * dy), vh = Mathf.Sqrt(a.VX * a.VX + a.VY * a.VY);
            float kk = D > 0.01f ? Mathf.Clamp(vh * tau / D, 1, 2) : 1, s = kk * u + (1 - kk) * u * u, t2 = u * tau;
            float gz = 2 * (a.Z0 + a.VZ * tau - a.Z1) / (tau * tau);
            z = a.Z0 + a.VZ * t2 - 0.5f * gz * t2 * t2;
            float vz = a.VZ - gz * t2, vhh = D / tau * (kk + 2 * (1 - kk) * u);
            x = a.X0 + dx * s; y = a.Y0 + dy * s;
            ang = D > 0.01f ? Mathf.Atan2(dy, dx) : Mathf.Atan2(a.VY, a.VX); pitch = Mathf.Atan2(vz, vhh);
            return true;
        }
    }
}
