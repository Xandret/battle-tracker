// ═══════════ FieldMarks.cs — следы боя на поле (Г145): вытоптанная трава, пыль, обломки ═══════════
// Смотрит запись боя у смотрелки (BattleViewer.Rec, T) и ничего в ней не меняет. Три следа:
// 1. Вытоптанность — карта по клеткам ~1 м (текстура _JWear, её читает шейдер земли Ground): где шли, стояли и дрались,
//    трава примята, при сильном износе — голая земля. Копится по кадрам записи от начала боя до показанного мига;
//    при перемотке назад пересчитывается заново (порциями, чтобы кадр не вставал).
// 2. Обломки — куски древков и щитов там, где шла рукопашная; появляются по ходу схватки и остаются лежать.
//    Тела, кровь, брошенное оружие бегущих и щепки копья при сшибке рисует MenView — здесь их нет.
// 3. Пыль — клубы из-под ног бегущих и копыт скачущих; живёт секунды, считается от показанного мига (без памяти).
// Туман войны: следы и пыль оставляют только те отряды, кого видит сторона-зритель (BattleViewer.ViewSide).
// Слои: земля 0, обломки 1 (вместе с тенями построек; стены 2 и башни 3 их закрывают), (кровь 4, павшие 5–6), пыль 7,
// (туман 8, кони 9, бойцы 10).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Journal.Viewer
{
    public sealed class FieldMarks : MonoBehaviour
    {
        // ── вытоптанность ──
        const float WearCellM = 1f;          // клетка карты износа, м: примерно место одного бойца в строю
        const int WearMaxTex = 2048;         // наибольшая сторона текстуры износа; карта больше — клетка крупнее
        const float StandPerSec = 0.0004f;   // износ от стоящего бойца в секунду: за 5 минут пеший строй едва заметен, конный примят на треть
                                             // (было 0,0023: конница за две минуты стояния выбивала землю полосами по рядам)
        const float MovePerM = 0.02f;        // износ за метр пути бойца: колонна в 10 рядов оставляет едва видимый след, в 40 — тропу
        const float FightPerSec = 0.015f;    // добавка дерущемуся в секунду: минута рукопашной — земля под схваткой наполовину выбита
        const float HorseK = 3f;             // конь топчет втрое сильнее пешего
        const float JumpM = 3f;              // сдвиг бойца за кадр записи больше этого — не шаг, а перестановка: износа не даёт
        const float WallZ = 1f;              // боец выше этого над землёй (на стене, башне) землю не топчет
        const int StampsPerUpdate = 300000;  // сколько бойцов-кадров обсчитать за кадр экрана обычно (~1 мс)
        const int StampsCatchUp = 1500000;   // и когда отстали больше чем на CatchUpFrames (после перемотки): догоняем быстрее
        const int CatchUpFrames = 10;
        const float UploadEverySec = 0.1f;   // текстуру износа на видеокарту — не чаще 10 раз в секунду
        // ── обломки ──
        const float DebrisPerFightSec = 0.0025f;  // вероятность обломка от одного дерущегося в секунду: 2 тыс. в схватке за минуту — ~300 штук
        const int DebrisMax = 6000;               // больше не копим
        const float DebrisFromPpm = 2.25f;        // px на метр, с которого обломки рисуются (как бойцы у смотрелки: 0,75 × 3)
        // ── пыль ──
        const float DustLifeSec = 1.4f;      // клуб живёт столько
        const float DustFromPpm = 4f;        // px на метр, с которого пыль рисуется: дальше её не разглядеть
        const int DustMax = 6000;            // не больше клубов в кадре
        const float DustFootMps = 1.2f;      // пеший пылит, когда идёт быстрее этого (бег), м/с
        const float DustHorseMps = 3f;       // конный — быстрее этого (рысь и галоп)
        const int DustFootEvery = 12;        // пеший даёт клуб раз в столько кадров записи (2,4 с)
        const int DustHorseEvery = 4;        // конь — раз в столько (0,8 с)

        static readonly int WearId = Shader.PropertyToID("_JWear"), WearInfoId = Shader.PropertyToID("_JWearInfo");

        BattleViewer viewer; float nextFind;
        Recording rec; int rewinds, side;
        float[] acc; byte[] px; Texture2D tex; int w, h; float cell;
        int done;                // износ и обломки учтены по кадр done включительно
        bool dirty; float nextUpload;

        struct Debris { public float X, Y, Ang, Len, Wid; public int Kind; public float Seed; public Color32 Col; }
        readonly List<Debris> debris = new List<Debris>(); bool debrisDirty;

        Mesh debrisMesh, dustMesh; MeshRenderer debrisR;
        readonly List<Vector3> V = new List<Vector3>(); readonly List<Color32> C = new List<Color32>();
        readonly List<Vector2> U = new List<Vector2>(); readonly List<Vector4> P = new List<Vector4>(); readonly List<int> I = new List<int>();

        void Awake()
        {
            Shader.SetGlobalVector(WearInfoId, Vector4.zero);
            var sh = Shader.Find("Journal/FieldMarks");
            if (sh == null) { enabled = false; return; }
            var mat = new Material(sh);
            debrisMesh = Layer("Обломки", mat, 1, out debrisR);
            dustMesh = Layer("Пыль", mat, 7, out _);
        }
        Mesh Layer(string name, Material mat, int order, out MeshRenderer r)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.sortingOrder = order;
            return mesh;
        }

        static uint Hash(int a, int b, int c)
        {
            unchecked
            {
                uint x = (uint)a * 374761393u + (uint)b * 668265263u + (uint)c * 1442695041u;
                x = (x ^ (x >> 13)) * 1274126177u; return x ^ (x >> 16);
            }
        }
        static float H01(int a, int b, int c) => Hash(a, b, c) * (1f / 4294967296f);

        void LateUpdate()
        {
            if (viewer == null)
            {
                if (Time.unscaledTime < nextFind) return;
                nextFind = Time.unscaledTime + 0.5f;
                viewer = FindAnyObjectByType<BattleViewer>();
                if (viewer == null) { Off(); return; }
            }
            var r = viewer.Rec; var cam = Camera.main;
            if (r == null || cam == null || r.Map == null) { Off(); return; }
            // запись может дописываться в другом потоке (ход игры) — читаем под её замком, как смотрелка
            lock (r)
            {
                if (r != rec || r.Rewinds != rewinds || BattleViewer.ViewSide != side) Reset(r);
                int f0 = Math.Min((int)Math.Floor(viewer.T / r.Dt + 1e-6), r.Men.Count - 1);
                if (f0 < done) Restart();   // перемотали назад — копим заново от начала
                Advance(f0);
                float ppm = Screen.height / (2 * cam.orthographicSize);
                BuildDust(cam, ppm, (float)viewer.T, f0);
                debrisR.enabled = ppm >= DebrisFromPpm;
            }
            if (dirty && Time.unscaledTime >= nextUpload)
            {
                tex.SetPixelData(px, 0); tex.Apply(false, false);
                dirty = false; nextUpload = Time.unscaledTime + UploadEverySec;
            }
            if (debrisDirty) { BuildDebris(); debrisDirty = false; }
        }

        void Off()
        {
            if (rec == null) return;
            rec = null; Shader.SetGlobalVector(WearInfoId, Vector4.zero);
            debrisMesh.Clear(); dustMesh.Clear(); debris.Clear();
        }

        void Reset(Recording r)
        {
            rec = r; rewinds = r.Rewinds; side = BattleViewer.ViewSide;
            float wm = (float)r.W, hm = (float)r.H;
            cell = Mathf.Max(WearCellM, Mathf.Max(wm, hm) / WearMaxTex);
            int nw = Mathf.Max(1, Mathf.CeilToInt(wm / cell)), nh = Mathf.Max(1, Mathf.CeilToInt(hm / cell));
            if (tex == null || nw != w || nh != h)
            {
                if (tex != null) Destroy(tex);
                w = nw; h = nh; acc = new float[w * h]; px = new byte[w * h];
                tex = new Texture2D(w, h, TextureFormat.R8, false, true) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            }
            Shader.SetGlobalTexture(WearId, tex);
            Shader.SetGlobalVector(WearInfoId, new Vector4(1f / (w * cell), 1f / (h * cell), 1, 0));
            Restart();
        }
        void Restart()
        {
            Array.Clear(acc, 0, acc.Length); Array.Clear(px, 0, px.Length);
            done = 0; dirty = true; nextUpload = 0;
            debris.Clear(); debrisDirty = true;
        }

        // ── износ и обломки: кадры записи done+1 … f0, не больше бюджета за раз ──
        void Advance(int f0)
        {
            int budget = f0 - done > CatchUpFrames ? StampsCatchUp : StampsPerUpdate;
            float dt = (float)rec.Dt;
            while (done < f0 && budget > 0)
            {
                int f = done + 1;
                var A = rec.Men[f - 1]; var B = rec.Men[f];
                int nu = Math.Min(Math.Min(A.Length, B.Length), rec.Units.Count);
                for (int u = 0; u < nu; u++)
                {
                    var a = A[u]; var b = B[u];
                    if (a == null || b == null || a.Xyh == null || b.Xyh == null || !rec.Visible(u, f, side)) continue;
                    float k = rec.Units[u].Type == "cavalry" ? HorseK : 1;
                    var xa = a.Xyh; var xb = b.Xyh; int n = Math.Min(xa.Length, xb.Length) / 3;
                    budget -= n;
                    for (int id = 1; id < n; id++)
                    {
                        float x = xb[3 * id]; if (float.IsNaN(x)) continue;
                        if (b.Z != null && id < b.Z.Length && b.Z[id] > WallZ) continue;
                        float y = xb[3 * id + 1], add = StandPerSec * dt, x0 = xa[3 * id];
                        if (!float.IsNaN(x0))
                        {
                            float dx = x - x0, dy = y - xa[3 * id + 1], d = Mathf.Sqrt(dx * dx + dy * dy);
                            if (d < JumpM) add += MovePerM * d;
                        }
                        Stamp(x, y, add * k);
                    }
                    if (b.Eng == null) continue;
                    foreach (int id in b.Eng)
                    {
                        if (id <= 0 || id >= n) continue;
                        float x = xb[3 * id]; if (float.IsNaN(x)) continue;
                        float y = xb[3 * id + 1];
                        Stamp(x, y, FightPerSec * dt * k);
                        if (debris.Count < DebrisMax && H01(u * 8191 + id, f, 11) < DebrisPerFightSec * dt) AddDebris(x, y, u * 8191 + id, f);
                    }
                }
                done = f;
            }
        }
        void Stamp(float x, float y, float add)
        {
            // след делится между четырьмя ближними клетками по близости — без ступенек и полос по рядам строя
            float fx = x / cell - 0.5f, fy = y / cell - 0.5f;
            int ix = Mathf.FloorToInt(fx), iy = Mathf.FloorToInt(fy);
            if (ix < 0 || iy < 0 || ix >= w - 1 || iy >= h - 1) return;
            float tx = fx - ix, ty = fy - iy; int i = iy * w + ix;
            Cell(i, add * (1 - tx) * (1 - ty)); Cell(i + 1, add * tx * (1 - ty));
            Cell(i + w, add * (1 - tx) * ty); Cell(i + w + 1, add * tx * ty);
            dirty = true;
        }
        void Cell(int i, float add)
        {
            float v = acc[i] + add; acc[i] = v;
            px[i] = (byte)(255f * (1f - Mathf.Exp(-v)));   // износ 0…1: растёт быстро, к голой земле — всё медленнее
        }

        // обломок рядом с дерущимся: чаще щепка или кусок древка, реже — кусок щита; цвета — дерево разных тонов
        static readonly Color32[] Wood = { new Color32(122, 88, 54, 255), new Color32(140, 104, 66, 255), new Color32(104, 76, 50, 255), new Color32(156, 122, 82, 255) };
        void AddDebris(float x, float y, int man, int f)
        {
            float h1 = H01(man, f, 21), h2 = H01(man, f, 22), h3 = H01(man, f, 23), h4 = H01(man, f, 24);
            var d = new Debris
            {
                X = x + (h1 - 0.5f) * 1.6f, Y = y + (h2 - 0.5f) * 1.6f, Ang = h3 * Mathf.PI * 2, Seed = h4,
                Col = Wood[(int)(h1 * 997) % Wood.Length],
            };
            if (h4 < 0.45f) { d.Kind = 1; d.Len = 0.1f + 0.1f * h2; d.Wid = 0.025f; }            // щепка 20–40 см
            else if (h4 < 0.8f) { d.Kind = 1; d.Len = 0.3f + 0.35f * h2; d.Wid = 0.035f; }        // кусок древка 0,6–1,3 м, толщиной 7 см
            else { d.Kind = 2; d.Len = d.Wid = 0.28f + 0.1f * h2; }                               // кусок щита: круг 55–75 см, часть отломана
            debris.Add(d); debrisDirty = true;
        }

        // четырёхугольник: середина (x, y) в метрах карты, поворот, полудлина и полуширина
        void Quad(float x, float y, float ang, float hl, float hw, Color32 col, Vector4 prm)
        {
            float co = Mathf.Cos(ang), s = Mathf.Sin(ang);
            int b = V.Count;
            for (int k = 0; k < 4; k++)
            {
                float u = k == 0 || k == 3 ? -1 : 1, v = k < 2 ? -1 : 1;
                float lx = u * hl, ly = v * hw;
                V.Add(new Vector3(x + lx * co - ly * s, -(y + lx * s + ly * co), 0));   // мир Unity: X = x, Y = −y
                U.Add(new Vector2(u, v)); C.Add(col); P.Add(prm);
            }
            I.Add(b); I.Add(b + 1); I.Add(b + 2); I.Add(b); I.Add(b + 2); I.Add(b + 3);
        }
        void Flush(Mesh mesh)
        {
            mesh.Clear();
            mesh.SetVertices(V); mesh.SetColors(C); mesh.SetUVs(0, U); mesh.SetUVs(1, P); mesh.SetTriangles(I, 0);
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(1e6f, 1e6f, 10));
            V.Clear(); C.Clear(); U.Clear(); P.Clear(); I.Clear();
        }
        void BuildDebris()
        {
            foreach (var d in debris)
                Quad(d.X, d.Y, d.Ang, d.Len, d.Wid, d.Col, new Vector4(d.Kind, d.Seed, d.Kind == 1 ? 0.4f * d.Wid / d.Len : 0, 0));
            Flush(debrisMesh);
        }

        // ── пыль: клубы от тех, кто быстро шёл в последние DustLifeSec, по кадрам записи; без памяти — верно и при перемотке ──
        // цвет и плотность — по земле под ногами: дорога и песок пылят сильно, трава слабо, вода, болото и камень — нет
        static void DustOf(int kind, out Color32 col, out float alpha)
        {
            switch (kind)
            {
                case 2: case 3: case 17: col = new Color32(206, 186, 140, 255); alpha = 0.30f; break;   // дорога, песок, вал
                case 4: col = new Color32(240, 243, 246, 255); alpha = 0.26f; break;                    // снег — снежная пыль
                case 7: case 8: case 10: case 16: case 11: case 19: col = default; alpha = 0; break;    // вода, брод, болото, ров, скалы, мостовая
                default: col = new Color32(168, 152, 108, 255); alpha = 0.13f; break;                   // трава, кустарник, лес
            }
        }
        void BuildDust(Camera cam, float ppm, float t, int f0)
        {
            if (ppm < DustFromPpm || f0 < 1) { if (dustMesh.vertexCount > 0) dustMesh.Clear(); return; }
            var cp = cam.transform.position; float vh = cam.orthographicSize + 3, vw = cam.orthographicSize * cam.aspect + 3;
            float x0 = cp.x - vw, x1 = cp.x + vw, y0 = -cp.y - vh, y1 = -cp.y + vh;
            float dt = (float)rec.Dt; int life = Mathf.CeilToInt(DustLifeSec / dt), count = 0;
            var map = rec.Map; float mc = (float)(rec.W / map.W);
            for (int g = Math.Max(1, f0 - life + 1); g <= f0 && count < DustMax; g++)
            {
                float age = t - g * dt; if (age < 0 || age >= DustLifeSec) continue;
                float q = age / DustLifeSec;
                var A = rec.Men[g - 1]; var B = rec.Men[g]; var F = rec.Frames[Math.Min(g, rec.Frames.Count - 1)];
                int nu = Math.Min(Math.Min(A.Length, B.Length), Math.Min(rec.Units.Count, F.Length));
                for (int u = 0; u < nu && count < DustMax; u++)
                {
                    var a = A[u]; var b = B[u]; var info = rec.Units[u];
                    if (a == null || b == null || a.Xyh == null || b.Xyh == null || !rec.Visible(u, g, side)) continue;
                    // отряд целиком мимо кадра — пропускаем (с запасом на растянутый строй)
                    float ur = (float)Math.Max(info.Front, info.Depth) + 30, ux = F[u][0], uy = F[u][1];
                    if (ux + ur < x0 || ux - ur > x1 || uy + ur < y0 || uy - ur > y1) continue;
                    bool horse = info.Type == "cavalry";
                    int every = horse ? DustHorseEvery : DustFootEvery; float minV = (horse ? DustHorseMps : DustFootMps) * dt;
                    var xa = a.Xyh; var xb = b.Xyh; int n = Math.Min(xa.Length, xb.Length) / 3;
                    // боец id пылит в кадре g, когда (id + g) кратно every: у каждого свой черёд, перебираем сразу нужных
                    int first = every - g % every;
                    for (int id = first; id < n && count < DustMax; id += every)
                    {
                        float x = xb[3 * id], xp = xa[3 * id]; if (float.IsNaN(x) || float.IsNaN(xp)) continue;
                        float y = xb[3 * id + 1];
                        if (x < x0 || x > x1 || y < y0 || y > y1) continue;
                        float dx = x - xp, dy = y - xa[3 * id + 1], d = Mathf.Sqrt(dx * dx + dy * dy);
                        if (d < minV || d > JumpM) continue;
                        int cx = Mathf.Clamp((int)(x / mc), 0, map.W - 1), cy = Mathf.Clamp((int)(y / mc), 0, map.H - 1);
                        DustOf(map.T[cy * map.W + cx], out var col, out float alpha);
                        if (alpha <= 0) continue;
                        float s1 = H01(u * 8191 + id, g, 31), s2 = H01(u * 8191 + id, g, 32);
                        // клуб остаётся позади бойца, растёт от 0,35 до ~1 м (у коня в полтора раза больше) и тает
                        float rad = (0.35f + 0.65f * q) * (horse ? 1.5f : 1f) * (0.8f + 0.4f * s1);
                        col.a = (byte)(255 * alpha * (1 - q) * (1 - q) * Mathf.Min(1, q * 8));
                        Quad(x - dx * 0.6f + (s1 - 0.5f) * 0.5f, y - dy * 0.6f + (s2 - 0.5f) * 0.5f, s2 * 6.28f, rad, rad, col, new Vector4(0, s1, 0, 0));
                        count++;
                    }
                }
            }
            Flush(dustMesh);
        }
    }
}
