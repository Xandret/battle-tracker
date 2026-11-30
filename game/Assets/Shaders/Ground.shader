// ═══════════ Ground.shader — земля смотрелки: попиксельный проход полигона (В1), перенесённый на видеокарту ═══════════
// Клетки 5 м лежат в текстуре _Cells (R — вид земли, G — высота, B — высота, сглаженная 3 × 3), цвета видов — в _Pal
// (A — неровность края). Вид в точке — доля каждого вида среди четырёх ближних клеток плюс шум: край идёт по границе
// клеток, но живой. Сверху: пятна, сухая трава на лугу, лужи на болоте, тёмная кромка воды и светлая отмель, обводка
// построек, светотень холмов (свет справа сверху). «Бумага» — горизонтали, тетрадная клетка 10 м, зерно — по клавише
// F9 (глобальная _JPaper, FieldLook.cs), по умолчанию выключена (Г145). Вблизи — мелочи земли (кочки, штрихи травы,
// цветы, камешки), палитра игры темнее бумажной, кроны леса и кустов, тень леса; поверх — вытоптанность от прошедших отрядов (карта износа _JWear, FieldMarks.cs).
Shader "Journal/Ground"
{
    Properties
    {
        _Cells ("Клетки", 2D) = "black" {}
        _Pal ("Цвета видов", 2D) = "white" {}
        _Info ("колонок, рядов, клетка м, клетка 10 м вкл", Vector) = (1, 1, 5, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            ZWrite On
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            TEXTURE2D(_Cells);
            TEXTURE2D(_Pal);
            float4 _Info;
            float _JPaper;   // глобальная: 1 — «бумага» (горизонтали, клетка 10 м, зерно), 0 — чистое поле; ставит FieldLook

            TEXTURE2D(_JWear);       // глобальная: карта вытоптанности (R — износ 0…1), клетка ~1 м; ставит FieldMarks
            float4 _JWearInfo;       // глобальная: x, y — 1 / размер карты в метрах; z — 1: карта износа есть

            static const float NearPx = 0.12;       // м в пикселе: ближе этого (≈ 8 px на метр) проступают мелочи земли, к 0,06 — в полную силу
            static const float SpeckCellM = 0.4;    // шаг решётки цветов и камешков, м
            static const float SpeckShare = 0.03;   // доля узлов решётки с точкой: примерно одна на 5 м²
            static const float3 GrassGrade = float3(0.56, 0.65, 0.61);   // множитель цвета травяных видов: луг #9ca86c → #576d42, приглушённый зелёный
            static const float DryGame = 0.5;       // сила жёлтых проплешин сухой травы вне «бумаги» (на бумаге 1,4): иначе общий план уходит в жёлтое
            static const float WearBlurM = 0.7;     // радиус сглаживания карты износа, м: без него под строем видны полосы по рядам
            static const float3 SoilGrade = float3(0.88, 0.86, 0.82);    // дорога, песок, камень — чуть темнее и теплее
            static const float3 WaterGrade = float3(0.80, 0.88, 0.94);   // вода глубже по тону
            static const float CrownCellM = 5.5;    // шаг крон леса, м (крона 6–9 м в поперечнике)
            static const float BushCellM = 2.6;     // шаг кустов, м
            static const float BushShare = 0.45;    // доля узлов с кустом
            static const float CrownFarPx = 1.5;    // м в пикселе, с которых кроны уже не различить — лес ровный
            static const float2 SunPerM = float2(-0.3, 0.24);   // сдвиг тени на метр высоты, оси карты — как у построек (FortView.Sun)
            static const float ForestH = 10;        // высота леса для длины тени, м
            static const float ForestShade = 0.22;  // насколько темнее земля в полной тени леса
            static const float WearSeen = 0.10;     // износ, с которого след заметен (трава начинает желтеть); при 0,03 желтело всё поле, где хоть раз прошли
            static const float WearBare = 0.45;     // износ, с которого проступает голая земля

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 map : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 w = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(w);
                o.map = float2(w.x, -w.y);   // метры карты: y вниз, как у движка
                return o;
            }

            // ── шум: значения в узлах решётки, плавно между ними ──
            float H01(int x, int y, int s)
            {
                uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)s * 1442695041u;
                h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16;
                return h * (1.0 / 4294967296.0);
            }
            float VN(float2 p, int s)
            {
                int2 i = (int2)floor(p); float2 f = p - i, u = f * f * (3 - 2 * f);
                float a = H01(i.x, i.y, s), b = H01(i.x + 1, i.y, s), c = H01(i.x, i.y + 1, s), d = H01(i.x + 1, i.y + 1, s);
                return a + (b - a) * u.x + (c - a) * u.y + (a - b - c + d) * u.x * u.y;
            }

            float4 Cell(int x, int y)
            {
                x = clamp(x, 0, (int)_Info.x - 1); y = clamp(y, 0, (int)_Info.y - 1);
                return LOAD_TEXTURE2D(_Cells, int2(x, y));
            }
            int Kind(float4 c) { return (int)round(c.r * 255); }
            float3 PalCol(int k) { return LOAD_TEXTURE2D(_Pal, int2(k, 0)).rgb; }
            float Amp(int k) { return LOAD_TEXTURE2D(_Pal, int2(k, 0)).a * 0.5; }
            bool Wet(int k) { return k == 7 || k == 8 || k == 16; }
            bool Built(int k) { return k == 9 || (k >= 12 && k <= 15) || k == 18 || k == 20; }

            // вид земли в точке и запас до ближайшего другого вида; высота как есть и сглаженная
            int Classify(float2 m, out float margin, out float zs, out float zh)
            {
                float2 f = m / _Info.z - 0.5; int2 i = (int2)floor(f); float2 t = f - i;
                float4 c00 = Cell(i.x, i.y), c10 = Cell(i.x + 1, i.y), c01 = Cell(i.x, i.y + 1), c11 = Cell(i.x + 1, i.y + 1);
                float w00 = (1 - t.x) * (1 - t.y), w10 = t.x * (1 - t.y), w01 = (1 - t.x) * t.y, w11 = t.x * t.y;
                zs = (c00.g * w00 + c10.g * w10 + c01.g * w01 + c11.g * w11) * 255 / 16;
                zh = (c00.b * w00 + c10.b * w10 + c01.b * w01 + c11.b * w11) * 255 / 16;
                int k4[4] = { Kind(c00), Kind(c10), Kind(c01), Kind(c11) };
                float w4[4] = { w00, w10, w01, w11 };
                margin = 1;
                if (k4[0] == k4[1] && k4[0] == k4[2] && k4[0] == k4[3]) return k4[0];
                int best = k4[0]; float bs = -9, ss = -9;
                [unroll] for (int q = 0; q < 4; q++)
                {
                    int k = k4[q]; bool dup = false;
                    [unroll] for (int p = 0; p < q; p++) dup = dup || k4[p] == k;
                    if (dup) continue;
                    float s = 0;
                    [unroll] for (int r = 0; r < 4; r++) s += k4[r] == k ? w4[r] : 0;
                    float a = Amp(k);
                    if (a > 0) s += a * (1.2 * VN(m / 5.5 + float2(k * 7.3, -k * 3.1), k) + 0.8 * VN(m / 1.9 + float2(k * 5.1, 0), k + 40) - 1);
                    if (s > bs) { ss = bs; bs = s; best = k; } else if (s > ss) ss = s;
                }
                margin = bs - ss;
                return best;
            }
            int KindAt(float2 m) { float a, b, c; return Classify(m, a, b, c); }
            float ZsAt(float2 m) { float a, b, c; Classify(m, a, b, c); return b; }

            half4 frag(Varyings i) : SV_Target
            {
                float2 m = i.map;
                float px = max(max(abs(ddx(m.x)), abs(ddy(m.x))), 1e-4);   // метров в пикселе
                float margin, zs, zh;
                int k = Classify(m, margin, zs, zh);
                float3 col = PalCol(k);
                // пятна: крупные и мелкие перепады тона; на лугу — проплешины сухой травы; на болоте — лужи
                float f = 0.92 + 0.1 * VN(m / 17, 3) + (px < 0.5 ? 0.05 * VN(m / 4, 4) : 0.025);
                if (k == 1 || k == 5)
                {
                    float dry = VN(m / 48, 5);
                    if (dry > 0.58) { float a = (dry - 0.58) * (_JPaper > 0.5 ? 1.4 : DryGame); col += (float3(196, 184, 118) / 255 - col) * a * float3(1, 0.7, 0.6); }
                }
                else if (k == 10 && VN(m / 3.2, 8) > 0.6) col = float3(92, 118, 112) / 255;
                // палитра игры (Г145): земля темнее и зеленее бумажной — отряды на ней ярче; «бумага» (F9) — прежние светлые тона
                bool grass = k == 1 || k == 5 || k == 6 || k == 10;         // растёт трава: поле, кустарник, лес, болото
                if (_JPaper < 0.5)
                {
                    col *= grass ? GrassGrade : Wet(k) ? WaterGrade : SoilGrade;
                    f += 0.08 * (VN(m / 70, 6) - 0.5);                     // крупные мягкие пятна тона, как облачная тень
                    // лес и кустарник сверху: кроны кругами — у каждой свой тон, светлый бок к свету, тёмный зазор между соседними
                    if (k == 6 || k == 5)
                    {
                        float cs = k == 6 ? CrownCellM : BushCellM;
                        float2 gq = m / cs, gi = floor(gq); float d1 = 9, d2 = 9, tone = 0; float2 best = 0;
                        [unroll] for (int oy = -1; oy <= 1; oy++)
                        [unroll] for (int ox = -1; ox <= 1; ox++)
                        {
                            int cx = (int)gi.x + ox, cy = (int)gi.y + oy;
                            float2 cc = float2(cx, cy) + 0.15 + 0.7 * float2(H01(cx, cy, 31), H01(cx, cy, 32));
                            float rr = 0.55 + 0.3 * H01(cx, cy, 33);                 // радиус кроны в долях клетки
                            if (k == 5 && H01(cx, cy, 34) > BushShare) continue;      // кусты стоят редко
                            float dd = length(gq - cc) / rr;
                            if (dd < d1) { d2 = d1; d1 = dd; tone = H01(cx, cy, 35); best = (gq - cc) / rr; }
                            else if (dd < d2) d2 = dd;
                        }
                        if (d1 < 1 || k == 6)
                        {
                            float litK = dot(best, float2(0.7, -0.7));                // свет справа сверху (y карты вниз)
                            float cf = 0.86 + 0.2 * tone + 0.13 * clamp(litK, -1, 1);
                            cf *= lerp(1, 0.72, smoothstep(0.82, 1.0, d1) * (k == 6 ? 1 : 0.8));   // тёмный край кроны
                            if (k == 6) cf *= lerp(0.7, 1, saturate((d2 - d1) * 3));                // зазор между кронами
                            float farK = saturate(px / CrownFarPx);                   // издали кроны сливаются в ровный лес
                            f *= lerp(cf, 0.92, farK);
                        }
                    }
                    // тень леса на земле рядом: сторона, противоположная свету; две пробы — тень к краю светлеет
                    else if (!Built(k))
                    {
                        float sh = (KindAt(m - SunPerM * ForestH) == 6 ? 0.5 : 0) + (KindAt(m - SunPerM * ForestH * 0.5) == 6 ? 0.5 : 0);
                        f *= 1 - ForestShade * sh;
                    }
                }
                bool soil = !Wet(k) && !Built(k) && k != 9;                 // не вода, не постройка, не мост
                // земля вблизи (Г145): чем ближе камера, тем больше мелочей — кочки, штрихи травы, редкие цветы и камешки
                float nearK = soil ? saturate((NearPx - px) / (NearPx * 0.5)) : 0;
                if (nearK > 0)
                {
                    float clump = VN(m / 0.9, 11) - 0.5, fine = VN(m / 0.22, 12) - 0.5;
                    f += nearK * (0.06 * clump + (grass ? 0.045 : 0.035) * fine);
                    if (grass)
                    {
                        // мелкая рябь травы — ровная во все стороны (вытянутый шум читался как смаз движения по кадру); кочки — чуть темнее
                        f += nearK * 0.05 * (VN(m / 0.09, 13) - 0.5);
                        col = lerp(col, col * float3(0.94, 1.0, 0.9), nearK * saturate(clump * 2));
                    }
                    // редкие точки по решётке SpeckCellM: на траве — белые и жёлтые цветы и тёмные кустики, на голой земле — камешки
                    float2 gc = floor(m / SpeckCellM); int gx = (int)gc.x, gy = (int)gc.y;
                    float hs = H01(gx, gy, 14);
                    if (hs < SpeckShare)
                    {
                        float2 sc = (gc + 0.2 + 0.6 * float2(H01(gx, gy, 15), H01(gx, gy, 16))) * SpeckCellM;
                        float sr = 0.035 + 0.03 * frac(hs * 331.0);                       // радиус точки 3,5–6,5 см
                        float sa = saturate((sr - length(m - sc)) / max(px, 1e-3)) * nearK;
                        float u3 = hs / SpeckShare;
                        float3 dc = grass ? (u3 < 0.3 ? float3(236, 230, 196) / 255 : u3 < 0.5 ? float3(226, 196, 84) / 255 : col * 0.72)
                                          : col * (u3 < 0.5 ? 0.74 : 1.16);
                        col = lerp(col, dc, sa);
                    }
                }
                // вытоптанность (Г145, FieldMarks.cs): где прошли и стояли отряды — трава примята и желтее, где дрались
                // и топтали долго — голая земля. Край следа рвёт шум, чтобы не было видно клеток карты износа.
                // Дорога, скалы и мостовая не меняются — на них нечему мяться
                if (_JWearInfo.z > 0.5 && soil && k != 2 && k != 11 && k != 19)
                {
                    float2 wu = m * _JWearInfo.xy, wo = WearBlurM * _JWearInfo.xy;
                    float wr = 0.25 * (SAMPLE_TEXTURE2D_LOD(_JWear, sampler_LinearClamp, wu + wo, 0).r + SAMPLE_TEXTURE2D_LOD(_JWear, sampler_LinearClamp, wu - wo, 0).r
                        + SAMPLE_TEXTURE2D_LOD(_JWear, sampler_LinearClamp, wu + float2(wo.x, -wo.y), 0).r + SAMPLE_TEXTURE2D_LOD(_JWear, sampler_LinearClamp, wu + float2(-wo.x, wo.y), 0).r);
                    if (wr > 0.004)
                    {
                        wr = saturate(wr * (0.7 + 0.6 * VN(m / 1.7, 21)) + (VN(m / 0.45, 22) - 0.5) * 0.25 * wr);
                        float3 flatC = k == 4 ? float3(206, 204, 198) / 255 : grass ? float3(126, 130, 82) / 255 : col * 0.9;   // снег сереет, трава желтеет, песок темнеет
                        float3 dirtC = k == 4 ? float3(150, 134, 112) / 255 : float3(112, 96, 68) / 255;                        // слякоть и голая земля
                        col = lerp(col, flatC, smoothstep(WearSeen, 0.5, wr) * 0.55);
                        col = lerp(col, dirtC, smoothstep(WearBare, 0.9, wr) * 0.78);
                    }
                }
                // соседи на толщину кромки: вода — тёмная кромка, суша рядом — сырая полоса; постройки — обводка
                float E = max(0.3, px * 1.2);
                int n1 = KindAt(m + float2(-E, 0)), n2 = KindAt(m + float2(E, 0)), n3 = KindAt(m + float2(0, -E)), n4 = KindAt(m + float2(0, E));
                bool edge = n1 != k || n2 != k || n3 != k || n4 != k;
                if (Wet(k))
                {
                    if (margin < 0.5) f *= 1.13 - 0.26 * margin;   // у берега вода светлее
                    if (!Wet(n1) || !Wet(n2) || !Wet(n3) || !Wet(n4)) { col = float3(60, 72, 62) / 255; f = 1; }
                }
                else if (Wet(n1) || Wet(n2) || Wet(n3) || Wet(n4)) f *= 0.84;
                if (Built(k) && edge) { col = float3(43, 38, 33) / 255; f = 1; }
                else if ((k == 2 || k == 19) && edge) f *= k == 2 ? 0.9 : 0.8;
                // светотень (свет справа сверху) и общий подъём тона с высотой
                float g = max(px, 0.6), a0, b0, c0;
                Classify(m + float2(g, 0), a0, b0, c0); float zr = c0;
                Classify(m - float2(g, 0), a0, b0, c0); float zl = c0;
                Classify(m + float2(0, g), a0, b0, c0); float zd = c0;
                Classify(m - float2(0, g), a0, b0, c0); float zu = c0;
                float gx = (zr - zl) / (2 * g), gy = (zd - zu) / (2 * g);
                f *= 1 + clamp((-gx * 0.7 + gy * 0.7) * 0.9, -0.22, 0.22) + zh * 0.02;
                col *= f;
                // «бумага» (Г145): горизонтали, тетрадная клетка 10 м и зерно — только по клавише (F9, FieldLook); по умолчанию
                // чистое поле. Выключено — шесть выборок клеток на пиксель не делаются вовсе
                if (_JPaper > 0.5)
                {
                    // горизонтали — граница уровней высоты
                    float zd2 = max(px, 0.15);
                    if (round(ZsAt(m + float2(zd2, 0))) != round(zs) || round(ZsAt(m + float2(0, zd2))) != round(zs)) col = col * 0.55 + float3(43, 31, 16) / 255;
                    // тетрадная клетка 10 м
                    if (_Info.w > 0.5 && 10 / px >= 8)
                    {
                        float2 d = abs(frac(m / 10 + 0.5) - 0.5) * 10;
                        if (min(d.x, d.y) < px * 0.5) col *= 0.95;
                    }
                    // зерно бумаги: редкие тёмные и светлые точки
                    float2 gp = floor(m / max(px, 0.04));
                    float h = H01((int)gp.x, (int)gp.y, 77);
                    if (h < 0.035) col *= 0.82; else if (h > 0.985) col = lerp(col, float3(1, 0.98, 0.92), 0.25);
                }
                // цвета и вся арифметика — в sRGB, как в полигоне; проект в линейном пространстве — переводим на выходе
                #if !defined(UNITY_COLORSPACE_GAMMA)
                col = SRGBToLinear(saturate(col));
                #endif
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
