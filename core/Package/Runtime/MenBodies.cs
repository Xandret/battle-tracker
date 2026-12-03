// ═══════════ MenBodies.cs — бойцы — тела (Б1: Г82, Г85, Г89; Г56–Г58 поштучно) — ЧЕРНОВИК ДО ГМа ═══════════
// Включается Rules.Move.MenBodies (Г92: старые фигурки-капсулы работают, пока новое их не догонит). Фигурка — колонна
// во всю глубину строя (Г85); её ведёт якорь (AX, AY): туда его тянет MoveSim.Desire — место в строю, охват, обход,
// бегство. Телами толкаются бойцы. Каждый шаг:
//   1) якорь идёт к желаемой скорости колонны с пределом разгона, в непроходимое не входит; от середины своих бойцов
//      дальше AnchorLeadM не уходит — бойцы упёрлись, встаёт и он;
//   2) каждый боец хочет к своему месту у якоря: скорость якоря + отставание за Tau (Г76), выпады передних в схватке
//      (Г78), толпа при бегстве (Г70), шаг на новое место (В14);
//   3) взгляд вперёд — с бойцами чужих отрядов, как было у фигурок (Г56–Г58): свой чужой отряд — уступает тот, кто
//      позже у места встречи (очередь отрядов, Г57); врагу уступают оба — стена о стену (Г89); стрелки и бегущие —
//      сквозь своих на половине скорости (Г56);
//   4) шаг: предел скорости и разгона, в непроходимое не входит — скользит вдоль;
//   5) перекрывшихся расталкивает (два прохода): свой отряд — пополам (толкотня, Г77), свой чужой — уступающего,
//      враг — того, кто шёл на другого (стоящего не теснят, Г58); за шаг — не дальше предела скорости × PushSpeedK;
//   6) колонна для боя — середина и скорость её живых бойцов (Г91); упёрлась доля бойцов HeldShare — центр строя
//      стоит (пробка), кому уступали — в журнал (как Bodies, шаг 4).
// Тело пешего — круг радиусом BodyShare шага в строю; конного — капсула вдоль курса, полудлина — HorseHalfShare глубины
// шеренги. Случайности нет — порядок обхода задан списками отрядов и бойцов.
using System;
using System.Collections.Generic;

namespace BattleCore
{
    public static class MenBodies
    {
        // тела шага — массивы на поток: смотрелка считает бой в фоне, пока игра считает свой ход в главном потоке
        [ThreadStatic] static Man[] tMan; [ThreadStatic] static int[] tMi; [ThreadStatic] static Mover[] tM;
        [ThreadStatic] static double[] tUx, tUy, tHalf, tRad, tX0, tY0, tDvx, tDvy, tVmax, tCap, tReach;
        [ThreadStatic] static double[] tX, tY;       // где боец сейчас — плотным массивом (сетка и расталкивание)
        [ThreadStatic] static double[] tLx, tLy;     // сдвиг места бойца от якоря на этом шаге (с растяжкой бегущей толпы) — для RefX, RefY
        [ThreadStatic] static List<int> gUsed;       // занятые клетки сетки
        [ThreadStatic] static List<int> leaving;   // Г81: враги, от которых отряд уходит из схватки (на шаг, по отряду); по потокам (Г111 п.7)
        [ThreadStatic] static byte[] tFlag;          // 1 — стрелок, 2 — сквозь своих (медленнее), 4 — сдвинут расталкиванием, 8 — сквозь свой строй (Through),
                                                     // 16 — конь в натиске (Г90), 32 — лежит (сбит с ног), 64 — конь, 128 — ждёт своей очереди (старт волной, Г84)
        [ThreadStatic] static Rules.MenR tMR;
        [ThreadStatic] static double tStepM;   // Г104: больше этого перепада высот — тела не толкаются
        [ThreadStatic] static bool[] unitStill;   // Г111 п.2: отряд стоит (нет приказа, дошёл, «держать») — свои сквозь него проходят, он прогибается
        [ThreadStatic] static bool tFriendSoft; [ThreadStatic] static double tDisorderSec;
        static bool StillUnit(Mover m) => !m.Fleeing && m.Vs < 0.1 && (m.Order == null || m.Done || m.Order.Kind == OrderKind.Hold);
        static readonly byte idWall = Terrain.Id("wall"), idTower = Terrain.Id("tower");
        [ThreadStatic] static bool[] tRigid;         // Г86: боец на жёстком месте — в сетку, взгляд вперёд и толкотню не входит
        public static int RigidMen, RigidUnits;      // Г86: сколько бойцов на жёстких местах и отрядов «вдали» на последнем шаге (для тестов и замеров)
        [ThreadStatic] static int[] tBlocked;        // номер отряда, которому уступил на этом шаге (0 — никому)
        [ThreadStatic] static bool[] tBlockedEnemy;
        [ThreadStatic] static Dictionary<FigState, List<int>> colOf;
        [ThreadStatic] static double[] avDx, avDy;
        [ThreadStatic] static byte[] tWall;   // Г144: тело у непроходимого (вода, стена, постройка ближе NearWallM): 0 — не считано, 1 — нет, 2 — да
        static bool NearWall(int i)
        {
            if (tWall[i] != 0) return tWall[i] == 2;
            var F = tM[i].Field; double d = tMR.NearWallM, x = tX[i], y = tY[i];
            bool near = F != null && d > 0 && (!MoveSim.Free(F, x + d, y) || !MoveSim.Free(F, x - d, y) || !MoveSim.Free(F, x, y + d) || !MoveSim.Free(F, x, y - d));
            tWall[i] = (byte)(near ? 2 : 1);
            return near;
        }
        [ThreadStatic] static double[] tSx, tSy;   // Г144: сдвиг тела мягкими толчками своих за шаг   // проба: поправка желаемой скорости коня — разойтись со своими заранее   // Г122: кони по колоннам — для «своего переднего»
        [ThreadStatic] static bool[] tYield, tSamePush, tPushOther;   // Г123: толкнули только свои по отряду / кто-то чужой
        [ThreadStatic] static double[] tPx, tPy;   // Г118: на этом шаге уступил (взгляд вперёд) — ход меняет без предела тормоза
        [ThreadStatic] static bool[] tFree;    // Г118: тело в свободном ходу (не в лесу, не на пересадке, не сквозь своих) — только там пределы разгона
        [ThreadStatic] static int[] gNext, gHead;
        const double Cell = 1.5;                     // сетка соседей, м: запросы — по размеру тел, клетка — около шага в строю
        const int ViaEvery = 5;                      // как часто боец проверяет, пройти ли к месту напрямик, шагов

        enum Rel { Same, Ghost, Friend, Enemy, Tree }   // Tree — дерево (Б5): неподвижное, толкает только бойца, упором не считается
        // Сквозь свой строй (Г68): колонна, что возвращается из охвата или идёт в охват к своему месту у врага (дальше
        // WrapSolidM от него и ещё не бьётся), и колонна, чьё место в строю дальше ReformThroughM (после «сплотить» место
        // может оказаться на другом краю строя). Иначе такие колонны продираются сквозь свои же ряды — бойцов в десять раз
        // больше, чем было фигурок, и колонна ползёт по полметра в секунду
        const double WrapSolidM = 3, WrapLeadM = 6, ReformThroughM = 2;
        const double LagRefM = 3;   // боец дальше этого от своего места якорь не держит (догоняет, а не упёрся)
        static bool Through(FigState s) => s.Returning || (s.Wrap ? !s.Fighting && s.GoalM > WrapSolidM : !s.Fighting && s.GoalM > ReformThroughM);
        static bool SameSide(Unit a, Unit b) => a.FactionId.HasValue && a.FactionId.Value != 0 && a.FactionId == b.FactionId;
        internal static bool SameSidePublic(Unit a, Unit b) => SameSide(a, b);
        static Rel RelOf(int i, int j)
        {
            if (tMi[i] < 0 || tMi[j] < 0) return Rel.Tree;
            Mover a = tM[i], b = tM[j];
            if (((tFlag[i] | tFlag[j]) & 32) != 0) return Rel.Ghost;   // лежачего перешагивают (Г90)
            if (a == b) return (tFlag[i] & 8) != 0 || (tFlag[j] & 8) != 0 ? Rel.Ghost : Rel.Same;
            if (!SameSide(a.P.U, b.P.U)) return Rel.Enemy;
            return (tFlag[i] & 1) != 0 || (tFlag[j] & 1) != 0 || a.Fleeing || b.Fleeing ? Rel.Ghost : Rel.Friend;
        }

        [ThreadStatic] static HashSet<int> treeCells; [ThreadStatic] static double[] treeXs, treeYs;
        // Г108: круги, которые бойцы обходят и из которых их выталкивает (поединок командиров): (x, y, r); ставит бой перед шагом
        [ThreadStatic] static List<(double x, double y, double r)> obstacles;
        public static List<(double x, double y, double r)> Obstacles => obstacles ??= new List<(double x, double y, double r)>();   // по потокам (Г111 п.7: два боя могут шагать параллельно)
        public static void Step(IList<Mover> ms, double dt, Rules r, Geo geo = null)
        {
            var M = r.Move; var MR = r.Men; tMR = MR; tStepM = r.Garrison.StepM; tFriendSoft = M.FriendSoft; tDisorderSec = M.DisorderSec;
            if (unitStill == null || unitStill.Length < ms.Count) unitStill = new bool[Math.Max(16, ms.Count * 2)];
            for (int q = 0; q < ms.Count; q++) unitStill[q] = StillUnit(ms[q]);
            // Б5: клетки леса рядом с бойцами — их деревья войдут в тела этого шага
            var map = geo?.Map; int forestId = Terrain.Id("forest"); int nt = 0;
            if (map != null && MR.TreesPerCell > 0)
            {
                treeCells ??= new HashSet<int>(); treeCells.Clear();
                foreach (var m in ms)
                    foreach (var man in m.Men)
                    {
                        if (!man.Alive) continue;
                        int cx = (int)(man.X / Terrain.CellM), cy = (int)(man.Y / Terrain.CellM);
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int x = cx + dx, y = cy + dy;
                                if (x < 0 || y < 0 || x >= map.W || y >= map.H) continue;
                                int cell = y * map.W + x;
                                if (map.T[cell] == forestId) treeCells.Add(cell);
                            }
                    }
                nt = treeCells.Count * MR.TreesPerCell;
            }
            nt += Obstacles.Count;
            long pt = Prof.Now();
            Bodies.TurnAxes(ms, dt, r);   // колонна в охвате разворачивается лицом к врагу постепенно (Г68), как фигурка
            int every = Math.Max(1, (int)Math.Round(MR.BalanceSec / dt));
            int n = 0;
            foreach (var m in ms)
            {
                if (m.Men.Count > 0 && m.Steps % every == 0) { Soldiers.Balance(m, r); Soldiers.Settle(m, r); }   // смыкание между колоннами (В14); обмен мест в стоящей колонне
                foreach (var s in m.Figs) { double hd = Soldiers.FigHeading(m, s), h = hd * Math.PI / 180; s.HdWas = s.Hd; s.Hc = Math.Cos(h); s.Hs = Math.Sin(h); s.Hd = hd; }
                foreach (var man in m.Men) if (man.Alive && man.Fig != null) n++;
            }

