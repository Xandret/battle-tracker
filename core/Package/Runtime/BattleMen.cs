// ═══════════ BattleMen.cs — рукопашная по бойцам (Б2: Г83, Г91) — ЧЕРНОВИК ДО ГМа ═══════════
// При Rules.Move.MenBodies касание и павшие — по бойцам; сколько выбыло — по-прежнему стол (Strike: окна ударов, Г88).
// Касание (раз в ContactEverySec): боец касается врага, если зазор между их телами не больше Men.ReachM; пикинёр
// достаёт из Men.PikeRanks шеренг вперёд. Колонна бьётся, если касается хоть один её боец (Г27, Г85); фронт, фланг и тыл —
// по тому, сколько её касающихся бойцов стоит перед строем врага, сбоку и сзади (Г83).
// Удары (каждый шаг): касающийся держится за своего противника — ближнего в досягаемости, пока тот жив и рядом, — и бьёт
// в своём ритме. У врага есть неотданные потери (стол уже снял людей, а бойцы ещё стоят) — ударенный падает; нет — удар
// принят на щит, ударенный отшатывается. Ударов не хватило (натиск, всплеск потерь) — в раскладке падают те, кого бьют,
// потом касающиеся, потом ближние к врагу. Бегущий не бьёт (Г70), но его бьют.
using System;
using System.Collections.Generic;
using System.Linq;

namespace BattleCore
{
    public sealed partial class Battle
    {
        bool MenMode => R.Move.MenBodies;
        // Счёт ударов с начала боя: замахов, попаданий (ударенный пал), принятых на щит; павших в раскладке без удара
        // (ударов не хватило)
        public sealed class MenMeleeStats { public int Swings, Hits, Parries, Fallback, ShieldKnocks, ShieldOpenHits, TipBeats; }   // ShieldKnocks — сбито щитов, ShieldOpenHits — ударов в окно сбитого щита (Д8)
        public MenMeleeStats MenMelee = new MenMeleeStats();
        // кто кого бьёт — заново на каждом касании; бьют только отряды в строю
        readonly List<(Mover am, Man a, Mover dm)> strikers = new List<(Mover am, Man a, Mover dm)>();
        // касающиеся бойцы x у врага y, по фигуркам x: сколько стоят перед строем врага, сбоку, сзади
        readonly Dictionary<(Mover x, Mover y), (int front, int flank, int rear)[]> menSec = new Dictionary<(Mover x, Mover y), (int front, int flank, int rear)[]>();
        // тела бойцов отряда: радиус, полудлина (конь), глубина шеренги, пики — для досягаемости удара
        readonly Dictionary<Mover, (double rad, double half, double rankD, bool pike)> bodyOf = new Dictionary<Mover, (double rad, double half, double rankD, bool pike)>();

        // сетка бойцов на касание: голова клетки — словарь (поле большое, бойцов мало), «следующий» — массив
        readonly Dictionary<long, int> mgHead = new Dictionary<long, int>();
        Man[] mgMan = new Man[0]; int[] mgNext = new int[0], mgMover = new int[0], mgFig = new int[0];
        double[] mgUx = new double[0], mgUy = new double[0];   // курс бойца — куда смотрит пика
        double[] mgAx = new double[0], mgAy = new double[0];   // ось капсулы тела — вдоль колонны (бегущего — по курсу), как у толкотни (Г87)
        static long CellKey(int cx, int cy) => ((long)cx << 32) ^ (uint)cy;

        // Г90: натиск готов — кони с разбега пешему врагу не уступают. Те же условия, что у натиска стола (Г29, К29): приказ
        // «натиск», конница, натиск в этом ходу не тратился, разбег ≥ 50 м по чистому, под целью местность с натиском, не пики во
        // фронт. Идёт окно всплеска — готов до его конца; сцепились без натиска — нет
        bool ChargeReadyOf(Mover m)
        {
            if (!Alive(m) || m.Fleeing || m.Order == null || !m.Order.Charge || m.Order.Kind != OrderKind.Attack || !Units.IsCav(m.P.U)) return false;
            foreach (var f in Fights)
                if (!f.Over && (f.A == m || f.B == m))
                {
                    foreach (var w in f.Wins) if (w.Charge && w.Att == m && !w.Closed) return true;
                    if (f.Other(m).P.U.Id == m.Order.TargetId) return false;
                }
            if (chargesLeft.TryGetValue(m, out var left) && left <= 0) return false;
            if (BattleMap.RunUpBlock(m.P.U, R) != null) return false;
            var t = ById(m.Order.TargetId);
            if (t == null || !OnField(t)) return false;
            var g = GroundOf(t.P.X, t.P.Y);
            if (g != null && g.NoCharge) return false;
            if (Units.IsPike(t.P.U) && Math.Abs(MoveSim.AngleDiff(t.P.Facing, MoveSim.HeadingOf(m.P.X - t.P.X, m.P.Y - t.P.Y))) <= R.Sectors.FrontMax) return false;
            return true;
        }