            Prof.Add(10, ref pt);
            // 1) якоря колонн
            foreach (var m in ms)
            {
                double amax = MoveSim.FigAccel(m, r) * dt; var F = m.Field;
                if (r.Men.WrapTrail) for (int fk = 0; fk < m.Figs.Count && fk < m.P.Figs.Count; fk++) m.Figs[fk].TrailDepth = m.P.Figs[fk].Depth;
                foreach (var s in m.Figs)
                {
                    double vmax = s.Vmax, dvx = s.Dvx, dvy = s.Dvy, dv = JsMath.Hypot(dvx, dvy);
                    if (dv > vmax) { dvx *= vmax / dv; dvy *= vmax / dv; }
                    double ax = dvx - s.AVx, ay = dvy - s.AVy, a = JsMath.Hypot(ax, ay);
                    if (a > amax) { ax *= amax / a; ay *= amax / a; }
                    double vx = s.AVx + ax, vy = s.AVy + ay;
                    // отстало большинство (бойцы застряли в толпе или в лесу) — якорь не быстрее них вдоль своего хода, иначе колонна
                    // растягивается на десятки метров; назад не прыгает (так было хуже: прыжок якоря — прыжок мест)
                    if (r.Men.LagMajorityHold && s.LagN * 2 > s.RefN && s.MenN > 0)
                    {
                        double vl = JsMath.Hypot(vx, vy);
                        if (vl > 1e-9) { double cap = Math.Max(r.Men.LagCrawlMps, (s.Vx * vx + s.Vy * vy) / vl); if (vl > cap) { vx *= cap / vl; vy *= cap / vl; } }
                    }
                    double nx = s.AX + vx * dt, ny = s.AY + vy * dt;
                    if (F != null && !MoveSim.Free(F, nx, ny) && MoveSim.Free(F, s.AX, s.AY))   // уже в непроходимом (поставлен на дом) — выходит
                    {
                        if (MoveSim.Free(F, nx, s.AY)) ny = s.AY;
                        else if (MoveSim.Free(F, s.AX, ny)) nx = s.AX;
                        else { nx = s.AX; ny = s.AY; }
                    }
                    bool held = false;
                    if (s.RefN > 0)
                    {
                        // где был бы якорь по бойцам на их местах (а не середина бойцов) — иначе колонна с бойцами только спереди
                        // (потери) или с лишними рядами сзади (перебор) сама себя тащит, а пересаживающиеся шагом держат её на месте
                        // отстало большинство (толпа не пускает) — якорь ждёт всех, а не бежит один: иначе колонна в охвате растягивается
                        // на десятки метров, бойцы гонятся за якорем сквозь схватку и мечутся
                        double bx = s.RefX, by = s.RefY;
                        // колонна на пути в охват или из него (сквозь свой строй) — манёвр, а не стена: якорь отрывается дальше,
                        // иначе колонна ползёт со скоростью, с какой бойцы догоняют якорь
                        double lead = Through(s) ? WrapLeadM : M.AnchorLeadM;
                        // Г144: колонна упёрлась во врага — якорь не уходит вперёд от бойцов: иначе места задних рядов въезжали в передних,
                        // прижатых к врагу, и вся колонна толкалась на месте
                        if (r.Men.FightLeadM >= 0 && !Through(s) && (s.Fighting || s.BlockedByEnemy)) lead = Math.Min(lead, r.Men.FightLeadM);
                        double ex = nx - bx, ey = ny - by, el = JsMath.Hypot(ex, ey);
                        if (el > lead) { nx = bx + ex * lead / el; ny = by + ey * lead / el; held = true; }
                    }
                    double avx = (nx - s.AX) / dt, avy = (ny - s.AY) / dt;
                    if (held)
                    {
                        // якорь держат бойцы: бойцам передаём только ту часть его хода, что идёт куда он сам хочет. Иначе петля:
                        // бойцов отжали назад — якорь за ними — бойцы прибавляют его ход к своему — колонна разгоняется прочь
                        double il = JsMath.Hypot(vx, vy), along = il > 1e-9 ? (avx * vx + avy * vy) / il : 0;
                        along = Math.Max(0, Math.Min(il, along));
                        avx = il > 1e-9 ? vx / il * along : 0; avy = il > 1e-9 ? vy / il * along : 0;
                    }
                    s.AVx = avx; s.AVy = avy; s.AX = nx; s.AY = ny;
                    // Г144 (проба): колонна в охвате идёт след в след за своей головой. След головы — ломаная от нынешней головы назад;
                    // в начале охвата — прямая вдоль колонны (места бойцов не прыгают). Место бойца — точка следа на его глубине
                    if (r.Men.WrapTrail && s.Wrap && !m.Fleeing)
                    {
                        // голова колонны — как у прямой колонны, уже стоящей курсом WH: якорь + полглубины по WH. Якорь идёт к месту у
                        // врага по прямой — голова идёт параллельно, без размаха при повороте оси колонны
                        double dep = s.TrailDepth > 0 ? s.TrailDepth : 8, wh = s.WH * Math.PI / 180, hx0 = s.AX + Math.Sin(wh) * dep / 2, hy0 = s.AY - Math.Cos(wh) * dep / 2;
                        if (s.TrailXs == null)
                        {
                            // начало следа — нынешняя колонна от хвоста к голове (по её курсу), потом — к новой голове
                            s.TrailXs = new List<double>(); s.TrailYs = new List<double>();
                            double ox = s.AX + s.Hs * dep / 2, oy = s.AY - s.Hc * dep / 2;
                            for (double q = dep + 4; q >= 0; q -= 0.5) { s.TrailXs.Add(ox - s.Hs * q); s.TrailYs.Add(oy + s.Hc * q); }
                        }
                        double lastX = s.TrailXs[s.TrailXs.Count - 1], lastY = s.TrailYs[s.TrailYs.Count - 1];
                        if ((lastX - hx0) * (lastX - hx0) + (lastY - hy0) * (lastY - hy0) > 0.25) { s.TrailXs.Add(hx0); s.TrailYs.Add(hy0); if (s.TrailXs.Count > 160) { s.TrailXs.RemoveAt(0); s.TrailYs.RemoveAt(0); } }
                        s.TrailHx = hx0; s.TrailHy = hy0;
                    }
                    else if (s.TrailXs != null) { s.TrailXs = null; s.TrailYs = null; }
                    bool mv = avx * avx + avy * avy > 0.25;
                    double tnow = m.Steps * dt;
                    // тронулась после стоянки не короче WaveAfterStopSec — волна; после рывка на миг — нет (иначе бой дёргал бы строй)
                    if (mv && !s.Moving) s.StartT = tnow - s.StopT >= r.Men.WaveAfterStopSec ? tnow : double.NegativeInfinity;
                    if (!mv && s.Moving) s.StopT = tnow;
                    s.Moving = mv;
                }
            }
            Prof.Add(11, ref pt);
            if (n == 0) { Finish(ms, dt, r, 0, geo); return; }