        // Г105 (Алекс 10.10.2026: «ворота должны быть физичным объектом, который можно выбить»): бойцы врага у закрытых ворот без
        // противника рубят их в своём ритме ударов (SwingAt — для рисунка); прочность — участка укреплений (Fortify, Siege.Hp:
        // деревянные 40, окованные 80), GateHitPerSwing за удар на человека; обнулилась — пролом: клетки ворот становятся проломом,
        // проходимым всем, идущим приказ заново. Своих ворот хозяин не рубит; конница не рубит
        readonly List<(double gap, Mover m, Man a)> gateMen = new List<(double gap, Mover m, Man a)>();
        void GateStrikes(double t, double dt)
        {
            var map = Geo?.Map; if (map == null) return;
            byte gate = Terrain.Id("gate");
            if (!Terrain.HasAny(map, gate, gate)) return;
            Fortify.EnsureSections(map, R);
            if (map.S == null) return;
            var MR = R.Men; double per = R.Garrison.GateHitPerSwing; int W = map.W;
            Dictionary<int, double> dmg = null;
            for (int c = 0; c < map.T.Length; c++)
            {
                if (map.T[c] != gate || openGates.Contains(c) || map.S[c] == 0) continue;
                double gx0 = (c % W) * Terrain.CellM, gy0 = (c / W) * Terrain.CellM, gx1 = gx0 + Terrain.CellM, gy1 = gy0 + Terrain.CellM;
                gateMen.Clear();
                foreach (var m in Movers)
                {
                    if (IsOwner(m.P.U) || !Alive(m) || m.Fleeing || m.Order == null || BattleMap.IsHorse(m.P.U)) continue;
                    if (JsMath.Hypot(m.P.X - gx0 - Terrain.CellM / 2, m.P.Y - gy0 - Terrain.CellM / 2) > JsMath.Hypot(m.P.Fp.Front, m.P.Fp.Depth) / 2 + 10) continue;
                    var f = R.Map.Formation.TryGetValue(m.P.U.Type, out var ff) ? ff : R.Map.Formation["infantry"];
                    double rad = MR.BodyShare * Math.Min(f.PerMan, f.RankDepth);
                    foreach (var a in m.Men)
                    {
                        if (!a.Alive || a.Foe != null || a.DownLeft > 0) continue;
                        double ex = Math.Max(gx0 - a.X, Math.Max(0, a.X - gx1)), ey = Math.Max(gy0 - a.Y, Math.Max(0, a.Y - gy1)), gap = JsMath.Hypot(ex, ey) - rad;
                        if (gap > MR.ReachM) continue;
                        gateMen.Add((gap, m, a));
                    }
                }
                // к створке встают ближайшие GateFaceMen — сколько бы ни толпилось за ними (чат облика: 540 человек ломали окованные за 2 хода)
                gateMen.Sort((p, q) => p.gap != q.gap ? p.gap.CompareTo(q.gap) : p.a.Id.CompareTo(q.a.Id));
                for (int k = 0; k < gateMen.Count && k < R.Garrison.GateFaceMen; k++)
                {
                    var (gap, m, a) = gateMen[k];
                    if (double.IsNaN(a.NextSwing) || a.NextSwing < t - MR.SwingSec) a.NextSwing = t + MR.SwingSec * 0.5 * MoveSim.Hash01(m.P.U.Id, a.Id, 18);
                    if (a.NextSwing >= t + dt) continue;
                    a.SwingAt = a.NextSwing; a.SwingN++; MenMelee.Swings++;
                    a.NextSwing = a.SwingAt + MR.SwingSec * (0.75 + 0.5 * MoveSim.Hash01(m.P.U.Id, a.Id * 97 + a.SwingN, 19));
                    if (dmg == null) dmg = new Dictionary<int, double>();
                    dmg[map.S[c]] = (dmg.TryGetValue(map.S[c], out var v) ? v : 0) + per * a.Men;
                }
            }
            if (dmg == null) return;
            bool opened = false;
            foreach (var kv in dmg)
            {
                var hit = Fortify.DamageSection(map, kv.Key, kv.Value, double.NaN, double.NaN, R);
                if (hit != null && hit.Opened > 0) { opened = true; events.Add($"ворота выбиты — {Fortify.SectionName(Fortify.GetSection(map, kv.Key))}"); }
            }
            if (opened) { Terrain.Touched(map); RefreshPass(); }
        }
        // прочность ворот у точки для рисунка и интерфейса: (осталось, всего); null — ворот там нет или участков на карте нет
        public (double hp, double max)? GateHp(double x, double y)
        {
            var map = Geo?.Map; if (map == null) return null;
            Fortify.EnsureSections(map, R);
            var sec = Fortify.SectionAt(map, x / Geo.W, y / Geo.H);
            if (sec == null || !(sec.Kind == "gateWood" || sec.Kind == "gateIron")) return null;
            return (Fortify.SectionHp(sec, R), Fortify.SectionMax(sec, R));
        }

        // Касания бойцов: заполняет touches (по фигуркам, как Bodies.Touch) и menSec, ставит каждому бойцу противника
        void MenTouches()
        {
            var MR = R.Men; double reach = MR.Pairs ? MR.PairReachM : MR.ReachM, stepM = R.Garrison.StepM;
            strikers.Clear(); menSec.Clear();
            int nm = Movers.Count;
            // 1) пары врагов поблизости — как у фигурок
            var near = new bool[nm, nm]; var any = new bool[nm];
            for (int i = 0; i < nm; i++)
                for (int j = i + 1; j < nm; j++)
                {
                    Mover x = Movers[i], y = Movers[j];
                    if (!(OnField(x) && OnField(y) && (Alive(x) || Alive(y)) && Enemies(x.P.U, y.P.U)) || InDuel(x, y)) continue;   // Г108: поединок — отряды друг друга не трогают
                    double rr = (JsMath.Hypot(x.P.Fp.Front, x.P.Fp.Depth) + JsMath.Hypot(y.P.Fp.Front, y.P.Fp.Depth)) / 2 + R.Map.MeleeGap + 10 + WrapReach(x) + WrapReach(y);
                    if (JsMath.Hypot(x.P.X - y.P.X, x.P.Y - y.P.Y) > rr) continue;
                    near[i, j] = near[j, i] = true; any[i] = any[j] = true;
                    touches[(x, y)] = Fresh(x.Figs.Count); touches[(y, x)] = Fresh(y.Figs.Count);
                    menSec[(x, y)] = new (int, int, int)[x.Figs.Count]; menSec[(y, x)] = new (int, int, int)[y.Figs.Count];
                }
            // 2) тела бойцов этих отрядов — в сетку
            var rad = new double[nm]; var half = new double[nm]; var halfBase = new double[nm]; var rankD = new double[nm]; var pike = new bool[nm];
            int c = 0; double maxBody = 0;
            for (int mi = 0; mi < nm; mi++)
            {
                var m = Movers[mi];
                if (!any[mi]) { foreach (var man in m.Men) man.Foe = null; continue; }
                var f = R.Map.Formation.TryGetValue(m.P.U.Type, out var ff) ? ff : R.Map.Formation["infantry"];
                rad[mi] = MR.BodyShare * Math.Min(f.PerMan, f.RankDepth);
                half[mi] = Soldiers.BodyHalf(m, R); halfBase[mi] = Soldiers.BodyHalf(m, R, 1);   // Г87: тело из k человек — капсула вдоль колонны; half — самое длинное
                rankD[mi] = f.RankDepth; pike[mi] = Units.IsPike(m.P.U);
                bodyOf[m] = (rad[mi], half[mi], rankD[mi], pike[mi]);
                maxBody = Math.Max(maxBody, rad[mi] + half[mi]);
                c += m.Men.Count;
            }
            if (c == 0) return;
            if (mgMan.Length < c)
            {
                int cap = c * 2;
                mgMan = new Man[cap]; mgNext = new int[cap]; mgMover = new int[cap]; mgFig = new int[cap]; mgUx = new double[cap]; mgUy = new double[cap]; mgAx = new double[cap]; mgAy = new double[cap];
            }
            double cell = 2 * maxBody + reach;
            mgHead.Clear(); c = 0;
            for (int mi = 0; mi < nm; mi++)
            {
                if (!any[mi]) continue;
                var m = Movers[mi];
                var idx = new Dictionary<FigState, int>();
                for (int k = 0; k < m.Figs.Count; k++) idx[m.Figs[k]] = k;
                foreach (var man in m.Men)
                {
                    if (!man.Alive || man.Fig == null || !idx.TryGetValue(man.Fig, out int k)) { man.Foe = null; continue; }
                    double h = man.Facing * Math.PI / 180;   // курс тела (Г94) — куда смотрит пика
                    double ah = m.Fleeing ? h : man.Fig.Hd * Math.PI / 180;   // капсула тела (k человек, конь) лежит вдоль колонны
                    mgMan[c] = man; mgMover[c] = mi; mgFig[c] = k; mgUx[c] = Math.Sin(h); mgUy[c] = -Math.Cos(h); mgAx[c] = Math.Sin(ah); mgAy[c] = -Math.Cos(ah);
                    long key = CellKey((int)Math.Floor(man.X / cell), (int)Math.Floor(man.Y / cell));
                    mgNext[c] = mgHead.TryGetValue(key, out int head) ? head : -1;
                    mgHead[key] = c;
                    c++;
                }
            }
            // 3) каждому бойцу — противник: прежний, если ещё в досягаемости, иначе ближний
            // пики (Г90): острия на PikeTipM впереди первой шеренги, задние шеренги достают через головы своих
            double pikeMax = 0;
            for (int mi = 0; mi < nm; mi++) if (any[mi] && pike[mi]) pikeMax = Math.Max(pikeMax, MR.PikeTipM + (MR.PikeRanks - 1) * rankD[mi]);
            double cosFront = Math.Cos(R.Sectors.FrontMax * Math.PI / 180), cosPike = Math.Cos(MR.PikeConeDeg * Math.PI / 180);
            bool pikeLen = MR.Pairs && MR.PikeByLength;
            for (int i = 0; i < c; i++)
            {
                var man = mgMan[i]; int xi = mgMover[i]; var x = Movers[xi];
                if (man.DownLeft > 0) { man.Foe = null; continue; }   // сбит с ног (Г90) — не бьётся
                double extra = pike[xi] && man.Row < MR.PikeRanks ? MR.PikeTipM + man.Row * rankD[xi] : 0;
                int ring = (int)Math.Ceiling((2 * maxBody + reach + Math.Max(extra, pikeMax)) / cell);
                int cx = (int)Math.Floor(man.X / cell), cy = (int)Math.Floor(man.Y / cell);
                int best = -1; double bestGap = double.MaxValue; bool keep = false;
                for (int gy = cy - ring; gy <= cy + ring && !keep; gy++)
                    for (int gx = cx - ring; gx <= cx + ring && !keep; gx++)
                    {
                        if (!mgHead.TryGetValue(CellKey(gx, gy), out int j)) continue;
                        for (; j >= 0; j = mgNext[j])
                        {
                            int yj = mgMover[j];
                            if (!near[xi, yj]) continue;
                            // отсев по квадрату расстояния — точный зазор только для тех, кто может достать
                            var oj = mgMan[j];
                            if (Math.Abs(oj.Z - man.Z) > stepM) continue;   // Г104: со стены вниз и снизу на стену — не достать (до приступа)
                            double extraJ = pike[yj] && oj.Row < MR.PikeRanks && oj.DownLeft <= 0 ? MR.PikeTipM + oj.Row * rankD[yj] : 0;
                            double ex = oj.X - man.X, ey = oj.Y - man.Y, padXY = MR.Pairs ? Math.Max(0, Math.Max(x.PairGap, Movers[yj].PairGap) - MR.PairGapM) : 0, lim = rad[xi] + half[xi] + rad[yj] + half[yj] + reach + padXY + Math.Max(extra, extraJ);
                            if (ex * ex + ey * ey > lim * lim) continue;
                            double gap = Gap(i, rad[xi], halfBase[xi] + (man.Men - 1) * rankD[xi] / 2, j, rad[yj], halfBase[yj] + (oj.Men - 1) * rankD[yj] / 2, out double dx, out double dy);
                            // натиск: конница в разбеге касается на прежней досягаемости — иначе встаёт раньше, чем кони войдут телом (Г90)
                            double reachP = MR.Pairs && (x.ChargeReady || Movers[yj].ChargeReady) ? Math.Min(reach, MR.ReachM) : reach + padXY;   // Д6: с длинным оружием пара стоит дальше — достают друг друга с этой дистанции
                            bool can = gap <= reachP;
                            double dl = Math.Sqrt(dx * dx + dy * dy);
                            // Д10: пики по длине — прибавка «до линии остриёв» остаётся только натиску (конь встаёт у остриёв, Г90)
                            bool tips = !pikeLen || x.ChargeReady || Movers[yj].ChargeReady;
                            // пикинёр достаёт дальше меча только пикой: она опущена у первых PikeRanks шеренг и бьёт вперёд, не дальше
                            // PikeConeDeg от курса строя
                            if (can && !tips && pike[xi] && gap > reach) can = man.Row < MR.PikeRanks && dl > 1e-9 && (dx * mgUx[i] + dy * mgUy[i]) / dl >= cosPike;
                            // пика — только вперёд: враг в пределах FrontMax от курса пикинёра; чья пика достаёт — с тем и бьётся (у острия)
                            if (!can && tips && extra > 0 && gap <= reachP + extra) can = dl > 1e-9 && (dx * mgUx[i] + dy * mgUy[i]) / dl >= cosFront;
                            if (!can && tips && extraJ > 0 && gap <= reachP + extraJ) can = dl > 1e-9 && (-dx * mgUx[j] - dy * mgUy[j]) / dl >= cosFront;
                            if (!can) continue;
                            if (WallBetween(man.X, man.Y, oj.X, oj.Y)) continue;   // Г127: сквозь стену не бьются
                            if (mgMan[j] == man.Foe) { best = j; bestGap = gap; keep = true; break; }   // держится за своего
                            if (gap < bestGap || gap == bestGap && j < best) { best = j; bestGap = gap; }
                        }
                    }
                if (best < 0) { man.Foe = null; continue; }
                var foe = mgMan[best]; var y = Movers[mgMover[best]];
                man.Foe = foe;
                int k = mgFig[i];
                var t = touches[(x, y)];
                if (t[k].ky < 0 || bestGap < t[k].d) t[k] = (mgFig[best], bestGap);
                // сектор — по тому, где боец стоит относительно строя врага: прямо перед ним — фронт, прямо за — тыл
                y.P.ToLocal(man.X, man.Y, out var lx, out var ly);
                var sec = menSec[(x, y)];
                if (Math.Abs(lx) - y.P.Fp.Front / 2 > 0) sec[k].flank++;
                else if (ly < 0) sec[k].front++;
                else sec[k].rear++;
                if (Alive(x)) strikers.Add((x, man, y));   // бегущий не бьёт (Г70)
            }
            // 4) Г138 (Д9): свободный боец малого отряда заходит сбоку к врагу, занятому его товарищем
            if (!(MR.Pairs && MR.FlankHelp)) { for (int i = 0; i < c; i++) mgMan[i].Help = null; return; }
            var taken = new HashSet<(Man, int)>();
            bool HelpOk(Man man, Mover x, Man e) => e != null && e.Alive && e.DownLeft <= 0 && e.Foe != null && e.Foe != man && e.Foe.Alive && e.Foe.Foe == e
                && JsMath.Hypot(e.X - man.X, e.Y - man.Y) <= MR.FlankSeekM * 1.5;
            bool CanHelp(Man man, Mover x) => Alive(x) && !x.Fleeing && !BattleMap.IsHorse(x.P.U) && (MR.FlankMaxMen <= 0 || x.AliveMen <= MR.FlankMaxMen)
                && man.DownLeft <= 0 && double.IsNaN(man.PostX) && !man.SpotOn && !man.Guard && man != x.CommanderMan;
            for (int i = 0; i < c; i++)
            {
                var man = mgMan[i]; if (man.Help == null) continue;
                // держится за своё место сбоку, пока враг занят другим; на самого бойца кто-то пошёл — бьётся с ним
                if (!CanHelp(man, Movers[mgMover[i]]) || !HelpOk(man, Movers[mgMover[i]], man.Help) || man.Foe != null && man.Foe.Foe == man || !taken.Add((man.Help, man.HelpSide))) man.Help = null;
            }
            int ringH = (int)Math.Ceiling(MR.FlankSeekM / cell);
            for (int i = 0; i < c; i++)
            {
                var man = mgMan[i]; int xi = mgMover[i]; var x = Movers[xi];
                if (man.Help != null || man.Foe != null && man.Foe.Alive && man.Foe.Foe == man || !CanHelp(man, x)) continue;   // свободен: противника нет или он занят другим
                int cx = (int)Math.Floor(man.X / cell), cy = (int)Math.Floor(man.Y / cell);
                Man bestE = null; int bestSide = 0; double bestD = MR.FlankSeekM, bestR = 0;
                for (int gy = cy - ringH; gy <= cy + ringH; gy++)
                    for (int gx = cx - ringH; gx <= cx + ringH; gx++)
                    {
                        if (!mgHead.TryGetValue(CellKey(gx, gy), out int j)) continue;
                        for (; j >= 0; j = mgNext[j])
                        {
                            int yj = mgMover[j]; var e = mgMan[j];
                            if (!near[xi, yj] || !HelpOk(man, x, e) || Math.Abs(e.Z - man.Z) > stepM) continue;
                            double fx = e.Foe.X - e.X, fy = e.Foe.Y - e.Y, fl = Math.Sqrt(fx * fx + fy * fy); if (fl < 1e-6) continue;
                            double px = -fy / fl, py = fx / fl;   // вбок от линии «враг — его противник»
                            int side = (man.X - e.X) * px + (man.Y - e.Y) * py >= 0 ? 1 : -1;
                            double rr = rad[xi] + half[xi] + rad[yj] + half[yj] + Math.Max(x.PairGap, Movers[yj].PairGap);
                            for (int q = 0; q < 2; q++, side = -side)
                            {
                                if (MR.FlankPerSide > 0 && taken.Contains((e, side))) continue;
                                double sx = e.X + px * side * rr, sy = e.Y + py * side * rr, d = JsMath.Hypot(sx - man.X, sy - man.Y);
                                if (d >= bestD || WallBetween(man.X, man.Y, sx, sy) || !SpotFree(sx, sy, yj, e, rad[yj] + half[yj] + rad[xi] + half[xi], cell)) continue;
                                bestD = d; bestE = e; bestSide = side; bestR = rr;
                            }
                        }
                    }
                if (bestE == null) continue;
                man.Help = bestE; man.HelpSide = bestSide; man.HelpR = bestR; taken.Add((bestE, bestSide));
            }
        }
        // Д9: у точки сбоку от врага e нет других бойцов его стороны ближе r (в сомкнутой линии там стоит сосед)
        bool SpotFree(double sx, double sy, int yj, Man e, double r, double cell)
        {
            int cx = (int)Math.Floor(sx / cell), cy = (int)Math.Floor(sy / cell), ring = (int)Math.Ceiling(r / cell);
            for (int gy = cy - ring; gy <= cy + ring; gy++)
                for (int gx = cx - ring; gx <= cx + ring; gx++)
                {
                    if (!mgHead.TryGetValue(CellKey(gx, gy), out int j)) continue;
                    for (; j >= 0; j = mgNext[j])
                    {
                        var o = mgMan[j];
                        if (o == e || !o.Alive || Enemies(Movers[mgMover[j]].P.U, Movers[yj].P.U)) continue;
                        double dx = o.X - sx, dy = o.Y - sy;
                        if (dx * dx + dy * dy < r * r) return false;
                    }
                }
            return true;
        }
        // Г127 (отзыв Алекса 13.10.2026: «бойцы стоят по обе стороны каменной стены и бьются через неё»): между бойцами — клетка стены,
        // башни, частокола, закрытых ворот или дома (кроме клеток, где стоят сами: гарнизон на стене бьёт как прежде) — не достать
        bool WallBetween(double ax, double ay, double bx, double by)
        {
            var map = Geo?.Map; if (map == null) return false;
            int W = map.W, H = map.H; double kx = W / Geo.W, ky = H / Geo.H;   // метры → клетки (ширина карты может быть своя)
            int ca = (int)(ay * ky) * W + (int)(ax * kx), cb = (int)(by * ky) * W + (int)(bx * kx);
            if (ca == cb) return false;
            double d = JsMath.Hypot(bx - ax, by - ay); int n = (int)Math.Ceiling(d / 0.5);
            for (int q = 1; q < n; q++)
            {
                double x = ax + (bx - ax) * q / n, y = ay + (by - ay) * q / n;
                int cx = (int)(x * kx), cy = (int)(y * ky); if (cx < 0 || cy < 0 || cx >= W || cy >= H) continue;
                int c = cy * W + cx; if (c == ca || c == cb) continue;
                byte t = map.T[c];
                if (t == wbWall || t == wbTower || t == wbPalisade || t == wbBuilding || t == wbGate && !openGates.Contains(c)) return true;
            }
            return false;
        }
        static readonly byte wbWall = Terrain.Id("wall"), wbTower = Terrain.Id("tower"), wbPalisade = Terrain.Id("palisade"), wbBuilding = Terrain.Id("building"), wbGate = Terrain.Id("gate");
        static (int ky, double d)[] Fresh(int n)
        {
            var a = new (int ky, double d)[n];
            for (int k = 0; k < n; k++) a[k] = (-1, double.PositiveInfinity);
            return a;
        }
        // Зазор между телами бойцов сетки i и j (минус — перекрытие); d — от i к j (между центрами)
        double Gap(int i, double ri, double hi, int j, double rj, double hj, out double dx, out double dy)
        {
            Man a = mgMan[i], b = mgMan[j];
            dx = b.X - a.X; dy = b.Y - a.Y;
            if (hi == 0 && hj == 0) return Math.Sqrt(dx * dx + dy * dy) - ri - rj;
            double d2 = Bodies.SegSeg(a.X - mgAx[i] * hi, a.Y - mgAy[i] * hi, a.X + mgAx[i] * hi, a.Y + mgAy[i] * hi,
                                      b.X - mgAx[j] * hj, b.Y - mgAy[j] * hj, b.X + mgAx[j] * hj, b.Y + mgAy[j] * hj,
                                      out _, out _, out _, out _);
            return Math.Sqrt(d2) - ri - rj;
        }