            // Г86: отряд вдали от врага и от других своих, не под стрелами, не бежит — его бойцы у своих мест идут одним телом
            var unitRigid = new bool[ms.Count];
            for (int i = 0; i < ms.Count; i++)
            {
                var a = ms[i];
                if (a.Fleeing || a.Men.Count == 0 || a.Now < a.UnderFireUntil) continue;
                double ra = JsMath.Hypot(a.P.Fp.Front, a.P.Fp.Depth) / 2; bool ok = true;
                for (int j = 0; j < ms.Count && ok; j++)
                {
                    if (j == i) continue;
                    var b = ms[j];
                    if (b.Figs.Count == 0) continue;
                    double d = JsMath.Hypot(a.P.X - b.P.X, a.P.Y - b.P.Y) - ra - JsMath.Hypot(b.P.Fp.Front, b.P.Fp.Depth) / 2;
                    if (d < (SameSide(a.P.U, b.P.U) ? MR.FarFriendM : MR.FarEnemyM)) ok = false;
                }
                // Г126: отряд стоит, а кто-то ещё идёт на своё место (пересадка) — жёстких нет: застывшие «где стоял» стеной не пускали идущих
                unitRigid[i] = ok && !a.Reforming && !a.Figs.Exists(f => f.Morph) && (a.Vs > 0.05 || a.SeekingN == 0) && !a.Reshaping && !a.CmdAway;   // Г136: перестраивается на ходу — тоже без жёстких   // Г123: колонны съезжаются — жёстких нет (жёсткие друг с другом не сталкиваются)   // перестраивается (узость, выбор построения Г101) — жёстких нет: вставшие на места стеной не пускали бы идущих
            }
            RigidUnits = 0; foreach (var ok in unitRigid) if (ok) RigidUnits++;
            RigidMen = 0;
            // 2) тела и желание каждого бойца
            if (tMan == null || tMan.Length < n + nt)
            {
                int cap = (n + nt) * 2;
                tMan = new Man[cap]; tMi = new int[cap]; tM = new Mover[cap];
                tUx = new double[cap]; tUy = new double[cap]; tHalf = new double[cap]; tRad = new double[cap]; tX0 = new double[cap]; tY0 = new double[cap];
                tDvx = new double[cap]; tDvy = new double[cap]; tVmax = new double[cap]; tCap = new double[cap]; tReach = new double[cap];
                tFlag = new byte[cap]; tBlocked = new int[cap]; tBlockedEnemy = new bool[cap]; tYield = new bool[cap]; tSamePush = new bool[cap]; tPushOther = new bool[cap]; tPx = new double[cap]; tPy = new double[cap]; tFree = new bool[cap]; gNext = new int[cap];
                tX = new double[cap]; tY = new double[cap]; tLx = new double[cap]; tLy = new double[cap]; tRigid = new bool[cap];
            }
            int c = 0; double maxBody = 0;
            double laF = M.LookAheadSec;
            for (int mi = 0; mi < ms.Count; mi++)
            {
                var m = ms[mi];
                if (m.Men.Count == 0) continue;
                var f = r.Map.Formation.TryGetValue(m.P.U.Type, out var ff) ? ff : r.Map.Formation["infantry"];
                bool horse = BattleMap.IsHorse(m.P.U), archer = m.P.U.Type == "archer";
                double rad = MR.BodyShare * Math.Min(f.PerMan, f.RankDepth), halfBase = Soldiers.BodyHalf(m, r, 1);   // Г87: k человек — капсула вдоль колонны (по людям тела)
                double time = m.Steps * dt;
                // Г81: отступающая пехота пятится лицом к врагу; конь назад не пятится — развернётся (Г94)
                bool retreating = m.Order != null && m.Order.Kind == OrderKind.Retreat && !m.Done, backing = !horse && retreating;
                double turn = (horse ? MR.HorseTurnDegPerSec : MR.FootTurnDegPerSec) * dt;
                double uBodyMax = MoveSim.BodyTop(m, r) * MR.BodyMaxK;   // Г118
                double backMax = horse ? MR.HorseBackMps : MR.FootBackMps, sideMax = horse ? MR.HorseSideMps : MR.FootSideMps;
                bool uRigid = unitRigid[mi]; int seeking = 0, away = 0;
                foreach (var man in m.Men)
                {
                    if (!man.Alive || man.Fig == null) continue;
                    var s = man.Fig;
                    bool down = man.DownLeft > 0;
                    if (down) man.DownLeft = Math.Max(0, man.DownLeft - dt);
                    double lx = man.Lx, ly = man.Ly, hu = man.Hu, half = halfBase + (man.Men - 1) * f.RankDepth / 2;
                    bool inForest = map != null && map.T[Math.Min(map.W * map.H - 1, Math.Max(0, (int)(man.Y / Terrain.CellM) * map.W + (int)(man.X / Terrain.CellM)))] == forestId;   // Б5: в лесу жёстких нет
                    // старт волной (Iron Kings): колонна тронулась — первыми те, чьи места ближе к цели хода (вперёд — передний ряд,
                    // задом или вбок — соответствующий край), каждый следующий ряд через WaveRowSec; ждущий стоит. Считать от ряда 0
                    // нельзя: на отступлении передний ряд врезался бы в ещё ждущие задние и толкотня отбрасывала его назад
                    bool waiting = false;
                    if (!m.Fleeing && s.Moving)
                    {
                        double al = Math.Max(1e-9, Math.Sqrt(s.AVx * s.AVx + s.AVy * s.AVy));
                        double ahead = ((lx * s.Hc - ly * s.Hs) * s.AVx + (lx * s.Hs + ly * s.Hc) * s.AVy) / al;   // место бойца впереди якоря по ходу, м
                        double wave = Math.Max(0, (f.Ranks * f.RankDepth / 2 - ahead) / f.RankDepth) * MR.WaveRowSec;
                        waiting = time - s.StartT < wave;
                    }
                    if (m.Fleeing)
                    {
                        // Г84: толпа рассыпается за FleeScatterMin…Max с — задний ряд бежит сразу, передний последним; до срока боец стоит,
                        // где стоял (передние ещё держат строй), потом места толпы расходятся плавно
                        double scatter = MR.FleeScatterMin + (MR.FleeScatterMax - MR.FleeScatterMin) * hu;
                        double release = m.FleeSince + scatter * (1 - (man.Row + 0.5) / Math.Max(1, f.Ranks));
                        double ramp = Js.Clamp((m.Now - release) / MR.FleeScatterRampSec, 0, 1);
                        if (ramp <= 0) waiting = true;
                        double sp = 1 + (MR.FleeSpread - 1) * ramp;
                        lx *= sp; ly *= sp;
                        lx += Math.Sin(time * 2 * Math.PI / (2 + hu) + hu * 6.283) * MR.FleeWanderM * ramp;
                    }
                    // Г123, дуги: место бойца отходит в сторону по его положению вдоль пути — шеренга за шеренгой, след в след
                    double arc = m.Fleeing || s.Wrap ? 0 : MoveSim.ArcOffset(m, s, man.Lx, man.Ly) - s.ArcX;
                    bool arcMoves = Math.Abs(arc - man.ArcWas) > 1e-4; man.ArcWas = arc; lx += arc;
                    double hx = s.AX + lx * s.Hc - ly * s.Hs, hy = s.AY + lx * s.Hs + ly * s.Hc;
                    bool spot = man.SpotOn && !m.Fleeing && double.IsNaN(man.PostX);   // Г136: место вне строя — в осях отряда
                    if (spot) m.P.ToWorld(man.SpotX, man.SpotY, out hx, out hy);
                    bool trailing = false; double trailPh = double.NaN;
                    if (!spot && s.TrailXs != null && s.Wrap && !m.Fleeing)
                    {
                        // точка следа головы на глубине бойца (ly — вглубь от середины колонны) и поперёк следа на lx
                        double tw = Math.Max(0, ly + (s.TrailDepth > 0 ? s.TrailDepth : 8) / 2), px = s.TrailHx, py = s.TrailHy, tx = s.Hs, ty = -s.Hc;
                        for (int q = s.TrailXs.Count - 1; q >= 0 && tw > 1e-9; q--)
                        {
                            double ex = s.TrailXs[q] - px, ey = s.TrailYs[q] - py, el = Math.Sqrt(ex * ex + ey * ey);
                            if (el < 1e-9) continue;
                            tx = -ex / el; ty = -ey / el;   // касательная — к голове
                            if (el >= tw) { px += ex / el * tw; py += ey / el * tw; tw = 0; break; }
                            px = s.TrailXs[q]; py = s.TrailYs[q]; tw -= el;
                        }
                        if (tw > 1e-9) { px -= tx * tw; py -= ty * tw; }   // след короче колонны — дальше по прямой
                        hx = px - ty * lx; hy = py + tx * lx;   // вправо от хода: (−ty, tx)
                        trailing = true; trailPh = MoveSim.HeadingOf(tx, ty) * Math.PI / 180;   // тело — вдоль следа
                        // место — в осях колонны от якоря: по нему же считается, «где был бы якорь по бойцам» (RefX, RefY)
                        { double ddx = hx - s.AX, ddy = hy - s.AY; lx = ddx * s.Hc + ddy * s.Hs; ly = -ddx * s.Hs + ddy * s.Hc; }
                    }
                    // Б5: место в непроходимом (хвост колонны в доме, в воде) — ближайшая точка ближайшей проходимой клетки: боец не лезет
                    // в стену и не стоит в доме, куда его поставили
                    var Fm = m.Field;
                    if (Fm != null && !MoveSim.Free(Fm, hx, hy))
                    {
                        int pc = Fm.NearestPassableCached(Fm.CellOf(hx, hy));
                        if (pc >= 0)
                        {
                            var cc = Fm.CenterOf(pc); double hw = Fm.CellW / 2 - rad, hh = Fm.CellH / 2 - rad;
                            hx = Math.Max(cc.x - hw, Math.Min(cc.x + hw, hx)); hy = Math.Max(cc.y - hh, Math.Min(cc.y + hh, hy));
                        }
                    }
                    if (!double.IsNaN(man.PostX)) { hx = man.PostX; hy = man.PostY; }   // Г108: пост (поединок) — вместо места в строю
                    // Г138 (Д9): заход сбоку — место бойца у бока врага, занятого его товарищем: под прямым углом к линии «враг — его противник»
                    bool helping = false;
                    {
                        var hp = man.Help;
                        if (hp != null && hp.Alive && hp.Foe != null && hp.Foe.Alive && !m.Fleeing && !retreating && double.IsNaN(man.PostX))
                        {
                            double fx = hp.Foe.X - hp.X, fy = hp.Foe.Y - hp.Y, fl = Math.Sqrt(fx * fx + fy * fy);
                            if (fl > 1e-6) { hx = hp.X - fy / fl * man.HelpSide * man.HelpR; hy = hp.Y + fx / fl * man.HelpSide * man.HelpR; helping = true; }
                        }
                    }
                    // выпады (Г78): у кого свой противник (Б2) — к нему; передние бьющейся колонны без него — к врагу колонны.
                    // Отступающий (Г81) не выпадает: шаг к врагу — это упор в него, и отряд сам себя держал бы в схватке
                    var foe = man.Foe;
                    if (!m.Fleeing && !retreating && (foe != null && foe.Alive || s.Fighting && man.Row == 0))
                    {
                        double lunge = (horse ? MR.HorseLungeK : 1) * (MR.LungeM + (MR.Pairs ? 0 : MR.LungeAmpM * Math.Sin(time * 2 * Math.PI / MR.LungeSec + hu * 6.283)));   // конь всем телом не выпадает
                        double ux = s.FightX, uy = s.FightY;
                        if (foe != null && foe.Alive)
                        {
                            double fx = foe.X - man.X, fy = foe.Y - man.Y, fl = JsMath.Hypot(fx, fy);
                            if (fl > 1e-9) { ux = fx / fl; uy = fy / fl; }
                        }
                        hx += ux * lunge; hy += uy * lunge;
                    }
                    // Г138, кружение пары (В21): двое пеших, что бьются друг с другом, ходят по дуге вокруг общей середины — место каждого
                    // поворачивается вокруг середины между ним и противником на один и тот же угол (качается плавно, у каждой пары свой
                    // ритм). Только в малых отрядах (CircleMaxMen): в плотной линии соседям тесно
                    if (MR.Pairs && MR.CircleDeg > 0 && foe != null && foe.Alive && foe.Foe == man && !horse && !m.Fleeing && !retreating && man.DownLeft <= 0 && foe.DownLeft <= 0
                        && double.IsNaN(man.PostX) && (MR.CircleMaxMen <= 0 || m.AliveMen <= MR.CircleMaxMen))
                    {
                        int ia = Math.Min(man.Id, foe.Id), ib = Math.Max(man.Id, foe.Id);
                        double per = MR.CircleSec * (0.7 + 0.6 * MoveSim.Hash01(ia, ib, 31)), p1 = 6.283185 * MoveSim.Hash01(ia, ib, 32), p2 = 6.283185 * MoveSim.Hash01(ia, ib, 33);
                        double th = MR.CircleDeg * Math.PI / 180 * (0.55 * Math.Sin(6.283185 * m.Now / per + p1) + 0.45 * Math.Sin(6.283185 * m.Now / (per * 2.7) + p2));
                        double mx = (hx + foe.X) / 2, my = (hy + foe.Y) / 2, rx = hx - mx, ry = hy - my, cth = Math.Cos(th), sth = Math.Sin(th);
                        hx = mx + rx * cth - ry * sth; hy = my + rx * sth + ry * cth;
                    }
                    double cx = (hx - man.X) / MR.Tau, cy = (hy - man.Y) / MR.Tau;
                    // отступающий (Г81) к врагу не шагает, даже если место чуть впереди (якорь ушёл за выпадами): шаг к врагу —
                    // упор в него, и отряд держал бы сам себя в схватке
                    if (retreating && s.Fighting) { double ad = cx * s.FightX + cy * s.FightY; if (ad > 0) { cx -= ad * s.FightX; cy -= ad * s.FightY; } }
                    // В14: новое или далёкое место — шагом или трусцой сверх хода колонны
                    double far = JsMath.Hypot(hx - man.X, hy - man.Y);
                    if (man.Reseat && far > MR.ReseatM) seeking++;
                    if (far > r.Command.AwayM) away++;
                    man.Passing = (man.Guard || man == m.CommanderMan) && far > r.Command.PassM && !m.InMelee && !m.Fleeing;
                    // к месту напрямик не пройти (строй сложился у моста, а боец за водой) — по карте направлений отряда,
                    // как шла фигурка (MoveSim.Desire); проверка — раз в ViaEvery шагов, у каждого бойца в свой шаг
                    var F = m.Field;
                    if (F != null && far > 2 && (m.Steps + man.Id) % ViaEvery == 0)
                    {
                        man.ViaX = double.NaN;
                        if (MoveSim.Free(F, man.X, man.Y) && double.IsInfinity(F.SegmentCost(man.X, man.Y, hx, hy)))
                        {
                            // Г111 п.5: в обход — к своему месту в строю (поиск в окне), а не к цели отряда, куда ведёт вся карта
                            int from = F.CellOf(man.X, man.Y), next = M.ViaToHome ? F.LocalStep(from, F.CellOf(hx, hy), 12) : -1;
                            if (next < 0) next = F.Next(from);
                            if (next >= 0) { var cc = F.CenterOf(next); man.ViaX = cc.x; man.ViaY = cc.y; }
                        }
                    }
                    else if (far <= 2) man.ViaX = double.NaN;
                    if (!double.IsNaN(man.ViaX))
                    {
                        double ex = man.ViaX - man.X, ey = man.ViaY - man.Y, el = Math.Max(1e-9, JsMath.Hypot(ex, ey)), vv = Math.Max(s.Vmax, MR.WalkMin);
                        cx = ex / el * vv - s.AVx; cy = ey / el * vv - s.AVy;
                    }
                    // шагом — только на новое место после потерь (Reseat ставит раскладка, В14); перестроение строя и отставание —
                    // в полную силу: мгновенного подтягивания у тел нет, так что «далёкий — трусцой» тут не нужен
                    // колонна в охвате идёт к своему месту у врага — бойцы бегут с ней, пересадка шагом тут не к месту: якорь
                    // впереди на AnchorLeadM, и «далеко от места» не кончалось бы, пока колонна идёт
                    if (!man.Reseat || m.Fleeing) man.Shifted = false;
                    if (man.Reseat && (s.Wrap && !(MR.ReseatInFight && man.Shifted && BattleMap.IsHorse(m.P.U)) || s.Returning)) man.Reseat = false;   // Г144: конь, сдвинутый цепочкой (Soldiers.Cascade), идёт в соседнюю колонну шагом и в схватке; пехоте нельзя — потери стола Г62 падают до −14 %
                    if (man.Reseat)
                    {
                        if (far < MR.ReseatM / 2) man.Reseat = false;
                        else
                        {
                            double lim = m.Fleeing || far > MR.ReseatRunM ? MR.ReseatRunMps : MR.ReseatMps, cc = Math.Sqrt(cx * cx + cy * cy);
                            if (cc > lim) { cx *= lim / cc; cy *= lim / cc; }
                        }
                    }
                    // Г86: одним телом с колонной — замораживается там, где стоит (сдвиг от якоря в осях колонны), без прыжка на место;
                    // место догонит, когда оттает. Курс — по Г94, как у всех
                    bool atHome = far < MR.RigidSnapM && (F == null || MoveSim.Free(F, hx, hy));
                    bool rigid = uRigid && atHome && !helping && !s.Fighting && !s.Wrap && !s.Morph && !arcMoves && !spot && !trailing && !s.Returning && !man.Reseat && !down && !waiting && !man.Thaw && !inForest && double.IsNaN(man.PostX)
                        // Г118: одним телом — только когда тело уже идёт со скоростью якоря и колонна не поворачивает: иначе тело разом
                        // принимало ход якоря (22 → 1 м/с за кадр), а при повороте колонны задние тела метались вбок со скоростью колонны × глубина
                        && JsMath.Hypot(man.Vx - s.AVx, man.Vy - s.AVy) <= MR.RigidSnapMps && (double.IsNaN(s.HdWas) || Math.Abs(MoveSim.AngleDiff(s.HdWas, s.Hd)) <= MR.RigidTurnDegPerSec * dt);
                    man.Thaw = false;
                    if (rigid)
                    {
                        // сдвиг — от якоря до его хода в этом шаге (якорь уже сдвинут на AV·dt): иначе боец на шаг застывал бы на месте
                        if (!man.WasRigid) { double dx = man.X - (s.AX - s.AVx * dt), dy = man.Y - (s.AY - s.AVy * dt); man.RLx = dx * s.Hc + dy * s.Hs; man.RLy = -dx * s.Hs + dy * s.Hc; }
                        // замороженная точка должна быть на суше (место — рядом, но не то же)
                        if (F != null && !MoveSim.Free(F, s.AX + man.RLx * s.Hc - man.RLy * s.Hs, s.AY + man.RLx * s.Hs + man.RLy * s.Hc)) rigid = false;
                        else { lx = man.RLx; ly = man.RLy; cx = 0; cy = 0; }
                    }
                    man.WasRigid = rigid;
                    double vx = s.AVx + cx, vy = s.AVy + cy, vmax = Math.Max(s.Vmax, MR.WalkMin) * (s.Wrap && !s.Fighting ? MR.WrapMenSpeedK : MR.SpeedK), v = JsMath.Hypot(vx, vy);   // Г111 п.7: в охват бойцы не обгоняют якорь
                    vmax = Math.Min(vmax, uBodyMax);   // Г118: не быстрее своей наибольшей
                    if (v > vmax) { vx *= vmax / v; vy *= vmax / v; v = vmax; }
                    if (waiting) { vx = 0; vy = 0; v = 0; }
                    // Г94: курс тела — к нужному не быстрее turn за шаг; вбок и назад относительно курса — медленно. Колонна стоит, боец
                    // у места — переступает (конь вбок и назад как пеший), не разворачиваясь: иначе пробка у мест не рассасывается
                    bool standing = !m.Fleeing && !s.Moving && far <= MR.StandShuffleM;
                    double want;
                    if (m.Fleeing) want = v > 0.5 ? MoveSim.HeadingOf(vx, vy) : man.Facing;
                    else if (foe != null && foe.Alive)
                    {
                        want = MoveSim.HeadingOf(foe.X - man.X, foe.Y - man.Y);
                        // Г144 (проба): конь в рубке не разворачивается к противнику поперёк своей колонны — не дальше HorseFoeFaceDeg от её
                        // курса: длинное тело, крутясь на месте, задевало соседей по строю
                        if (horse && MR.HorseFoeFaceDeg > 0)
                        {
                            double off = MoveSim.AngleDiff(s.Hd, want);
                            if (Math.Abs(off) > MR.HorseFoeFaceDeg) want = MoveSim.Norm(s.Hd + Math.Sign(off) * MR.HorseFoeFaceDeg);
                        }
                    }
                    else if (waiting) want = man.Facing;   // ждёт своей очереди — стоит как стоял
                    else if (man.Vx * man.Vx + man.Vy * man.Vy > MR.FaceMoveMps * MR.FaceMoveMps && Math.Abs(MoveSim.AngleDiff(man.Facing, s.Hd)) > 20 && !(far > MR.FaceMoveM || v > MR.FaceMoveMps))
                    {
                        // у места, но ещё идёт (не толкотня — быстрее FaceMoveMps) не по курсу строя: сперва тормозит, держа курс,
                        // развернётся, сбавив ход (Г94); при толкотне доворот не ждёт — иначе в плотном строю не развернуться
                        want = man.Facing; vx = 0; vy = 0; v = 0;
                    }
                    else if (!backing && ((far > MR.FaceMoveM || v > MR.FaceMoveMps) && !standing || man.Vx * man.Vx + man.Vy * man.Vy > MR.FaceMoveMps * MR.FaceMoveMps))
                    {
                        // по ходу. Ещё бежит, а хочет стоять или назад от своего хода — сперва тормозит, глядя по своему ходу, потом
                        // разворачивается: иначе конь на скаку смотрел бы уже назад, а нёсся вперёд — «задом»
                        bool braking = man.Vx * man.Vx + man.Vy * man.Vy > MR.FaceMoveMps * MR.FaceMoveMps && (v < 0.5 || vx * man.Vx + vy * man.Vy < 0);
                        want = braking ? MoveSim.HeadingOf(man.Vx, man.Vy) : MoveSim.HeadingOf(vx, vy);
                    }
                    else want = double.IsNaN(man.PostFacing) ? s.Hd : man.PostFacing;   // Г108: на посту смотрит, куда велено
                    double dh = MoveSim.AngleDiff(man.Facing, want);
                    man.Facing = MoveSim.Norm(Math.Abs(dh) <= turn ? want : man.Facing + Math.Sign(dh) * turn);
                    double fh = man.Facing * Math.PI / 180, ufx = Math.Sin(fh), ufy = -Math.Cos(fh);
                    double fwd = vx * ufx + vy * ufy, side = -vx * ufy + vy * ufx;   // вперёд и вправо (вправо — (−ufy, ufx))
                    double back = backing ? vmax : standing ? Math.Max(backMax, MR.StandBackMps) : backMax, sideLim = standing ? Math.Max(sideMax, MR.FootSideMps) : sideMax;
                    if (inForest) { back = Math.Max(back, MR.FootBackMps); sideLim = Math.Max(sideLim, MR.FootSideMps); }   // Б5: в лесу конь переступает между стволами, как пеший
                    if (fwd < -back) fwd = -back;
                    if (side > sideLim) side = sideLim; else if (side < -sideLim) side = -sideLim;
                    vx = ufx * fwd - ufy * side; vy = ufy * fwd + ufx * side;
                    if (down) { vx = 0; vy = 0; }   // лежит: не идёт (Г90)
                    tMan[c] = man; tMi[c] = mi; tM[c] = m; tLx[c] = lx; tLy[c] = ly; tRigid[c] = rigid; if (rigid) RigidMen++;
                    // капсула коня для толкотни лежит вдоль колонны (бегущего — по курсу): развернуть разом длинные тела в плотном
                    // строю — значит раскидать соседей; курс тела (Г94) — для хода и рисунка
                    double ph = !double.IsNaN(trailPh) ? trailPh : m.Fleeing || inForest || horse && (M.HorseBodyOwnCourse || M.HorseBodyOwnCourseInMelee && m.FightsHorse && (man.Foe != null || s.Fighting)) ? fh : s.Hd * Math.PI / 180;   // Б5: в лесу — по своему курсу: иначе конь не повернётся между стволами
                    // графика 14.10.2026 (рывок вбок в миг сшибки, 0.3.15): капсула коня — по колонне или по своему курсу (в рубке с конницей,
                    // в лесу); переключалась разом у сотен коней — рисуемый по ней конь «прыгал» на 45–90°. Теперь доворачивается к нужной
                    // не быстрее поворота тела (Men.BodyAxisTurnDegPerSec)
                    if (man.BodyFacingSet && MR.BodyAxisTurnDegPerSec > 0)
                    {
                        double want0 = ph * 180 / Math.PI, dh0 = MoveSim.AngleDiff(man.BodyFacing, want0), lim = MR.BodyAxisTurnDegPerSec * dt;
                        if (Math.Abs(dh0) > lim) ph = MoveSim.Norm(man.BodyFacing + Math.Sign(dh0) * lim) * Math.PI / 180;
                    }
                    man.BodyFacingSet = true;
                    tUx[c] = Math.Sin(ph); tUy[c] = -Math.Cos(ph); tHalf[c] = half; tRad[c] = rad; man.BodyFacing = ph * 180 / Math.PI;
                    tX0[c] = man.X; tY0[c] = man.Y; tX[c] = man.X; tY[c] = man.Y; tDvx[c] = vx; tDvy[c] = vy; tVmax[c] = vmax; tYield[c] = false; tSamePush[c] = false; tPushOther[c] = false; tPx[c] = 0; tPy[c] = 0; tFree[c] = !inForest && !man.Reseat && !Through(s);
                    // расталкивание — не быстрее PushMaxMps, как бы ни был скор сам боец: иначе конь на полном ходу, врезавшись,
                    // отлетал на 2,8 м за шаг — рывок
                    tCap[c] = Math.Min(Math.Max(vmax, 1), MR.PushMaxMps) * dt * M.PushSpeedK;
                    if (!m.ChargeReady) man.Knocks = 0;   // натиска нет — счёт сбитых заново
                    // вламывается передний ряд колонны (Г90: на 1–2 шеренги — колонной, а не каждый конь по своей паре: иначе задние
                    // ряды брали бы шеренгу за шеренгой и прошли строй насквозь); задние — за ним, у стены
                    bool charge = horse && m.ChargeReady && !m.Fleeing && man.Row == 0 && man.Knocks < MR.ChargeKnocks && man.Vx * man.Vx + man.Vy * man.Vy >= MR.ChargeMinMps * MR.ChargeMinMps;
                    tFlag[c] = (byte)((archer ? 1 : 0) | (Through(s) ? 8 : 0) | (charge ? 16 : 0) | (down ? 32 : 0) | (horse ? 64 : 0) | (waiting ? 128 : 0)); tBlocked[c] = 0; tBlockedEnemy[c] = false;
                    // конь смотрит дальше на длину острия пики — иначе медленно подходя, острий не видел бы (Г90)
                    tReach[c] = half + rad + Math.Max(JsMath.Hypot(vx, vy), JsMath.Hypot(man.Vx, man.Vy)) * laF + M.MenYieldM + (horse ? MR.PikeTipM : 0);
                    if (half + rad > maxBody) maxBody = half + rad;
                    c++;
                }
                m.SeekingN = seeking; m.AwayN = away;
            }