        // Удары этого шага — по порядку во времени: у врага есть неотданные потери — ударенный падает, нет — щит и отшатнулся
        void MenSwings(double t, double dt)
        {
            var MR = R.Men;
            if (MR.Pairs) { PairSwings(t, dt); return; }
            var due = new List<(double at, int n)>();
            for (int n = 0; n < strikers.Count; n++)
            {
                var (am, a, dm) = strikers[n];
                var d = a.Foe;
                if (d == null || !a.Alive || !d.Alive || !Alive(am) || dm.Gone || a.DownLeft > 0) continue;
                // новый противник после передышки — замах: первый удар не сразу
                if (double.IsNaN(a.NextSwing) || a.NextSwing < t - MR.SwingSec) a.NextSwing = t + MR.SwingSec * 0.5 * MoveSim.Hash01(am.P.U.Id, a.Id, 18);
                if (a.NextSwing < t + dt) due.Add((Math.Max(t, a.NextSwing), n));
            }
            foreach (var (at, n) in due.OrderBy(q => q.at).ThenBy(q => q.n))
            {
                var (am, a, dm) = strikers[n];
                var d = a.Foe;
                if (!a.Alive || d == null || !d.Alive) continue;   // пал раньше в этом же шаге
                a.SwingAt = at; a.SwingN++; MenMelee.Swings++;
                a.NextSwing = at + MR.SwingSec * (0.75 + 0.5 * MoveSim.Hash01(am.P.U.Id, a.Id * 97 + a.SwingN, 19)) / Math.Max(1, a.Men - a.Lost);   // Г87: тело бьёт за своих людей
                double dx = d.X - a.X, dy = d.Y - a.Y, dl = JsMath.Hypot(dx, dy);
                double ux = dl > 1e-9 ? dx / dl : 0, uy = dl > 1e-9 ? dy / dl : 0;
                // противник назначен на касании (раз в ContactEverySec) — с тех пор мог отойти: дальше досягаемости — мимо
                if (bodyOf.TryGetValue(am, out var ba) && bodyOf.TryGetValue(dm, out var bd))
                {
                    double reach = MR.ReachM + (ba.pike && a.Row < MR.PikeRanks ? MR.PikeTipM + a.Row * ba.rankD : 0);
                    if (bd.pike && d.Row < MR.PikeRanks) reach = Math.Max(reach, MR.ReachM + MR.PikeTipM + d.Row * bd.rankD);   // бьётся с остриём
                    if (dl - ba.rad - ba.half - bd.rad - bd.half > reach + 0.5) continue;
                }
                if (Owed(dm) >= 1) { Fell(dm, d, at, ux, uy); dm.StruckDown++; MenMelee.Hits++; }
                else { d.ParryAt = at; d.Vx += ux * MR.RecoilMps; d.Vy += uy * MR.RecoilMps; MenMelee.Parries++; }
            }
        }
        // Г138: бой двоих. Сперва — касания ударов, начатых раньше (исход известен с замаха), потом — новые замахи
        readonly Dictionary<Mover, int> doomedOf = new Dictionary<Mover, int>();
        void PairSwings(double t, double dt)
        {
            var MR = R.Men;
            // закреплённые «пал»: держатся, пока на бойца идёт смертельный удар или он уже ранен; иначе долг свободен
            // удары в пути — у всех бойцов, не только у тех, кто сейчас с противником: начавший замах мог потерять касание
            var lethal = new HashSet<Man>(); var flying = new List<(Mover am, Man a)>();
            foreach (var m in Movers)
                foreach (var a in m.Men)
                {
                    if (double.IsNaN(a.StT0) || a.StDone) continue;
                    if (!a.Alive) { a.StDone = true; continue; }
                    flying.Add((m, a));
                    if (a.StTarget != null && a.StOut >= 5) lethal.Add(a.StTarget);
                }
            doomedOf.Clear();
            foreach (var m in Movers)
            {
                int n = 0;
                bool pikeM = Units.IsPike(m.P.U), cavM = Units.IsCav(m.P.U); int lowRanks = pikeM ? MR.PikeRanks : MR.SpearLowRanks;
                // копья конницы: отряд вне схватки LanceBackSec — копья снова при всадниках
                if (m.InMelee) m.OutOfMeleeSince = double.NaN; else if (double.IsNaN(m.OutOfMeleeSince)) m.OutOfMeleeSince = t;
                bool lanceBack = cavM && !m.InMelee && t - m.OutOfMeleeSince >= MR.LanceBackSec;
                bool shooterM = MR.SideArm && Soldiers.IsShooter(m.P.U);
                bool bowBack = !m.InMelee && t - m.OutOfMeleeSince >= MR.BowBackSec;   // стрелок снова берёт лук
                foreach (var x in m.Men)
                {
                    if (!x.Alive) continue;
                    if (x.Doomed && !x.Hurt && !lethal.Contains(x)) x.Doomed = false;
                    if (x.Doomed) n++;
                    if (lanceBack && !double.IsNaN(x.LanceLostAt)) { x.LanceLostAt = double.NaN; x.SwordAt = double.NaN; }
                    if (bowBack && !double.IsNaN(x.SideArmAt)) x.SideArmAt = double.NaN;
                    // стрелок берёт клинок, как только у него появился противник или на него пошёл удар (кадр Графики 0.3.52: под ударами стояли с луками)
                    if (shooterM && double.IsNaN(x.SideArmAt) && x.DownLeft <= 0 && (x.Foe != null && x.Foe.Alive || !double.IsNaN(x.InT1) && x.InFrom != null && x.InFrom.Alive && t < x.InTh))
                        x.SideArmAt = t + MR.DrawSideArmSec * (0.7 + 0.6 * MoveSim.Hash01(m.P.U.Id, x.Id, 64));
                    // копьё пехоты: опущено на того, с кем бьётся (или на цель своего удара); у задних шеренг и вне боя — вертикально
                    var aim = x.Foe != null && x.Foe.Alive ? x.Foe : !double.IsNaN(x.StT0) && t < x.StT2 && x.StTarget != null && x.StTarget.Alive ? x.StTarget : null;
                    x.SpearLow = !cavM && aim != null && x.Row < lowRanks && x.DownLeft <= 0 && !m.Fleeing; x.SpearAt = x.SpearLow ? aim : null;
                }
                doomedOf[m] = n;
            }
            // 1) касания
            var due = new List<(double at, int n)>();
            for (int n = 0; n < flying.Count; n++)
                if (flying[n].a.StT1 < t + dt) due.Add((Math.Max(t, flying[n].a.StT1), n));
            foreach (var (at, n) in due.OrderBy(q => q.at).ThenBy(q => q.n))
            {
                var (am, a) = flying[n]; Mover dm = null;
                var d = a.StTarget;
                a.StDone = true;
                if (!a.Alive || a.DownLeft > 0) { a.StT0 = double.NaN; continue; }
                a.SwingAt = at; a.SwingN++; MenMelee.Swings++;
                if (double.IsNaN(a.LanceLostAt) && Units.IsCav(am.P.U))
                {
                    a.LanceLostAt = at; a.SwordAt = at + MR.DrawSwordSec;
                    a.NextSwing = Math.Max(a.NextSwing, a.SwordAt);   // пока достаёт меч — не бьёт
                }
                var tm = d == null ? null : MoverOfMan(d, dm);
                bool reachOk = d != null && d.Alive && tm != null;
                if (reachOk && bodyOf.TryGetValue(am, out var ba) && bodyOf.TryGetValue(tm, out var bd))
                {
                    double dl0 = JsMath.Hypot(d.X - a.X, d.Y - a.Y);
                    double padW = Math.Max(0, Math.Max(am.PairGap, tm.PairGap) - MR.PairGapM);
                    bool tipsS = !MR.PikeByLength || am.ChargeReady || tm.ChargeReady;   // Д10: пики по длине — без прибавки по ряду
                    double reach = MR.PairReachM + padW + (tipsS && ba.pike && a.Row < MR.PikeRanks ? MR.PikeTipM + a.Row * ba.rankD : 0);
                    if (tipsS && bd.pike && d.Row < MR.PikeRanks) reach = Math.Max(reach, MR.PairReachM + padW + MR.PikeTipM + d.Row * bd.rankD);
                    if (dl0 - ba.rad - ba.half - bd.rad - bd.half > reach + 0.5) reachOk = false;
                }
                if (!reachOk) { a.StOut = 1; if (d != null && d.InFrom == a) d.InOut = 1; continue; }   // цель пала или отошла — мимо
                double dx = d.X - a.X, dy = d.Y - a.Y, dl = JsMath.Hypot(dx, dy), ux = dl > 1e-9 ? dx / dl : 0, uy = dl > 1e-9 ? dy / dl : 0;
                if (a.StOut == 6)
                {
                    if (Owed(tm) >= 1) { Fell(tm, d, at, ux, uy, a.StZone); tm.StruckDown++; MenMelee.Hits++; }
                    else { a.StOut = 2; d.ParryAt = at; MenMelee.Parries++; if (d.InFrom == a) d.InOut = 2; }   // долг стола тем временем отдан другими
                }
                else if (a.StOut == 5)
                {
                    d.Hurt = true; d.HurtZone = a.StZone; d.HurtSide = a.StSide; d.HurtAt = at;
                    if (MR.HurtFollowUp)   // Д7: добивает сразу
                    {
                        a.StTh = Math.Min(a.StTh, at + MR.HurtFollowHoldSec); a.StT2 = a.StTh + MR.RecoverSec * 0.5; a.NextSwing = a.StT2;
                        if (!double.IsNaN(a.SwordAt)) a.NextSwing = Math.Max(a.NextSwing, a.SwordAt);   // всадник ещё достаёт меч
                        if (d.InFrom == a) d.InTh = a.StTh;
                    }
                }
                else
                {
                    // Д8: щит сбит — этот удар им не принять; иначе сильный удар сам сбивает щит
                    if (a.StOut == 2 && MR.ShieldKnock)
                    {
                        if (!double.IsNaN(d.ShieldOpenUntil) && at < d.ShieldOpenUntil)
                        {
                            double hq = MoveSim.Hash01(am.P.U.Id, a.Id * 97 + a.SwingN, 61);
                            double arm = MR.ZoneArmor ? Math.Min(1, Soldiers.ZoneArmor(tm.P.U, a.StZone, R) * MR.ArmorHitK) : 0.5;
                            a.StOut = (byte)(hq < MR.NoShieldToWeapon ? 3 : (hq - MR.NoShieldToWeapon) / Math.Max(1e-9, 1 - MR.NoShieldToWeapon) < arm ? 4 : 1);
                            if (d.InFrom == a) d.InOut = a.StOut;
                            MenMelee.ShieldOpenHits++;
                        }
                        else if (MoveSim.Hash01(am.P.U.Id, a.Id * 97 + a.SwingN, 62) < MR.ShieldKnockShare * (a.StKind == 2 ? MR.ShieldKnockOverK : 1))
                        { d.ShieldOpenAt = at; d.ShieldOpenUntil = at + MR.ShieldOpenSec; MenMelee.ShieldKnocks++; }
                    }
                    if (a.StOut == 2 || a.StOut == 3) { d.ParryAt = at; MenMelee.Parries++; }
                    if (a.StOut == 3) { a.LockUntil = a.StTh; d.LockUntil = a.StTh; }
                }
            }
            // 2) новые замахи
            for (int n = 0; n < strikers.Count; n++)
            {
                var (am, a, dm) = strikers[n];
                var d = a.Foe;
                if (d == null || !a.Alive || !d.Alive || !Alive(am) || dm.Gone || a.DownLeft > 0) continue;
                if (!double.IsNaN(a.StT0) && t < a.StT2) continue;   // свой удар ещё идёт
                if (MR.HurtNoSwing && a.Hurt) continue;   // Д7: раненый новых ударов не начинает
                if (double.IsNaN(a.NextSwing) || a.NextSwing < t - MR.SwingSec) a.NextSwing = t + MR.SwingSec * 0.5 * MoveSim.Hash01(am.P.U.Id, a.Id, 18);
                // стрелок в рукопашной: сперва убирает лук и достаёт клинок
                if (MR.SideArm && double.IsNaN(a.SideArmAt) && Soldiers.IsShooter(am.P.U)) { a.SideArmAt = t + MR.DrawSideArmSec; a.NextSwing = Math.Max(a.NextSwing, a.SideArmAt); }
                if (MR.SideArm && !double.IsNaN(a.SideArmAt) && a.NextSwing < a.SideArmAt) a.NextSwing = a.SideArmAt;   // клинок ещё не в руке
                if (a.NextSwing >= t + dt) continue;
                double h1 = MoveSim.Hash01(am.P.U.Id, a.Id * 97 + a.SwingN, 21);
                // очередь в паре: противник замахнулся на меня или держит оружие на мне — жду конца удержания; сцепка — жду её конца
                if (!double.IsNaN(d.StT0) && d.StTarget == a && t < d.StTh) { a.NextSwing = d.StTh + 0.05 + 0.2 * h1; continue; }
                if (!double.IsNaN(a.LockUntil) && t < a.LockUntil) { a.NextSwing = a.LockUntil + 0.05 + 0.2 * h1; continue; }
                if (MR.TipBeat && !double.IsNaN(a.TipBeatenUntil) && t < a.TipBeatenUntil) { a.NextSwing = a.TipBeatenUntil + 0.05 * h1; continue; }   // остриё отбито — возвращает
                // Д10: противник сейчас дальше, чем достанет оружие с шагом (отошёл после своего удара), — замах не начинается
                {
                    var dmv0 = MoverOfMan(d, dm);
                    if (dmv0 != null && bodyOf.TryGetValue(am, out var b0) && bodyOf.TryGetValue(dmv0, out var b1))
                    {
                        double gapNow = JsMath.Hypot(d.X - a.X, d.Y - a.Y) - b0.rad - b0.half - b1.rad - b1.half;
                        if (gapNow > MR.PairReachM + Math.Max(0, Math.Max(am.PairGap, dmv0.PairGap) - MR.PairGapM) + 0.5 && !am.ChargeReady && !dmv0.ChargeReady) { a.NextSwing = t + 0.15 + 0.2 * h1; continue; }
                        // с коротким оружием против длинного: новый замах — только выйдя из-под острия обратно на дистанцию
                        if (MR.PairByWeapon && dmv0.PairGap > am.PairGap + 0.3 && gapNow < dmv0.PairGap - 0.6 && !am.ChargeReady && !dmv0.ChargeReady) { a.NextSwing = t + 0.15 + 0.2 * h1; continue; }
                    }
                }
                double t0 = Math.Max(t, a.NextSwing);
                a.StTarget = d; a.StT0 = t0; a.StT1 = t0 + MR.WindupSec; a.StDone = false;
                // Д6: шаг в удар — свой обычный плюс разница зазоров (под длинное оружие противника), не быстрее StepInMaxMps
                {
                    var dmv = MoverOfMan(d, dm); double more = dmv == null ? 0 : Math.Max(0, dmv.PairGap - am.PairGap);
                    a.StStep = MR.StepInM + more;
                    a.StStepSec = Math.Min(MR.WindupSec, Math.Max(MR.StepInSec, a.StStep / Math.Max(0.1, MR.StepInMaxMps)));
                    a.StBackSec = Math.Max(MR.StepBackSec, a.StStep / Math.Max(0.1, MR.StepBackMps));
                    // отбив наконечника: с коротким оружием против длинного — сперва остриё в сторону, отбитый нового укола не начинает
                    if (MR.TipBeat && MR.PairByWeapon && dmv != null && dmv.PairGap > am.PairGap + 0.3 && !BattleMap.IsHorse(am.P.U) && !am.ChargeReady && !dmv.ChargeReady
                        && d.DownLeft <= 0 && (double.IsNaN(d.StT0) || t0 >= d.StT2 || d.StDone)
                        && MoveSim.Hash01(am.P.U.Id, a.Id * 97 + a.SwingN, 63) < MR.TipBeatShare)
                    {
                        a.BeatAt = t0; a.BeatTarget = d; d.TipBeatenAt = t0; d.TipBeatenUntil = t0 + MR.TipBeatHoldSec;
                        if (double.IsNaN(d.NextSwing) || d.NextSwing < d.TipBeatenUntil) d.NextSwing = d.TipBeatenUntil;
                        MenMelee.TipBeats++;
                    }
                }
                a.StTh = a.StT1 + MR.HoldMinSec + (MR.HoldMaxSec - MR.HoldMinSec) * MoveSim.Hash01(am.P.U.Id, a.Id * 97 + a.SwingN, 22);
                a.StT2 = a.StTh + MR.RecoverSec;
                a.NextSwing = Math.Max(a.StT2, t0 + MR.SwingSec * (0.75 + 0.5 * MoveSim.Hash01(am.P.U.Id, a.Id * 97 + a.SwingN, 19)) / Math.Max(1, a.Men - a.Lost));
                // зона, вид, сторона: в голову — чаще сверху; пика и копьё — колют
                double hz = MoveSim.Hash01(am.P.U.Id, a.Id * 97 + a.SwingN, 23), hk = MoveSim.Hash01(am.P.U.Id, a.Id * 97 + a.SwingN, 24);
                a.StZone = (byte)(hz < 0.25 ? 0 : hz < 0.8 ? 1 : 2);
                bool horseHit = MR.HorseRider && BattleMap.IsHorse((MoverOfMan(d, dm) ?? dm).P.U) && MoveSim.Hash01(am.P.U.Id, a.Id * 97 + a.SwingN, 27) < MR.HorseHitShare;
                if (horseHit) a.StZone = 3;   // удар в коня
                bool pikeA = bodyOf.TryGetValue(am, out var bz) && bz.pike;
                a.StKind = (byte)(pikeA ? 0 : a.StZone == 0 ? (hk < 0.7 ? 2 : 1) : hk < 0.35 ? 0 : 1);
                a.StSide = (byte)(MoveSim.Hash01(am.P.U.Id, a.Id * 97 + a.SwingN, 25) < 0.5 ? 0 : 1);
                // исход: есть свободный долг стола у отряда цели — попадание (сразу «пал» или сперва «ранен»); раненого добивают
                double ho = MoveSim.Hash01(am.P.U.Id, a.Id * 97 + a.SwingN, 26);
                doomedOf.TryGetValue(dm, out int dn);
                if (d.Doomed && d.Hurt && !lethal.Contains(d)) { a.StOut = 6; lethal.Add(d); }
                else if (!d.Doomed && Owed(dm) - dn >= 1)
                {
                    d.Doomed = true; doomedOf[dm] = dn + 1; lethal.Add(d);
                    a.StOut = (byte)(ho < (MR.ZoneArmor ? Math.Min(1, MR.WoundFirstShare * (MR.WoundArmorBase + MR.WoundArmorK * Soldiers.ZoneArmor((MoverOfMan(d, dm) ?? dm).P.U, a.StZone, R))) : MR.WoundFirstShare) ? 5 : 6);   // доспех зоны: чаще «сперва ранен»
                }
                else
                {
                    // без потерь: на щит, отбит оружием, на доспех, мимо; у цели без щита «на щит» не бывает
                    bool shD = !horseHit && Soldiers.HasShield((MoverOfMan(d, dm) ?? dm).P.U, R) && !(MR.FlankNoShield && a.Help == d);   // Д9: удар сбоку щитом не принять
                    double sh = shD ? MR.ShieldShare : 0, wp = horseHit ? 0 : MR.WeaponShare + (shD ? 0 : MR.ShieldShare * MR.NoShieldToWeapon);
                    double arm = MR.ZoneArmor ? Math.Max(0, 1 - sh - wp) * Math.Min(1, Soldiers.ZoneArmor((MoverOfMan(d, dm) ?? dm).P.U, a.StZone, R) * MR.ArmorHitK) : MR.ArmorShare;   // доспех зоны
                    a.StOut = (byte)(ho < sh ? 2 : ho < sh + wp ? 3 : ho < sh + wp + arm ? 4 : 1);
                }
                // цели — тот же удар: ближайший по времени входящий
                if (double.IsNaN(d.InT1) || d.InFrom == null || !d.InFrom.Alive || t >= d.InTh || a.StT1 < d.InT1)
                { d.InFrom = a; d.InT1 = a.StT1; d.InTh = a.StTh; d.InOut = a.StOut; d.InSide = a.StSide; d.InKind = a.StKind; d.InZone = a.StZone; }
            }
        }
        // отряд бойца-цели: обычно тот, с кем бьётся отряд бьющего; цель могла остаться от прежнего противника
        Mover MoverOfMan(Man d, Mover guess)
        {
            if (guess != null && d.Fig != null && guess.Figs.Contains(d.Fig)) return guess;
            foreach (var m in Movers) if (d.Fig != null && m.Figs.Contains(d.Fig)) return m;
            return null;
        }
        // Сколько людей стол уже снял, а бойцы ещё стоят
        int Owed(Mover m) => m.LaidMen - ((int)Math.Max(0, Js.Round(m.P.U.Soldiers)) - m.LeftMen) - m.ShotDown - m.StruckDown;