            // Б5: деревья — неподвижные тела после бойцов (индексы c…ct): в сетках взгляда и толкотни, в счёте бойцов — нет
            int ct = c;
            if (nt > 0)
            {
                if (treeXs == null || treeXs.Length < MR.TreesPerCell) { treeXs = new double[Math.Max(16, MR.TreesPerCell)]; treeYs = new double[treeXs.Length]; }
                foreach (int cell in treeCells)
                {
                    int k = Terrain.Trees(map, cell, r, treeXs, treeYs);
                    for (int t = 0; t < k; t++)
                    {
                        tX[ct] = tX0[ct] = treeXs[t]; tY[ct] = tY0[ct] = treeYs[t]; tRad[ct] = MR.TreeRadiusM; tHalf[ct] = 0; tUx[ct] = 1; tUy[ct] = 0;
                        tFlag[ct] = 0; tRigid[ct] = true; tMi[ct] = -3; tM[ct] = null; tMan[ct] = null; tBlocked[ct] = 0; tBlockedEnemy[ct] = false;
                        tReach[ct] = MR.TreeRadiusM; tVmax[ct] = 0; tCap[ct] = 0; tDvx[ct] = 0; tDvy[ct] = 0; tLx[ct] = 0; tLy[ct] = 0;
                        ct++;
                    }
                }
                if (MR.TreeRadiusM > maxBody) maxBody = MR.TreeRadiusM;
            }
            foreach (var (ox, oy, orad) in Obstacles)
            {
                // Г108: круг поединка — как ствол, только большой и держит и коней
                tX[ct] = tX0[ct] = ox; tY[ct] = tY0[ct] = oy; tRad[ct] = orad; tHalf[ct] = 0; tUx[ct] = 1; tUy[ct] = 0;
                tFlag[ct] = 0; tRigid[ct] = true; tMi[ct] = -4; tM[ct] = null; tMan[ct] = null; tBlocked[ct] = 0; tBlockedEnemy[ct] = false;
                tReach[ct] = orad; tVmax[ct] = 0; tCap[ct] = 0; tDvx[ct] = 0; tDvy[ct] = 0; tLx[ct] = 0; tLy[ct] = 0;
                ct++;
                if (orad > maxBody) maxBody = orad;
            }
            Prof.Add(12, ref pt);
            var amaxOf0 = new double[ms.Count];
            for (int q = 0; q < ms.Count; q++) amaxOf0[q] = MR.AccelK * MoveSim.FigAccel(ms[q], r);   // Г122: разгон отряда, м/с²
            // 3) взгляд вперёд — с бойцами чужих отрядов: каждый смотрит на свой ход вперёд (кто быстрее — увидит сам).
            // Клетки, где только свои, пропускаются целиком — в глубине строя взгляд вперёд ничего не стоит
            Grid(ct, Cell);
            Coarse(ct);
            for (int i = 0; i < c; i++)
            {
                if (tRigid[i]) continue;   // Г86: на жёстком месте — ни на кого не смотрит
                double reach = tReach[i] + maxBody, xi = tX[i], yi = tY[i]; int own = tMi[i];
                if (OnlyOwn(xi, yi, reach, own)) continue;   // в округе — только свои: взгляд вперёд не нужен
                Prof.N[5]++; long seen = 0;
                int cx0 = Math.Max(0, (int)((xi - reach - gx0) / gCell)), cx1 = Math.Min(gW - 1, (int)((xi + reach - gx0) / gCell));
                int cy0 = Math.Max(0, (int)((yi - reach - gy0) / gCell)), cy1 = Math.Min(gH - 1, (int)((yi + reach - gy0) / gCell));
                for (int cy = cy0; cy <= cy1; cy++)
                    for (int cx = cx0; cx <= cx1; cx++)
                    {
                        int k = cy * gW + cx, o = gOwner[k];
                        if (o == -1 || o == own) continue;
                        for (int j = gHead[k]; j >= 0; j = gNext[j])
                        {
                            if (tMi[j] == own) continue;
                            // сблизиться за взгляд могут лишь те, кто сейчас не дальше суммы досягаемостей (тела + ход за взгляд + зазор)
                            double ddx = tX[j] - xi, ddy = tY[j] - yi, rr = tReach[i] + tReach[j];
                            if (ddx * ddx + ddy * ddy > rr * rr) continue;
                            seen++;
                            var rel = RelOf(i, j);
                            if (rel == Rel.Ghost)
                            {
                                // сквозь своего — на половине хода; Г118: но не сквозь того, кто идёт туда же и не медленнее (отставшие шли толпой,
                                // накрывая друг друга, и все — на половине хода навсегда)
                                if (Dist(i, xi, yi, j, tX[j], tY[j], out _, out _) < 0)
                                {
                                    double vi2 = tDvx[i] * tDvx[i] + tDvy[i] * tDvy[i], dot = tDvx[i] * tDvx[j] + tDvy[i] * tDvy[j];
                                    bool along = vi2 > 1 && dot > 0.5 * vi2 && tDvx[j] * tDvx[j] + tDvy[j] * tDvy[j] >= 0.5 * vi2;
                                    if (!along) tFlag[i] |= 2;
                                }
                                continue;
                            }
                            if (rel == Rel.Tree)
                            {
                                if (tMi[j] == -4 && tMan[i] != null && tMan[i].InDuel) continue;   // Г108: полководец идёт в круг поединка, не обтекает его
                                // дерево (Б5): шаг, что ведёт в ствол, убирается — боец обтекает его; упором не считается
                                double dT = Dist(i, xi + tDvx[i] * MR.TreeLookSec, yi + tDvy[i] * MR.TreeLookSec, j, tX[j], tY[j], out double tnx, out double tny);
                                if (dT < M.MenYieldM) Yield(i, tnx, tny, j, false, false);
                                continue;
                            }
                            bool enemy = rel == Rel.Enemy;
                            if (enemy && (tFlag[i] & 16) != 0 && (tFlag[j] & 64) == 0) continue;   // натиск (Г90): пешему не уступает
                            double la = enemy ? M.EnemyLookAheadSec : laF;
                            double ax = xi + tDvx[i] * la, ay = yi + tDvy[i] * la, bx = tX[j] + tDvx[j] * la, by = tY[j] + tDvy[j] * la;
                            double d = Dist(i, ax, ay, j, bx, by, out double nx, out double ny);   // n — от j к i
                            double yieldM = M.MenYieldM;
                            if (enemy && (tFlag[i] & 64) != 0 && PikeAt(j, i))
                            {
                                // пики во фронт — конь встаёт у острия (Г90): у острия гасит свой ход к пикинёру разом, а не тормозит
                                yieldM += MR.PikeTipM;
                                double d0 = Dist(i, xi, yi, j, tX[j], tY[j], out double qx, out double qy);
                                var hm = tMan[i]; double ap = hm.Vx * qx + hm.Vy * qy;   // q — от пикинёра к коню
                                if (d0 < MR.PikeTipM + M.MenYieldM && ap < 0) { hm.Vx -= ap * qx; hm.Vy -= ap * qy; }
                            }
                            if (d >= yieldM) continue;
                            if (!enemy && tFriendSoft && unitStill[tMi[j]] && !unitStill[tMi[i]])
                            {
                                // Г111 п.2: идущий сквозь стоящий свой строй не уступает — просачивается на половине хода (как сквозь свой, Г56)
                                tFlag[i] |= 2;
                                continue;
                            }
                            if (enemy || !First(ms, i, j, ax, ay, bx, by, dt, M)) Yield(i, nx, ny, j, enemy);
                        }
                    }
                Prof.N[6] += seen;
            }

            // Г122: свой конь впереди по отряду — задний загодя подравнивает ход под него, держа зазор HorseGapM: смотрит на свой тормозной
            // путь (ход² / 2 разгона), не толкается и не влетает в очередь у прохода (взгляд выше — только на чужих)
            if (MR.HorseGapM > 0)
            {
                // 13.10.2026 (Г127 п.1): передний — только в своей колонне: перебор её бойцов, а не сетки в радиусе тормозного пути
                // (до 50 м — тысячи соседей на коня; счёт хода на 33 тыс. бойцов вырос с 37 до 65 с)
                colOf ??= new Dictionary<FigState, List<int>>();
                if (colOf.Count > 4 * c + 1024) colOf.Clear();   // колонны прошлых боёв не копятся
                foreach (var l in colOf.Values) l.Clear();
                for (int i = 0; i < c; i++)
                {
                    if ((tFlag[i] & 64) == 0 || tMan[i].Fig == null) continue;
                    if (!colOf.TryGetValue(tMan[i].Fig, out var l)) colOf[tMan[i].Fig] = l = new List<int>();
                    l.Add(i);
                }
                for (int i = 0; i < c; i++)
                {
                    if (tRigid[i] || (tFlag[i] & 64) == 0 || tM[i].Fleeing || tMan[i].Foe != null || (tFlag[i] & 16) != 0 || tMan[i].Fig == null) continue;
                    double vx = tDvx[i], vy = tDvy[i], vl = Math.Sqrt(vx * vx + vy * vy);
                    if (vl < 1) continue;
                    double ux = vx / vl, uy = vy / vl, acc = amaxOf0[tMi[i]];
                    double xi = tX[i], yi = tY[i];
                    double allow = vl;
                    foreach (int j in colOf[tMan[i].Fig])
                    {
                        if (j == i) continue;
                        double ex = tX[j] - xi, ey = tY[j] - yi, along = ex * ux + ey * uy;
                        if (along <= (MR.HorseFrontStrict ? tHalf[i] + tHalf[j] : 0)) continue;   // уступает только задний; сосед по шеренге рядом (на ходу наискось чуть впереди) — не передний
                        double side = Math.Abs(-ex * uy + ey * ux);
                        if (side > tRad[i] + tRad[j] + MR.HorseGapM) continue;   // не на пути: сбоку — по ширине коней
                        double gap = along - (tHalf[i] + tRad[i] + tHalf[j] + tRad[j]) - MR.HorseGapM;   // свободно до зазора
                        double vj = Math.Max(0, tDvx[j] * ux + tDvy[j] * uy);
                        // не быстрее, чем успеет затормозить до хода переднего на этом пути
                        double a = Math.Sqrt(vj * vj + 2 * Math.Max(0.5, acc) * Math.Max(0, gap));
                        if (a < allow) allow = a;
                    }
                    if (allow < vl) { double k = allow / vl; tDvx[i] *= k; tDvy[i] *= k; }
                }
            }
            // Проба (Алекс 13.10.2026, «свой ИИ у каждого»): конь заранее расходится со своими — по желаемым скоростям прикидывает,
            // сойдётся ли с соседом ближе суммы тел за HorseAvoidSec, и меняет свою скорость на свою долю (HorseAvoidShare), чтобы разойтись.
            // Только свои и союзники на ходу (во врага в рубке и натиске — касание нужно); идущие рядом той же скоростью — без поправки
            // Г144, правило 2 («рефлекс пешехода»): боец вне боя не сближается со своим по отряду быстрее, чем успеет затормозить.
            // Скорость сближения с соседом (по линии между телами) — не больше √(2·тормоз·зазор) + OwnPassMps; лишнее гасится только по
            // этой линии, так что боец не встаёт, а обтекает соседа сбоку. Вплотную — протискивается не быстрее OwnPassMps (мягкий толчок
            // разводит остальное). Жёсткие («одним телом») ни на кого не смотрят, но другие смотрят на них
            // Г144, правило 4 («дистанция удара»; Алекс 29.11.2026 по ролику Iron Kings: «видеть, как бойцы ведут бой» — пары на дистанции
            // оружия, строи не перемешаны). Боец не подходит к врагу ближе EnemyStandM (зазор между телами) и не идёт на него быстрее,
            // чем успеет встать: ход к врагу гасится по линии между телами. Враги стоят плотнее двух таких зазоров — между ними не
            // пройти, линии держатся и не входят друг в друга. Вламывается только натиск (конь в разбеге); бегущие и лежачие — не в счёт
            // Г138 (Г145, Д5): в паре между ударами — зазор PairGapM между телами; в удар боец шагает к цели на StepInM за StepInSec до
            // касания и отходит за StepBackSec после. Шаг — настоящий ход тела (рисунку отдельного смещения не нужно)
            double standM = MR.Pairs ? MR.PairGapM : MR.EnemyStandM;
            if (standM > 0)
            {
                double maxStand = standM; if (MR.Pairs) foreach (var mv in ms) if (mv.PairGap > maxStand) maxStand = mv.PairGap;
                double zoc = maxStand + MR.EnemyStandSlowM;
                for (int i = 0; i < c; i++)
                {
                    if (tRigid[i] || tM[i].Fleeing || (tFlag[i] & (16 | 32)) != 0) continue;
                    double vx = tDvx[i], vy = tDvy[i], lunge = 0;
                    var mn = tMan[i];
                    // конь на скаку у врага не встаёт: вламывается телом (Г90), как и раньше
                    if (MR.GallopNoStand && (tFlag[i] & 64) != 0 && mn.Vx * mn.Vx + mn.Vy * mn.Vy >= MR.ChargeMinMps * MR.ChargeMinMps) continue;
                    if (MR.Pairs && MR.StepInM > 0 && !double.IsNaN(mn.StT0) && mn.StTarget != null && mn.StTarget.Alive)
                    {
                        double now = tM[i].Now, lx = mn.StTarget.X - tX[i], ly = mn.StTarget.Y - tY[i], ll = Math.Sqrt(lx * lx + ly * ly);
                        // Д6: шаг в удар у бойца с коротким оружием против длинного длиннее — под копьё и обратно
                        double stM = mn.StStep > 0 ? mn.StStep : MR.StepInM, stIn = mn.StStepSec > 0 ? mn.StStepSec : MR.StepInSec, stBack = mn.StBackSec > 0 ? mn.StBackSec : MR.StepBackSec;
                        if (ll > 1e-6 && ll < 6 + stM)
                        {
                            if (now >= mn.StT1 - stIn && now < mn.StT1) { double v = stM / stIn; vx += lx / ll * v; vy += ly / ll * v; lunge = stM; }
                            else if (now >= mn.StT1 && now < mn.StT1 + stBack) { double v = stM / stBack; vx -= lx / ll * v; vy -= ly / ll * v; lunge = stM * (1 - (now - mn.StT1) / stBack); }
                        }
                    }
                    if (vx * vx + vy * vy < 1e-4) { tDvx[i] = vx; tDvy[i] = vy; continue; }
                    double xi = tX[i], yi = tY[i], reach = tRad[i] + tHalf[i] + maxBody + zoc; int own = tMi[i];
                    if (OnlyOwn(xi, yi, reach, own)) continue;
                    int cx0 = Math.Max(0, (int)((xi - reach - gx0) / gCell)), cx1 = Math.Min(gW - 1, (int)((xi + reach - gx0) / gCell));
                    int cy0 = Math.Max(0, (int)((yi - reach - gy0) / gCell)), cy1 = Math.Min(gH - 1, (int)((yi + reach - gy0) / gCell));
                    for (int cy = cy0; cy <= cy1; cy++)
                        for (int cx = cx0; cx <= cx1; cx++)
                        {
                            int k = cy * gW + cx, o = gOwner[k];
                            if (o == -1 || o == own) continue;
                            for (int j = gHead[k]; j >= 0; j = gNext[j])
                            {
                                if (tMi[j] < 0 || tMi[j] == own) continue;
                                double ex = tX[j] - xi, ey = tY[j] - yi;
                                if (ex * ex + ey * ey > reach * reach) continue;   // дешёвый отсев до проверки стороны и точного зазора
                                if ((tFlag[j] & 32) != 0 || tM[j].Fleeing || RelOf(i, j) != Rel.Enemy) continue;
                                if (Math.Abs(tMan[i].Z - tMan[j].Z) > tStepM) continue;
                                double gap = Dist(i, xi, yi, j, tX[j], tY[j], out double nx, out double ny);   // n — от врага ко мне
                                double standP = MR.Pairs ? Math.Max(tM[i].PairGap, tM[j].PairGap) : standM;   // Д6: пара стоит на зазоре того, у кого оружие длиннее
                                if (gap > standP + MR.EnemyStandSlowM) continue;
                                double closing = -(vx * nx + vy * ny);
                                // Д6/Д10: оказался ближе своей дистанции (шагнул под длинное оружие и не успел выйти — назад идут шагом) и
                                // сейчас не в ударе — отходит на дистанцию, а не стоит под остриями
                                if (MR.Pairs && MR.PairByWeapon && lunge <= 0 && standP > MR.PairGapM + 0.3 && gap < standP - 0.15)
                                {
                                    double outV = Math.Min(MR.StepBackMps, (standP - gap) / 0.4);
                                    if (-closing < outV) { vx += nx * (outV + closing); vy += ny * (outV + closing); closing = -outV; }
                                }
                                if (closing <= 0) continue;
                                double st = Math.Max(0.05, standP - lunge);
                                double lim = gap <= st ? 0 : (gap - st) / MR.EnemyStandSlowM * MR.EnemyStandMps;
                                if (closing > lim) { vx += nx * (closing - lim); vy += ny * (closing - lim); }
                            }
                        }
                    tDvx[i] = vx; tDvy[i] = vy;
                }
            }
            if (tWall == null || tWall.Length < ct) tWall = new byte[Math.Max(ct, 1024)];
            Array.Clear(tWall, 0, ct);
            if (MR.OwnBrake || MR.OwnBrakeMelee || MR.OwnBrakeNarrow)
            {
                for (int i = 0; i < c; i++)
                {
                    // в схватке (OwnBrakeMelee) — задние ряды встают в очередь за передними, а не напирают; на марше (OwnBrake) — проба
                    if (tRigid[i] || tM[i].Fleeing || tMan[i].Foe != null || (tFlag[i] & (16 | 32)) != 0 || !(tM[i].InMelee ? MR.OwnBrakeMelee : MR.OwnBrake || MR.OwnBrakeNarrow && NearWall(i))) continue;
                    double vx = tDvx[i], vy = tDvy[i], v2 = vx * vx + vy * vy;
                    if (v2 < 0.01) continue;
                    double brake = amaxOf0[tMi[i]], xi = tX[i], yi = tY[i];
                    double reach = tRad[i] + tHalf[i] + maxBody + v2 / (2 * brake) + 0.5;
                    int cx0 = Math.Max(0, (int)((xi - reach - gx0) / gCell)), cx1 = Math.Min(gW - 1, (int)((xi + reach - gx0) / gCell));
                    int cy0 = Math.Max(0, (int)((yi - reach - gy0) / gCell)), cy1 = Math.Min(gH - 1, (int)((yi + reach - gy0) / gCell));
                    for (int pass = 0; pass < 2; pass++)   // два прохода: поправка от одного соседа не должна вести в другого
                        for (int cy = cy0; cy <= cy1; cy++)
                            for (int cx = cx0; cx <= cx1; cx++)
                                for (int j = gHead[cy * gW + cx]; j >= 0; j = gNext[j])
                                {
                                    if (j == i || tMi[j] != tMi[i] || (tFlag[j] & (8 | 32)) != 0 || (tFlag[i] & 8) != 0) continue;
                                    double gap = Dist(i, xi, yi, j, tX[j], tY[j], out double nx, out double ny);   // n — от j к i
                                    if (gap > reach) continue;
                                    var mj = tMan[j];
                                    double closing = -((vx - mj.Vx) * nx + (vy - mj.Vy) * ny);
                                    double lim = Math.Sqrt(2 * brake * Math.Max(0, gap - MR.OwnGapM)) + MR.OwnPassMps;
                                    if (closing <= lim) continue;
                                    // гасится только собственный ход к соседу: догоняющий сзади — его забота, от него не убегают
                                    double own = -(vx * nx + vy * ny); if (own <= 0) continue;
                                    double cut = Math.Min(closing - lim, own); vx += nx * cut; vy += ny * cut;
                                }
                    tDvx[i] = vx; tDvy[i] = vy;
                }
            }
            if (MR.HorseAvoid || MR.OwnAvoid)
            {
                double T = MR.HorseAvoidSec;
                if (avDx == null || avDx.Length < c) { avDx = new double[Math.Max(c, 1024)]; avDy = new double[avDx.Length]; }
                for (int i = 0; i < c; i++)
                {
                    avDx[i] = 0; avDy[i] = 0;
                    if (tRigid[i] || ((tFlag[i] & 64) == 0 && !MR.OwnAvoid) || tM[i].Fleeing || tMan[i].Foe != null || (tFlag[i] & 16) != 0 || tM[i].InMelee) continue;
                    double vix = tDvx[i], viy = tDvy[i];
                    double ri = tRad[i] + 0.5 * tHalf[i], xi = tX[i], yi = tY[i];
                    double reach = (JsMath.Hypot(vix, viy) + MR.HorseAvoidRelMax) * T + ri + maxBody;
                    int cx0 = Math.Max(0, (int)((xi - reach - gx0) / gCell)), cx1 = Math.Min(gW - 1, (int)((xi + reach - gx0) / gCell));
                    int cy0 = Math.Max(0, (int)((yi - reach - gy0) / gCell)), cy1 = Math.Min(gH - 1, (int)((yi + reach - gy0) / gCell));
                    for (int cy = cy0; cy <= cy1; cy++)
                        for (int cx = cx0; cx <= cx1; cx++)
                            for (int j = gHead[cy * gW + cx]; j >= 0; j = gNext[j])
                            {
                                if (j == i || tMi[j] < 0) continue;
                                var rel = RelOf(i, j);
                                if (rel != Rel.Same && rel != Rel.Friend) continue;
                                double px = tX[j] - xi, py = tY[j] - yi;
                                double vx = vix - tDvx[j], vy = viy - tDvy[j], v2 = vx * vx + vy * vy;
                                if (v2 < 0.25) continue;   // идут вместе — расходиться не от чего
                                double pv = px * vx + py * vy;
                                if (pv <= 0) continue;     // расходятся
                                double ts = Math.Min(T, pv / v2);
                                double qx = px - vx * ts, qy = py - vy * ts, d = Math.Sqrt(qx * qx + qy * qy);
                                double rj = tRad[j] + ((tFlag[j] & 64) != 0 ? 0.5 * tHalf[j] : 0), Rr = ri + rj + MR.HorseAvoidGapM;
                                if (d >= Rr) continue;
                                double mx, my;
                                if (d > 1e-6) { mx = qx / d; my = qy / d; } else { double vl = Math.Sqrt(v2); mx = -vy / vl; my = vx / vl; }
                                // кто уступает: свой стоящий или жёсткий — не уступит, всё на мне; иначе пополам
                                bool jMoves = !tRigid[j] && tDvx[j] * tDvx[j] + tDvy[j] * tDvy[j] > 0.25 && tMan[j].Foe == null;
                                double share = jMoves ? MR.HorseAvoidShare : 1;
                                double dv = share * (Rr - d) / Math.Max(ts, dt);
                                avDx[i] -= mx * dv; avDy[i] -= my * dv;
                            }
                }
                for (int i = 0; i < c; i++)
                {
                    double ax = avDx[i], ay = avDy[i], al = Math.Sqrt(ax * ax + ay * ay);
                    if (al < 1e-9) continue;
                    double vl = JsMath.Hypot(tDvx[i], tDvy[i]);
                    // конь расходится ходом (прибавить, сбавить), вбок — только долей HorseAvoidSideK: иначе рывок «конь вбок»
                    if (vl > 1)
                    {
                        double ux = tDvx[i] / vl, uy = tDvy[i] / vl, al2 = ax * ux + ay * uy;
                        ax = ux * al2 + (ax - ux * al2) * MR.HorseAvoidSideK; ay = uy * al2 + (ay - uy * al2) * MR.HorseAvoidSideK;
                        al = Math.Sqrt(ax * ax + ay * ay);
                    }
                    double cap = Math.Min(MR.HorseAvoidMaxMps, Math.Max(1, MR.HorseAvoidMaxK * vl));
                    if (al > cap) { ax *= cap / al; ay *= cap / al; }
                    tDvx[i] += ax; tDvy[i] += ay;
                }
            }
            Prof.Add(13, ref pt);
            // 4) шаг: предел скорости (сквозь своих — медленнее) и разгона, непроходимое
            var amaxOf = new double[ms.Count];
            for (int mi = 0; mi < ms.Count; mi++) amaxOf[mi] = MR.AccelK * MoveSim.FigAccel(ms[mi], r) * dt;
            for (int i = 0; i < c; i++)
            {
                var man = tMan[i];
                if (tRigid[i])
                {
                    // Г86: ровно на своём месте у якоря, ход якоря
                    var s0 = man.Fig;
                    man.Vx = s0.AVx; man.Vy = s0.AVy;
                    man.X = s0.AX + tLx[i] * s0.Hc - tLy[i] * s0.Hs; man.Y = s0.AY + tLx[i] * s0.Hs + tLy[i] * s0.Hc;
                    tX[i] = man.X; tY[i] = man.Y;
                    continue;
                }
                double vmax = tVmax[i] * ((tFlag[i] & 2) != 0 ? M.PassThroughSpeed : 1), dvx = tDvx[i], dvy = tDvy[i], dv = JsMath.Hypot(dvx, dvy);
                if (dv > vmax) { dvx *= vmax / dv; dvy *= vmax / dv; }
                // Г144, правило «упёрся — постой»: кого оттолкнули против его хода, тот PressWaitSec не давит в ту сторону (иначе каждый
                // шаг шагал в соседа и получал толчок обратно — тело дрожало на месте); вдоль преграды идти можно
                if (MR.PressWaitSec > 0 && tM[i].Steps < man.BlkUntil && (tFlag[i] & 16) == 0)
                {
                    double pa = dvx * man.BlkNx + dvy * man.BlkNy;
                    if (pa < 0) { dvx -= pa * man.BlkNx; dvy -= pa * man.BlkNy; }
                }
                // Г118: разгон — всегда не резвее нормы; тормоз — тоже, кроме как при уступании (взгляд вперёд, очередь, враг, пики), ожидании
                // и после толчка: тогда встаёт разом, иначе предел тормоза каждый шаг вдавливал тело в стоящего (0,35 м/с в стену своих и
                // врага). Разгоняться разом после толчка нельзя — тело снова влетало в соседа (налезание 0,6 м стена о стену)
                // В схватке (отряд касается врага), в касании и в натиске — как было, без пределов: толкотня и удары — не движение (мерило их
                // не считает), а предел разгона там ломал охват, натиск и отход (Г68, Г90, Г94)
                // Предел разгона — только в свободном ходу: в лесу (стволы толкают каждый шаг), на пересадке и сквозь своих (толкотня) — как было
                double amax = tM[i].InMelee || man.Foe != null || (tFlag[i] & 16) != 0 ? (MR.MeleeAccelK > 0 && (tFlag[i] & 16) == 0 ? amaxOf[tMi[i]] * MR.MeleeAccelK : double.PositiveInfinity) : amaxOf[tMi[i]] * (tFree[i] ? 1 : MR.BodyAccelBusyK); bool stopFree = tYield[i] || tBlocked[i] != 0 || (tFlag[i] & 128) != 0 || man.Pushed;
                // Г138: пересадка после потерь — шагом, без рывка: боец задних рядов без своего противника (колонна не в охвате) в схватке
                // разгоняется не резче RearAccelK норм. Передний ряд, охват и те, у кого есть противник, — как были (MeleeAccelK): им
                // надо успеть к врагу, строгий предел для всех замедлял рубку вдвое
                if (MR.RearAccelK > 0 && MR.RearAccelK < MR.MeleeAccelK && tM[i].InMelee && man.Foe == null && (tFlag[i] & 16) == 0 && man.Row > 0 && man.Fig != null && !man.Fig.Wrap && !tM[i].Fleeing
                    && (!MR.RearAccelHorseOnly || BattleMap.IsHorse(tM[i].P.U)))
                    amax = Math.Min(amax, amaxOf[tMi[i]] * MR.RearAccelK);
                man.Pushed = false;
                if (BattleMap.IsHorse(tM[i].P.U) && !tM[i].Fleeing && !tM[i].InMelee && (tFlag[i] & 16) == 0 && man.Foe == null)   // одноколейность — только в свободном ходу: в натиске и схватке как было
                {
                    // Г118: конь — одноколейный: скорость всегда вдоль курса тела (курс повернулся в Г94 не быстрее предела), ход сохраняется
                    // по величине (поворот — дугой, как у коня на скаку), меняется не резвее нормы; вбок — ровно столько, сколько хочет
                    // (Г94 уже ограничил шагом); назад — не быстрее шага. Иначе тело неслось по инерции прежним ходом, а курс уже
                    // повернулся к месту в строю — «едет боком» на 80°, или при развороте курса шло задом на полном ходу
                    double fh = man.Facing * Math.PI / 180, ufx = Math.Sin(fh), ufy = -Math.Cos(fh);
                    double cur = JsMath.Hypot(man.Vx, man.Vy) * (man.Vx * ufx + man.Vy * ufy >= 0 ? 1 : -1), wantF = dvx * ufx + dvy * ufy, wantS = -dvx * ufy + dvy * ufx;   // ход по величине; против курса (толкнули назад) — со знаком
                    double df = wantF - cur; if (Math.Abs(df) > amax && !(stopFree && df < 0)) df = Math.Sign(df) * amax;
                    double fwd = Math.Max(-MR.HorseBackMps, cur + df);
                    man.Vx = ufx * fwd - ufy * wantS; man.Vy = ufy * fwd + ufx * wantS;
                }
                else
                {
                    double ax = dvx - man.Vx, ay = dvy - man.Vy, a = JsMath.Hypot(ax, ay);
                    bool slowing = dvx * dvx + dvy * dvy < man.Vx * man.Vx + man.Vy * man.Vy;
                    if (a > amax && !(stopFree && slowing)) { ax *= amax / a; ay *= amax / a; }
                    man.Vx += ax; man.Vy += ay;
                }
                double nx = man.X + man.Vx * dt, ny = man.Y + man.Vy * dt;
                var F = tM[i].Field;
                if (F == null || MoveSim.Free(F, nx, ny) || !MoveSim.Free(F, man.X, man.Y)) { man.X = nx; man.Y = ny; }
                else
                {
                    // у непроходимого — скользит вдоль него; Г118: курс тела доворачивается по ходу скольжения (не быстрее своего предела),
                    // чтобы конь не ехал вдоль берега боком
                    if (MoveSim.Free(F, nx, man.Y)) { man.X = nx; man.Vy = 0; }
                    else if (MoveSim.Free(F, man.X, ny)) { man.Y = ny; man.Vx = 0; }
                    else { man.Vx = 0; man.Vy = 0; }
                    if (man.Vx * man.Vx + man.Vy * man.Vy > 1)
                    {
                        double sh = MoveSim.HeadingOf(man.Vx, man.Vy), sd = MoveSim.AngleDiff(man.Facing, sh), st = (BattleMap.IsHorse(tM[i].P.U) ? MR.HorseTurnDegPerSec : MR.FootTurnDegPerSec) * dt;
                        man.Facing = MoveSim.Norm(Math.Abs(sd) <= st ? sh : man.Facing + Math.Sign(sd) * st);
                    }
                }
                tX[i] = man.X; tY[i] = man.Y;
            }