        // Боец пал от удара: лицом к врагу, кровь — по удару (от врага). Убит или ранен — как у павших в раскладке.
        // Г87: тело из k человек — выбыл один из них (павший на месте тела), тело падает с последним
        void Fell(Mover m, Man x, double t, double ux, double uy, int zone = -1)
        {
            x = Shielded(m, x);   // Г136
            x.Wound();
            double u = look();
            if (zone >= 0) u = zone == 0 ? 0.1 : zone == 1 ? 0.5 : 0.9;   // Г138: зона удара известна с замаха
            Deaths.Add(new Death
            {
                X = x.X, Y = x.Y, T = t, Facing = x.Facing + (look() - 0.5) * 60, Dir = Math.Atan2(uy, ux) * 180 / Math.PI + (look() - 0.5) * 50,
                UnitId = m.P.U.Id, ManId = x.Id, Part = zone == 3 ? "horse" : u < 0.25 ? "head" : u < 0.8 ? "torso" : "legs", Src = (byte)(zone >= 0 ? 2 : 0),
                Killed = MoveSim.Hash01(m.P.U.Id, x.Id, 16) < KilledShare(m),
            });
        }

        // Г138: конь и всадник. Новые павшие конных отрядов: пал конь — пометка HorseDown; пал всадник — конь без всадника
        public List<LooseHorse> LooseHorses = new List<LooseHorse>(); public int LooseHorsesTotal;
        int horseSeen;
        void HorsesStep(double t, double dt)
        {
            var MR = R.Men;
            if (!MR.HorseRider) { horseSeen = Deaths.Count; LooseHorses.Clear(); return; }
            for (; horseSeen < Deaths.Count; horseSeen++)
            {
                var d = Deaths[horseSeen];
                Mover m = null; foreach (var q in Movers) if (q.P.U.Id == d.UnitId) { m = q; break; }
                if (m == null || !BattleMap.IsHorse(m.P.U)) continue;
                // павший без известной зоны (раскладка потерь) — в коня с той же долей, что удар
                if (d.Src == 0 && d.Part != "horse" && MoveSim.Hash01(d.UnitId, d.ManId * 131 + horseSeen, 28) < MR.HorseHitShare) d.Part = "horse";
                if (d.Part == "horse") { d.HorseDown = true; Deaths[horseSeen] = d; continue; }
                // прочь от ближайшего вражеского отряда (нет такого — в тыл своего): колонна в охвате стоит за врагом, её «тыл» вёл бы сквозь него
                double away = m.P.Facing + 180, bd = double.MaxValue;
                foreach (var q in Movers) if (OnField(q) && Alive(q) && Enemies(q.P.U, m.P.U)) { double dd = JsMath.Hypot(q.P.X - d.X, q.P.Y - d.Y); if (dd < bd && dd > 1e-6) { bd = dd; away = MoveSim.HeadingOf(d.X - q.P.X, d.Y - q.P.Y); } }
                LooseHorses.Add(new LooseHorse { Id = ++LooseHorsesTotal, UnitId = d.UnitId, ManId = d.ManId, X = d.X, Y = d.Y, Facing = m.P.Facing, T0 = d.T,
                    Dir = MoveSim.Norm(away + (MoveSim.Hash01(d.UnitId, d.ManId * 131 + horseSeen, 29) - 0.5) * 70) });
            }
            for (int i = LooseHorses.Count - 1; i >= 0; i--)
            {
                var h = LooseHorses[i];
                if (t + dt - h.T0 > MR.LooseHorseSec) { LooseHorses.RemoveAt(i); continue; }
                double a = h.Dir * Math.PI / 180, ux = Math.Sin(a), uy = -Math.Cos(a), v = Math.Min(MR.LooseHorseMps, Math.Sqrt(h.Vx * h.Vx + h.Vy * h.Vy) + MR.LooseHorseAccel * dt);
                h.Vx = ux * v; h.Vy = uy * v; h.X += h.Vx * dt; h.Y += h.Vy * dt;
                h.Facing = MoveSim.Norm(h.Facing + Math.Max(-120 * dt, Math.Min(120 * dt, MoveSim.AngleDiff(h.Facing, h.Dir))));
            }
        }

        // Кого бьют бойцы врага (для раскладки: ударов не хватило — падают первыми они)
        HashSet<Man> StruckAt(Mover m)
        {
            var hit = new HashSet<Man>();
            foreach (var (_, a, dm) in strikers) if (dm == m && a.Alive && a.Foe != null && a.Foe.Alive) hit.Add(a.Foe);
            return hit;
        }
    }
}