            Prof.Add(14, ref pt);
            if (tSx == null || tSx.Length < ct) { tSx = new double[Math.Max(ct, 1024)]; tSy = new double[tSx.Length]; }
            Array.Clear(tSx, 0, ct); Array.Clear(tSy, 0, ct);
            // 5) расталкивание перекрывшихся — два прохода; пары — клетка с собой и с четырьмя соседними впереди (каждая
            // пара — один раз), только занятые клетки; клетка — не меньше двух самых больших тел. (Клетка по пешему телу с
            // кольцами соседей у коней давала столько же проверок пар — 230 млн за ход на 60 тыс.: выигрыш внутри клетки съедали
            // кольца; рычаг — тела, отсортированные по клеткам в сплошном массиве, не размер клетки.)
            long pp = Prof.Now();
            Grid(ct, Math.Max(Cell, 2 * maxBody + M.BodyTol));
            Prof.Add(18, ref pp);
            for (int iter = 0; iter < 2; iter++)
                foreach (int k in gUsed)
                {
                    int cx = k % gW, cy = k / gW; bool soft = gSoft[k];
                    if (iter == 0 && soft) { long n0 = 0; for (int i = gHead[k]; i >= 0; i = gNext[i]) n0++; Prof.N[7] += n0 * (n0 - 1) / 2; }
                    if (soft)   // Г86: клетка из одних жёстких — толкаться некому
                        for (int i = gHead[k]; i >= 0; i = gNext[i])
                            for (int j = gNext[i]; j >= 0; j = gNext[j]) Pair(ms, i, j, dt, M);
                    for (int q = 0; q < 4; q++)
                    {
                        int nx = cx + NX[q], ny = cy + NY[q];
                        if (nx < 0 || ny < 0 || nx >= gW || ny >= gH) continue;
                        int nk = ny * gW + nx, h = gHead[nk];
                        if (h < 0 || !(soft || gSoft[nk])) continue;
                        for (int i = gHead[k]; i >= 0; i = gNext[i])
                            for (int j = h; j >= 0; j = gNext[j]) Pair(ms, i, j, dt, M);
                    }
                }
            Prof.Add(19, ref pp);
            for (int i = 0; i < c; i++)
            {
                var man = tMan[i];
                man.X = tX[i]; man.Y = tY[i];
                man.LastVx = (man.X - tX0[i]) / dt; man.LastVy = (man.Y - tY0[i]) / dt;   // Г118
                if (MR.SoftThaw && (tSx[i] != 0 || tSy[i] != 0)) man.Thaw = true;   // Г144: мягко толкнули — на следующем шаге не застывает «одним телом» внахлёст
                man.LastFlag = tFlag[i]; man.LastBlocked = tBlocked[i]; man.LastPush = (byte)((tFlag[i] & 4) == 0 ? 0 : tPushOther[i] ? 2 : 1); man.LastPushBy = man.PushBy; man.PushBy = 0;
                if (MR.PressWaitSec > 0 && (tFlag[i] & 4) != 0 && (tFlag[i] & 16) == 0)
                {
                    double bl = JsMath.Hypot(tPx[i], tPy[i]);
                    if (bl > MR.PressMinM && tPx[i] * tDvx[i] + tPy[i] * tDvy[i] < 0) { man.BlkNx = tPx[i] / bl; man.BlkNy = tPy[i] / bl; man.BlkUntil = tM[i].Steps + MR.PressWaitSec / dt; }
                }
                // толкнули: скорость тела — по сдвигу; следующий шаг — без предела разгона (Г118: иначе с разгоном нормы толпа отставших
                // ехала вполсилы навсегда — каждый шаг толчок съедал полскорости, а набрать её заново тело не успевало)
                if ((tFlag[i] & 4) != 0)
                {
                    man.Pushed = true;
                    if (tPushOther[i] || !tSamePush[i] || (tFlag[i] & 64) == 0 || !MR.HorseKeepPush) { man.Vx = man.LastVx; man.Vy = man.LastVy; }   // пешие — как было: в давке толчок гасит ход   // чужой, враг, дерево — ход по сдвигу (Г118)
                    else
                    {
                        // Г123: толкнули только свои по отряду — гасится лишь встречная толчку часть хода: иначе двое отставших, задевая друг
                        // друга раз в несколько шагов, никогда не разгонялись и отставали на десятки метров (у дома, в проходе)
                        double pl = JsMath.Hypot(tPx[i], tPy[i]);
                        if (MR.HorseKeepPushMode == 2) { }   // ход как был: толчок своего только сдвинул тело
                        else if (pl > 1e-9) { double ux = tPx[i] / pl, uy = tPy[i] / pl, ap = man.Vx * ux + man.Vy * uy; if (ap < 0) { man.Vx -= ap * ux; man.Vy -= ap * uy; } }
                    }
                }
                // курс тела (Г94) — уже повёрнут в шаге 2, не прыгает
            }
            Prof.Add(20, ref pp);
            Finish(ms, dt, r, c, geo);
            Prof.Add(15, ref pt);
        }

        // 6) колонны — середина и скорость живых бойцов; пробка — по доле упёршихся бойцов
        static void Finish(IList<Mover> ms, double dt, Rules r, int c, Geo geo)
        {
            var M = r.Move;
            // Г104: на чём стоит боец — верх стены или башни по клетке (только если на карте они есть)
            var map = geo?.Map; bool zOn = map != null && Terrain.HasAny(map, idWall, idTower);
            double wallTop = 0, towerTop = 0;
            if (zOn) { r.Ranged.BuildingHeightM.TryGetValue("wall", out wallTop); r.Ranged.BuildingHeightM.TryGetValue("tower", out towerTop); }
            foreach (var m in ms) foreach (var s in m.Figs) { s.X = 0; s.Y = 0; s.Vx = 0; s.Vy = 0; s.MenN = 0; s.RefX = 0; s.RefY = 0; s.RefN = 0; s.RefAllX = 0; s.RefAllY = 0; s.LagN = 0; s.BlockedBy = 0; s.BlockedByEnemy = false; s.Slowed = false; }
            for (int i = 0; i < c; i++)
            {
                var man = tMan[i]; var s = man.Fig;
                if (zOn) man.Z = Terrain.StandTop(map, man.X, man.Y, wallTop, towerTop);
                s.X += man.X; s.Y += man.Y; s.Vx += man.Vx; s.Vy += man.Vy; s.MenN++;
                // где был бы якорь по этому бойцу; пересаживающийся (В14) и отставший дальше LagRefM якорь не тянут — они не упёрлись,
                // а догоняют: «стоят» за нынешнее место якоря (один отставший на сотню метров иначе держал бы всю колонну)
                double ix = man.X - (tLx[i] * s.Hc - tLy[i] * s.Hs), iy = man.Y - (tLx[i] * s.Hs + tLy[i] * s.Hc);
                s.RefAllX += ix; s.RefAllY += iy;
                if (man.Reseat || (tFlag[i] & 128) != 0 || (ix - s.AX) * (ix - s.AX) + (iy - s.AY) * (iy - s.AY) > LagRefM * LagRefM) { ix = s.AX; iy = s.AY; if ((tFlag[i] & 128) == 0) s.LagN++; }   // ждущий (старт волной, Г84) якорь не держит
                s.RefX += ix; s.RefY += iy; s.RefN++;
                if (tBlocked[i] != 0) { s.BlockedBy = tBlocked[i]; s.BlockedByEnemy = tBlockedEnemy[i]; }
                if ((tFlag[i] & 2) != 0) s.Slowed = true;
            }
            foreach (var m in ms)
                foreach (var s in m.Figs)
                {
                    if (s.MenN > 0) { s.X /= s.MenN; s.Y /= s.MenN; s.Vx /= s.MenN; s.Vy /= s.MenN; }
                    if (s.RefN > 0) { s.RefX /= s.RefN; s.RefY /= s.RefN; s.RefAllX /= s.RefN; s.RefAllY /= s.RefN; }
                    else { s.X = s.AX; s.Y = s.AY; s.Vx = s.AVx; s.Vy = s.AVy; }
                }
            // пробка: как у фигурок (Bodies, шаг 4) — доля упёршихся колонн. Колонна упёрлась, если упёрся хоть один её боец
            // или она бьётся (Fighting — касается врага, Б2): по доле бойцов удар во фланг не останавливал строй — упираются
            // только головы колонн, а колонны в охвате стоят на своих местах у врага, ни во что не упираясь
            Dictionary<int, (int n, bool enemy)>[] count = null;
            for (int i = 0; i < c; i++)
            {
                int mi = tMi[i];
                int by = tBlocked[i];
                if (by == 0 || by == tM[i].IgnoreHoldBy) continue;   // кого обходим (Г61) — не держит
                if (count == null) count = new Dictionary<int, (int n, bool enemy)>[ms.Count];
                var cm = count[mi] ?? (count[mi] = new Dictionary<int, (int n, bool enemy)>());
                cm[by] = ((cm.TryGetValue(by, out var e) ? e.n : 0) + 1, tBlockedEnemy[i]);
            }
            for (int mi = 0; mi < ms.Count; mi++)
            {
                var m = ms[mi];
                int nb = 0, nm = 0;
                bool active = m.Order != null && m.Track != null && !m.Done;
                // схватка держит отряд, только пока он идёт на врага (атака, подход); отступающий (Г81) или уходящий от врага,
                // с которым бьётся, не держится ни схваткой, ни упором в этого врага (тот теснит его, а не стоит на пути) —
                // как фигурки (Г58), его держат лишь тела на пути: свои и другой враг
                double wx = 0, wy = 0; bool wantKnown = active && MoveSim.WantDir(m, out wx, out wy);
                leaving ??= new List<int>(); leaving.Clear();
                if (wantKnown) foreach (var s in m.Figs) if (s.Fighting && s.FightX * wx + s.FightY * wy < -0.3 && !leaving.Contains(s.FoeId)) leaving.Add(s.FoeId);
                foreach (var s in m.Figs)
                {
                    if (s.MenN == 0) continue;
                    nm++;
                    bool fightHolds = s.Fighting && !(wantKnown && s.FightX * wx + s.FightY * wy < -0.3);
                    bool blockHolds = s.BlockedBy != 0 && s.BlockedBy != m.IgnoreHoldBy && !(s.BlockedByEnemy && leaving.Contains(s.BlockedBy));
                    if (fightHolds || blockHolds) nb++;
                }
                if (nb > 0 && count?[mi] != null)
                {
                    int main = 0, best = -1; bool enemy = false;
                    foreach (var kv in count[mi]) if (kv.Value.n > best || kv.Value.n == best && kv.Key < main) { best = kv.Value.n; main = kv.Key; enemy = kv.Value.enemy; }
                    m.LastBlocker = main; m.LastBlockerEnemy = enemy; m.LastBlockerName = "?";
                    foreach (var o in ms) if (o.P.U.Id == main) { m.LastBlockerName = o.P.U.Name; break; }
                }
                double need = m.Held ? Math.Max(2, M.HeldKeepShare * nm) : M.HeldShare * nm;
                if (active && nm > 0 && nb > 0 && nb >= need) m.HoldLeft = M.HoldSec;
                else m.HoldLeft = Math.Max(0, m.HoldLeft - dt);
                m.Held = active && m.HoldLeft > 1e-9;
                if (m.Held && m.LastBlocker != 0)
                    m.Blockers[m.LastBlocker] = ((m.Blockers.TryGetValue(m.LastBlocker, out var was) ? was.sec : 0) + dt, m.LastBlockerEnemy, m.LastBlockerName);
            }
        }

        // ── сетка соседей: голова списка в клетке и «следующий» у тела; хозяин клетки — отряд всех её бойцов
        // (−1 — пусто, −2 — разные отряды) ──
        [ThreadStatic] static double gx0, gy0, gCell; [ThreadStatic] static int gW, gH; [ThreadStatic] static int[] gOwner;
        [ThreadStatic] static bool[] gSoft;   // в клетке есть обычный (не жёсткий) боец — только такие клетки толкаются (Г86)
        static void Grid(int c, double cell)
        {
            double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
            for (int i = 0; i < c; i++)
            {
                double x = tX[i], y = tY[i];
                if (x < x0) x0 = x; if (x > x1) x1 = x;
                if (y < y0) y0 = y; if (y > y1) y1 = y;
            }
            gx0 = x0; gy0 = y0; gCell = cell; gW = (int)((x1 - x0) / cell) + 1; gH = (int)((y1 - y0) / cell) + 1;
            int cells = gW * gH;
            // пустая клетка — −1; новый массив заполняем целиком, старый — чистим только занятые прошлый раз
            if (gUsed == null) gUsed = new List<int>();
            if (gHead == null || gHead.Length < cells)
            {
                gHead = new int[Math.Max(cells, 1024)]; gOwner = new int[gHead.Length]; gSoft = new bool[gHead.Length];
                for (int k = 0; k < gHead.Length; k++) { gHead[k] = -1; gOwner[k] = -1; }
            }
            else foreach (int k in gUsed) { gHead[k] = -1; gOwner[k] = -1; gSoft[k] = false; }
            gUsed.Clear();
            for (int i = c - 1; i >= 0; i--)   // с конца — в клетке по возрастанию номера
            {
                int cx = Math.Min(gW - 1, Math.Max(0, (int)((tX[i] - x0) / cell))), cy = Math.Min(gH - 1, Math.Max(0, (int)((tY[i] - y0) / cell))), k = cy * gW + cx;
                if (gHead[k] < 0) gUsed.Add(k);
                gNext[i] = gHead[k]; gHead[k] = i;
                gOwner[k] = gOwner[k] == -1 || gOwner[k] == tMi[i] ? tMi[i] : -2;
                if (!tRigid[i]) gSoft[k] = true;
            }
        }

        static readonly int[] NX = { 1, -1, 0, 1 }, NY = { 0, 1, 1, 1 };   // соседние клетки «впереди» — каждая пара клеток один раз
        // Грубая сетка хозяев клеток (CoarseCell м): чей отряд в клетке, −2 — разные отряды. Боец, вокруг которого только
        // свой отряд, на чужих не смотрит — в глубине строя и на марше вдали от всех это почти весь отряд
        const double CoarseCell = 6;
        [ThreadStatic] static int[] cOwner; [ThreadStatic] static double cx0, cy0; [ThreadStatic] static int cW, cH;
        static void Coarse(int c)
        {
            cx0 = gx0; cy0 = gy0;
            cW = (int)(gW * gCell / CoarseCell) + 2; cH = (int)(gH * gCell / CoarseCell) + 2;
            int cells = cW * cH;
            if (cOwner == null || cOwner.Length < cells) cOwner = new int[Math.Max(cells, 256)];
            for (int k = 0; k < cells; k++) cOwner[k] = -1;
            for (int i = 0; i < c; i++)
            {
                int k = Math.Min(cH - 1, (int)((tY[i] - cy0) / CoarseCell)) * cW + Math.Min(cW - 1, (int)((tX[i] - cx0) / CoarseCell));
                cOwner[k] = cOwner[k] == -1 || cOwner[k] == tMi[i] ? tMi[i] : -2;
            }
        }
        static bool OnlyOwn(double x, double y, double reach, int own)
        {
            int ax = Math.Max(0, (int)((x - reach - cx0) / CoarseCell)), bx = Math.Min(cW - 1, (int)((x + reach - cx0) / CoarseCell));
            int ay = Math.Max(0, (int)((y - reach - cy0) / CoarseCell)), by = Math.Min(cH - 1, (int)((y + reach - cy0) / CoarseCell));
            for (int cy = ay; cy <= by; cy++)
                for (int cx = ax; cx <= bx; cx++) { int o = cOwner[cy * cW + cx]; if (o != -1 && o != own) return false; }
            return true;
        }
        // Пара бойцов перекрылась — развести: свой отряд — пополам, свой чужой — уступающего, враг — того, кто шёл на другого
        static void Pair(IList<Mover> ms, int i, int j, double dt, Rules.MoveR M)
        {
            Prof.N[8]++;
            double ex = tX[i] - tX[j], ey = tY[i] - tY[j], lim = tHalf[i] + tRad[i] + tHalf[j] + tRad[j] + M.BodyTol;
            if (ex * ex + ey * ey >= lim * lim) return;
            var rel = RelOf(i, j);
            if (rel == Rel.Ghost) return;
            if (rel == Rel.Tree)
            {
                // дерево (Б5): выталкивает бойца целиком, само не двигается; два дерева — не пара
                if (tMi[i] < 0 && tMi[j] < 0) return;
                int mi = tMi[i] < 0 ? j : i;
                if (tMi[mi == i ? j : i] == -4 && tMan[mi] != null && tMan[mi].InDuel) return;   // Г108: полководец в круге — круг его не выталкивает
                if ((tFlag[mi] & 64) != 0 && !tMR.TreesStopHorses && tMi[mi == i ? j : i] != -4) return;   // конь: стволы только обходит (взгляд), не упирается — иначе строй конницы вязнет в лесу намертво; круг поединка (−4) держит и коня
                double dT = Dist(i, tX[i], tY[i], j, tX[j], tY[j], out double tnx, out double tny), penT = -dT;
                if (penT <= M.BodyTol) return;
                Prof.N[9]++;
                if (tMi[i] < 0) { Push(j, -tnx * penT, -tny * penT, -1, false); tPushOther[j] = true; } else { Push(i, tnx * penT, tny * penT, -1, false); tPushOther[i] = true; }
                return;
            }
            if (Math.Abs(tMan[i].Z - tMan[j].Z) > tStepM) return;   // Г104: один на стене, другой под ней — не достают друг друга
            bool ri = tRigid[i], rj = tRigid[j];
            if (ri && rj) return;   // Г86: два жёстких не толкаются
            double d = Dist(i, tX[i], tY[i], j, tX[j], tY[j], out double nx, out double ny);
            double pen = -d;
            if (pen <= M.BodyTol) return;
            Prof.N[9]++;
            double wa;
            // свои: пополам; кто упёрся во врага — того свои не двигают, сдвигается напирающий: давка сзади не продавливает
            // передних во врага (Г89, Г90: в строй вламывается только натиск, а не задние ряды на полном ходу)
            // Г136: командир и свита идут на своё место сквозь строй — свои расступаются перед ними (сдвигается только уступающий)
            if (rel == Rel.Same && tMan[i].Passing != tMan[j].Passing) wa = tMan[i].Passing ? 0 : 1;
            else if (rel == Rel.Same) wa = tBlockedEnemy[i] == tBlockedEnemy[j] ? 0.5 : tBlockedEnemy[i] ? 0 : 1;
            // свой чужой отряд: уступающий сдвигается на FriendYieldShare, идущий первым — на остаток: сквозь плотный строй
            // своих не продавливаются насквозь, а пробираются, замедляясь
            else if (rel == Rel.Friend && tFriendSoft && unitStill[tMi[i]] != unitStill[tMi[j]])
            {
                // Г111 п.2: стоящий уступает идущему целиком — строй прогибается и потом возвращается на места; оба в беспорядке
                wa = unitStill[tMi[i]] ? 1 : 0;
                double until = tM[i].Steps + tDisorderSec / dt;
                if (until > tM[i].DisorderUntil) tM[i].DisorderUntil = until;
                if (until > tM[j].DisorderUntil) tM[j].DisorderUntil = until;
                // стоящий расступается вбок от хода идущего, а не катится перед ним: толчок — поперёк хода идущего (в ту сторону, куда
                // стоящий и так смещён от его оси), иначе его несло бы перед строем до самой цели
                var mv = tMan[unitStill[tMi[i]] ? j : i]; double vl = JsMath.Hypot(mv.Vx, mv.Vy);
                if (vl > 0.1)
                {
                    double ux = mv.Vx / vl, uy = mv.Vy / vl, along = nx * ux + ny * uy, px = nx - along * ux, py = ny - along * uy, pl = JsMath.Hypot(px, py);
                    if (pl < 0.2) { double sgn = (tMan[i].Id + tMan[j].Id) % 2 == 0 ? 1 : -1; px = -uy * sgn; py = ux * sgn; pl = 1; }
                    nx = px / pl; ny = py / pl;
                }
            }
            else if (rel == Rel.Friend) wa = First(ms, i, j, tX[i], tY[i], tX[j], tY[j], dt, M) ? 1 - M.FriendYieldShare : M.FriendYieldShare;
            else if ((tFlag[i] & 16) != 0 && (tFlag[j] & 64) == 0) { Knock(j, i); wa = 0; }   // натиск (Г90): пеший отброшен и сбит
            else if ((tFlag[j] & 16) != 0 && (tFlag[i] & 64) == 0) { Knock(i, j); wa = 1; }
            else
            {
                // враг: сдвигается тот, кто шёл на другого; оба стоят — пополам (Г58: в контакте никто никого не теснит — по массе
                // разводить нельзя, конь отжимал бы пехоту; ломится только натиск)
                double pa = Math.Max(0, -(tMan[i].Vx * nx + tMan[i].Vy * ny)), pb = Math.Max(0, tMan[j].Vx * nx + tMan[j].Vy * ny);
                wa = pa + pb < 0.05 ? 0.5 : pa / (pa + pb);
            }
            if (ri) wa = 0; else if (rj) wa = 1;   // жёсткий — неподвижное тело: сдвигается другой
            if (rel != Rel.Same) { if (ri) tMan[i].Thaw = true; else if (rj) tMan[j].Thaw = true; }   // чужой налез — жёсткий оттаивает
            double capI = tCap[i], capJ = tCap[j]; bool solid = false;
            if (rel == Rel.Enemy && M.EnemySolid && (tFlag[i] & 16) == 0 && (tFlag[j] & 16) == 0)
            {
                // Г111 п.2: враг твёрдый — ход на врага гасится у касания, перекрытие разводится целиком (а не по кэпу, под который конь полз в строй)
                var mi = tMan[i]; var mj = tMan[j];
                double ai = mi.Vx * nx + mi.Vy * ny; if (ai < 0) { mi.Vx -= ai * nx; mi.Vy -= ai * ny; }   // n — от j к i: ход i к j — отрицательная проекция
                double aj = mj.Vx * nx + mj.Vy * ny; if (aj > 0) { mj.Vx -= aj * nx; mj.Vy -= aj * ny; }
                capI = Math.Max(capI, pen * wa); capJ = Math.Max(capJ, pen * (1 - wa)); solid = true;
            }
            // Г144: свои и союзники вне боя толкаются мягко
            // (только свои по отряду: стоящий союзник уступает идущему целиком, Г111 п.2; глубже SoftDeepM — разводится сразу, чтобы тела не входили друг в друга)
            double softCap = tMR.SoftOwnPush && rel == Rel.Same && tMan[i].Foe == null && tMan[j].Foe == null && (tMR.SoftOwnPushInMelee || !tM[i].InMelee && !tM[j].InMelee || tMR.SoftWrapPush && (tMan[i].Fig.Wrap || tMan[j].Fig.Wrap || tMan[i].Fig.Returning || tMan[j].Fig.Returning)
                    || tMR.SoftWrapBoth && tMan[i].Fig != tMan[j].Fig && (tMan[i].Fig.Wrap || tMan[i].Fig.Returning) && (tMan[j].Fig.Wrap || tMan[j].Fig.Returning)) && !tM[i].Fleeing && !tM[j].Fleeing && ((tFlag[i] | tFlag[j]) & 16) == 0
                && !(tMR.NearWallM > 0 && (NearWall(i) || NearWall(j)))   // в узком месте (брод, проход, у стены) — по-старому: иначе кони сбивались в одну точку
                ? tMR.SoftPushMps * dt + Math.Max(0, pen - tMR.SoftDeepM) : double.NaN;
            double dix = nx * pen * wa, diy = ny * pen * wa, djx = -nx * pen * (1 - wa), djy = -ny * pen * (1 - wa);
            // Г144, правило 4 (проба): наткнулся на врага — встал там, где коснулся: тело отводится назад по своему же шагу, а не вбок по
            // линии касания (капсулы под углом выталкивали коня вдоль фронта врага на 3–6 м/с — «отпрыгивал» вбок)
            if (solid && tMR.EnemyStopBack) { Back(i, ref dix, ref diy); Back(j, ref djx, ref djy); }
            Push(i, dix, diy, rel != Rel.Same ? j : -1, rel == Rel.Enemy, capI, softCap);
            Push(j, djx, djy, rel != Rel.Same ? i : -1, rel == Rel.Enemy, capJ, softCap);
            if (rel == Rel.Same)
            {
                tSamePush[i] = true; tSamePush[j] = true;
                // для мерила: кто из своих толкнул — сосед по колонне (1), другая колонна в охвате (2), колонна в строю (3)
                var fi = tMan[i].Fig; var fj = tMan[j].Fig;
                byte ci = (byte)(fi == fj ? 1 : fj.Wrap || fj.Returning ? 2 : 3), cj = (byte)(fi == fj ? 1 : fi.Wrap || fi.Returning ? 2 : 3);
                if (ci > tMan[i].PushBy) tMan[i].PushBy = ci; if (cj > tMan[j].PushBy) tMan[j].PushBy = cj;
            }
        }

        // Г90: конь j в натиске сбил пешего i — лежит DownSecMin…DownSecMax с (свой ритм по хешу), конь теряет ChargeLoss хода
        static void Knock(int i, int j)
        {
            var man = tMan[i]; var horse = tMan[j];
            if ((tFlag[i] & 32) != 0) return;
            man.DownLeft = tMR.DownSecMin + (tMR.DownSecMax - tMR.DownSecMin) * MoveSim.Hash01(tM[i].P.U.Id, man.Id, 21);
            man.DownAt = tM[i].Now; man.Foe = null;
            tFlag[i] |= 32;
            horse.Vx *= 1 - tMR.ChargeLoss; horse.Vy *= 1 - tMR.ChargeLoss; horse.Knocks++;
            // встал или сбил своё — натиск этого коня кончился, дальше стена (Г89)
            if (horse.Knocks >= tMR.ChargeKnocks || horse.Vx * horse.Vx + horse.Vy * horse.Vy < tMR.ChargeMinMps * tMR.ChargeMinMps) tFlag[j] = (byte)(tFlag[j] & ~16);
        }
        // Пикинёр j (первые PikeRanks рядов, не бегущий, не лежит) смотрит на i — тот перед остриями
        static bool PikeAt(int j, int i)
        {
            var m = tM[j]; var p = tMan[j];
            if (m.Fleeing || (tFlag[j] & 32) != 0 || !Units.IsPike(m.P.U) || p.Row >= tMR.PikeRanks) return false;
            double h = p.Facing * Math.PI / 180, dx = tX[i] - tX[j], dy = tY[i] - tY[j], dl = Math.Sqrt(dx * dx + dy * dy);
            return dl > 1e-9 && (dx * Math.Sin(h) - dy * Math.Cos(h)) / dl >= 0.7;   // в пределах ~45° от его курса
        }

        // Уступить: убрать из желаемой скорости шаг навстречу (n — от другого к себе)
        static void Yield(int i, double nx, double ny, int j, bool enemy, bool mark = true)
        {
            double ap = tDvx[i] * nx + tDvy[i] * ny;
            if (ap >= 0) return;
            tDvx[i] -= ap * nx; tDvy[i] -= ap * ny; tYield[i] = true;   // Г118: уступил — встаёт разом, без предела тормоза
            if (mark && ap < -0.1) { tBlocked[i] = tM[j].P.U.Id; tBlockedEnemy[i] = enemy; }
        }
        static void Back(int i, ref double dx, ref double dy)
        {
            double dl = Math.Sqrt(dx * dx + dy * dy); if (dl < 1e-9) return;
            double sx = tX[i] - tX0[i], sy = tY[i] - tY0[i], sl = Math.Sqrt(sx * sx + sy * sy);
            if (sl < 0.01) return;   // стоял — как было
            double c = -(sx * dx + sy * dy) / (sl * dl);   // насколько его шаг шёл навстречу толчку
            if (c < 0.3) return;
            double mag = Math.Min(dl / c, sl);
            dx = -sx / sl * mag; dy = -sy / sl * mag;
        }
        static void Push(int i, double dx, double dy, int other, bool enemy, double cap = double.NaN, double soft = double.NaN)
        {
            if (dx == 0 && dy == 0) return;
            if (double.IsNaN(cap)) cap = tCap[i];
            if (!double.IsNaN(soft))
            {
                // Г144: мягкий толчок своих вне боя — весь сдвиг от толчков за шаг не больше soft (перекрытие сходит за несколько шагов, без
                // прыжка), скорость тела толчок не переписывает и предел разгона не снимает
                double qx = tSx[i] + dx, qy = tSy[i] + dy, ql = JsMath.Hypot(qx, qy);
                if (ql > soft) { qx *= soft / ql; qy *= soft / ql; }
                double sx = qx - tSx[i], sy = qy - tSy[i];
                var Fs = tM[i].Field;
                if (Fs != null && !MoveSim.Free(Fs, tX[i] + sx, tY[i] + sy) && MoveSim.Free(Fs, tX[i], tY[i])) return;
                tSx[i] = qx; tSy[i] = qy; tX[i] += sx; tY[i] += sy;
                return;
            }
            double nx = tX[i] + dx, ny = tY[i] + dy;
            double ox = nx - tX0[i], oy = ny - tY0[i], ol = JsMath.Hypot(ox, oy);
            if (ol > cap) { nx = tX0[i] + ox * cap / ol; ny = tY0[i] + oy * cap / ol; }   // давка: перекрытие рассосётся за несколько шагов
            var F = tM[i].Field;
            if (F != null && !MoveSim.Free(F, nx, ny) && MoveSim.Free(F, tX[i], tY[i])) return;   // в воду и в стену не выталкиваем
            tPx[i] += nx - tX[i]; tPy[i] += ny - tY[i]; if (other >= 0) tPushOther[i] = true;
            tX[i] = nx; tY[i] = ny; tFlag[i] |= 4;
            // упёрся — если толкнули против его хода; толчок стоящего или туда, куда он и шёл (враг напирает на отступающего,
            // Г81), — не упор
            if (other >= 0 && dx * tDvx[i] + dy * tDvy[i] < 0) { tBlocked[i] = tM[other].P.U.Id; tBlockedEnemy[i] = enemy; }
        }

        // Г57 поштучно: идёт ли первым отряд бойца i перед своим отрядом бойца j — как Bodies.First: решается при первой
        // встрече отрядов и помнится, пока они не разойдутся на RightsForgetSec; кто раньше у места встречи — тот первый
        static bool First(IList<Mover> ms, int i, int j, double ax, double ay, double bx, double by, double dt, Rules.MoveR M)
        {
            Mover A = tM[i], B = tM[j];
            int idA = A.P.U.Id, idB = B.P.U.Id;
            if (A.Rights.TryGetValue(idB, out var e) && (A.Steps - e.seen) * dt <= M.RightsForgetSec)
            {
                A.Rights[idB] = (e.mine, A.Steps); B.Rights[idA] = (!e.mine, B.Steps);
                return e.mine;
            }
            double cx = (ax + bx) / 2, cy = (ay + by) / 2;
            double tA = TimeTo(i, cx, cy), tB = TimeTo(j, cx, cy);
            bool mine;
            if (Math.Abs(tA - tB) > M.TieSec) mine = tA < tB;
            else if (A.P.U.Discipline != B.P.U.Discipline) mine = A.P.U.Discipline > B.P.U.Discipline;
            else mine = tMi[i] < tMi[j];
            A.Rights[idB] = (mine, A.Steps); B.Rights[idA] = (!mine, B.Steps);
            return mine;
        }
        static double TimeTo(int i, double cx, double cy)
        {
            var man = tMan[i];
            double v = Math.Max(JsMath.Hypot(tDvx[i], tDvy[i]), JsMath.Hypot(man.Vx, man.Vy));
            if (v < 0.2) return 0;   // стоит — уже на месте
            return JsMath.Hypot(cx - tX[i], cy - tY[i]) / v;
        }

        // Расстояние между телами (минус — перекрытие) и направление n от j к i
        static double Dist(int i, double ax, double ay, int j, double bx, double by, out double nx, out double ny)
        {
            double d;
            if (tHalf[i] == 0 && tHalf[j] == 0)
            {
                double ex = ax - bx, ey = ay - by; d = JsMath.Hypot(ex, ey);
                if (d > 1e-9) { nx = ex / d; ny = ey / d; } else { nx = 1; ny = 0; }
                return d - tRad[i] - tRad[j];
            }
            double d2 = Bodies.SegSeg(ax - tUx[i] * tHalf[i], ay - tUy[i] * tHalf[i], ax + tUx[i] * tHalf[i], ay + tUy[i] * tHalf[i],
                                      bx - tUx[j] * tHalf[j], by - tUy[j] * tHalf[j], bx + tUx[j] * tHalf[j], by + tUy[j] * tHalf[j],
                                      out double c1x, out double c1y, out double c2x, out double c2y);
            d = Math.Sqrt(d2);
            if (d > 1e-9) { nx = (c1x - c2x) / d; ny = (c1y - c2y) / d; }
            else
            {
                double ex = ax - bx, ey = ay - by, el = JsMath.Hypot(ex, ey);
                if (el > 1e-9) { nx = ex / el; ny = ey / el; } else { nx = 1; ny = 0; }
            }
            return d - tRad[i] - tRad[j];
        }
    }
}
