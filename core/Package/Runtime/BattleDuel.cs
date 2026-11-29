// ═══════════ BattleDuel.cs — поединки командиров (Г108) ═══════════
// Вызов по кнопке (Challenge) висит до «Ход!», вызванный отвечает в фазу приказов (Answer); отказ — своему войску −БД.
// Принят — с первого шага хода оба отряда стоят и друг друга не атакуют, командиры выходят на середину между отрядами,
// бойцы держат круг (препятствие MenBodies.Obstacles). Раунды: d20 + доблесть у каждого, кто выше — ранит; три раны —
// проигравший ранен или убит; победителю и его стороне +БД, проигравшему и его стороне −БД, отряду проигравшего — проверка
// на побег. Duels — идущие и законченные, с положениями командиров и ударами — для рисунка.
using System;
using System.Collections.Generic;
using System.Linq;

namespace BattleCore
{
    public sealed class Duel
    {
        public Mover A, B; public Commander CA, CB;          // A вызвал
        public double X, Y, R;                               // круг
        public double AX, AY, AFacing, BX, BY, BFacing;      // где командиры: идут к кругу, потом стоят друг против друга
        public double T0, StartT = double.NaN, EndT = double.NaN, NextRound = double.NaN;
        public int WoundsA, WoundsB;
        public bool Pending = true, Fighting, Over;
        public Mover Winner, Loser; public bool LoserKilled;
        public List<(double t, int unitId, bool hit)> Strikes = new List<(double, int, bool)>();   // удары: кто (отряд командира) и попал ли
        public Man ManA, ManB;                               // тела полководцев (null — старый режим фигурок: точки AX, AY / BX, BY)
        public bool Has(Mover m) => m == A || m == B;
    }

    public sealed partial class Battle
    {
        public List<Duel> Duels = new List<Duel>();
        public List<(Mover from, Mover to, double t)> Challenges = new List<(Mover, Mover, double)>();   // висящие вызовы

        Commander CmdrOf(Mover m) => Ctx.CommanderOf?.Invoke(m.P.U);
        bool InDuel(Mover m) => Duels.Any(d => !d.Over && d.Has(m));
        bool InDuel(Mover x, Mover y) => Duels.Any(d => !d.Over && d.Has(x) && d.Has(y));

        // почему нельзя вызвать (для подсказки), null — можно
        public string ChallengeWhy(Mover a, Mover b)
        {
            if (a == b || !Enemies(a.P.U, b.P.U)) return "это свои";
            if (!Alive(a) || !Alive(b)) return "отряда на поле нет";
            var ca = CmdrOf(a); var cb = CmdrOf(b);
            if (ca == null || ca.Dead) return "у своего отряда нет командира";
            if (cb == null || cb.Dead) return "у врага нет командира";
            if (a.Fleeing) return "свой отряд бежит";
            if (b.Fleeing) return "враг бежит";
            if (InDuel(a) || Challenges.Any(c => c.from == a || c.to == a)) return "свой командир уже в поединке или вызван";
            if (InDuel(b) || Challenges.Any(c => c.from == b || c.to == b)) return "враг уже в поединке или вызван";
            if (JsMath.Hypot(a.P.X - b.P.X, a.P.Y - b.P.Y) > R.Duel.RangeM) return $"дальше {R.Duel.RangeM:0} м";
            return null;
        }
        public string Challenge(Mover a, Mover b)
        {
            var why = ChallengeWhy(a, b); if (why != null) return why;
            Challenges.Add((a, b, Clock));
            events.Add($"«{CmdrOf(a).Name}» («{a.P.U.Name}») вызывает на поединок «{CmdrOf(b).Name}» («{b.P.U.Name}»)");
            return null;
        }
        // ответ вызванного: принял — поединок с первого шага хода; отказался — его стороне −RefuseMorale БД. false — вызова нет
        public bool Answer(Mover b, bool accept)
        {
            int i = Challenges.FindIndex(c => c.to == b); if (i < 0) return false;
            var (a, _, _) = Challenges[i]; Challenges.RemoveAt(i);
            if (!accept)
            {
                foreach (var m in Movers) if (OnField(m) && !Enemies(m.P.U, b.P.U)) m.P.U.Morale = Math.Max(0, m.P.U.Morale - R.Duel.RefuseMorale);
                events.Add($"«{CmdrOf(b).Name}» отказался от поединка — войско его стороны: БД −{Js.Num(R.Duel.RefuseMorale)}");
                return true;
            }
            var d = new Duel { A = a, B = b, CA = CmdrOf(a), CB = CmdrOf(b), T0 = Clock, R = R.Duel.CircleR };
            d.AX = a.P.X; d.AY = a.P.Y; d.BX = b.P.X; d.BY = b.P.Y;
            Duels.Add(d);
            foreach (var m in new[] { a, b }) { m.Order = new MoveOrder { Kind = OrderKind.Hold, X = m.P.X, Y = m.P.Y, Facing = m.P.Facing }; m.Track = null; m.Done = true; m.Vs = 0; aimed.Remove(m); }
            events.Add($"«{d.CB.Name}» принял вызов «{d.CA.Name}» — поединок между «{a.P.U.Name}» и «{b.P.U.Name}»");
            return true;
        }

        // Г108: полководец — тело отряда, ближайшее к знамени (центр строя, на 1/5 глубины к фронту); нет командира (или он убит) — null.
        // Пал — место занимает ближайший живой (в Relayout). Стража — GuardN ближайших к нему
        public Man PickCommander(Mover m)
        {
            var c = CmdrOf(m);
            // Г136 (Алекс 29.11.2026: «свой полководец должен быть у каждого отряда»): нет именного полководца (или он убит) — отряд ведёт
            // свой командир: тело на месте по строю и малая свита; имени, поединков и прибавок у него нет (Mover.CmdNamed = false)
            m.CmdNamed = c != null && !c.Dead;
            if (m.Men.Count == 0 || !m.CmdNamed && !(R.Command.On && R.Command.UnitLeader)) { m.CommanderMan = null; ClearGuard(m); return null; }
            if (m.CommanderMan != null && !m.CommanderMan.Alive) events.Add($"«{m.P.U.Name}»: командир пал — отряд ведёт другой");
            if (m.CommanderMan != null && m.CommanderMan.Alive && m.Men.Contains(m.CommanderMan)) { if (R.Command.On) SeatCommander(m); else RefreshGuard(m); return m.CommanderMan; }
            if (R.Command.On)
            {
                // Г136: тело командира — боец, чьё место в строю ближе всех к месту командира по строю (остриё клина, глава колонны,
                // центр первой шеренги; за строем и в середине кольца — ближайший к той точке)
                var sp = Formation.CommanderSpot(m.P.U, m.P.Fp, R, m.Cols < m.NominalCols);
                m.P.ToWorld(sp.x, sp.y, out var sx, out var sy);
                m.CommanderMan = m.Men.Where(x => x.Alive && x.Fig != null).OrderBy(x => { var q = Soldiers.SeatOf(m, x); return (q.x - sx) * (q.x - sx) + (q.y - sy) * (q.y - sy); }).ThenBy(x => x.Id).FirstOrDefault();
                foreach (var g in m.Guard) g.Guard = false;
                m.Guard.Clear();
                SeatCommander(m);
                return m.CommanderMan;
            }
            m.P.ToWorld(0, -m.P.Fp.Depth / 5, out var bx, out var by);
            m.CommanderMan = m.Men.Where(x => x.Alive).OrderBy(x => (x.X - bx) * (x.X - bx) + (x.Y - by) * (x.Y - by)).FirstOrDefault();
            RefreshGuard(m);
            return m.CommanderMan;
        }
        // Г121: свита — Duel.GuardN бойцов на ближайших к полководцу местах в строю (по местам, не по тому, где стоят сейчас): состав
        // держится, пока бойцы живы, павших и ушедших заменяют ближайшие; идёт с полководцем как одно целое — на своих местах в строю.
        // В поединке та же свита держит кольцо (Post). Man.Guard — пометка для рисунка (контур свиты)
        void RefreshGuard(Mover m)
        {
            var cm = m.CommanderMan;
            if (cm == null || !cm.Alive) { ClearGuard(m); return; }
            int n = GuardSize(m);
            m.Guard.RemoveAll(x => !x.Alive || x == cm || !m.Men.Contains(x));
            if (m.Guard.Count >= n) return;
            var (hx, hy) = Soldiers.HomeOf(m, cm);
            var pick = new HashSet<Man>(m.Guard);
            foreach (var x in m.Men.Where(x => x.Alive && x != cm && !pick.Contains(x)).OrderBy(x => { var h = Soldiers.HomeOf(m, x); return (h.x - hx) * (h.x - hx) + (h.y - hy) * (h.y - hy); }))
            {
                if (m.Guard.Count >= n) break;
                m.Guard.Add(x); x.Guard = true;
            }
            foreach (var x in m.Men) x.Guard = pick.Contains(x) || m.Guard.Contains(x);
        }
        // Г136: поставить командира и свиту по строю. Командир встаёт в точку Formation.CommanderSpot (место вне мест строя, Man.SpotOn):
        // на шеренгу впереди первой шеренги — остриё клина, глава колонны, центр линии; за строем; в середине кольца. Свита — ближайшие к
        // нему по местам бойцы; за строем и в кольце — кольцом вокруг него. Колонны местами из-за него не меняются (обмен мест между
        // колоннами сдвигал сами колонны, и раскладка колонн по местам начинала гоняться за ним). В схватке состав свиты не трогаем
        static int SeatKeyOf(Mover m) { var u = m.P.U; return ((m.Cols < m.NominalCols ? 1 : 0) + 2 * m.AboutN) * 31 + (u.Shape ?? "").GetHashCode() * 7 + u.Ranks * 3 + (u.Open ? 1 : 0); }
        void SeatCommander(Mover m, bool full = true)
        {
            var C = R.Command; var cm = m.CommanderMan;
            if (!C.On || cm == null || !cm.Alive || cm.Fig == null || m.Fleeing) return;
            if (!double.IsNaN(cm.PostX) || InDuel(m)) return;
            bool changed = m.SeatKey != SeatKeyOf(m);
            if (changed) { full = true; m.SeatKey = SeatKeyOf(m); }
            var sp = Formation.CommanderSpot(m.P.U, m.P.Fp, R, m.Cols < m.NominalCols);
            // в схватке командир не стоит впереди строя один (он был первой жертвой каждого удара) — встаёт на своё место в первой шеренге, рядом со свитой
            cm.SpotOn = sp.outside || !m.InMelee; cm.SpotX = sp.x; cm.SpotY = sp.y;
            bool whole = m.Guard.Count >= GuardSize(m) && m.Guard.All(x => x.Alive);
            // свита набирается заново из ближайших по местам, когда строй сменился или она оказалась далеко от командира (колонны
            // доехали до новых мест не сразу); иначе состав держится (Г121)
            if (full && !m.InMelee && !changed && whole)
            {
                var ch = Soldiers.HomeOf(m, cm);
                changed = m.Guard.Exists(g => { if (g.SpotOn) return false; var q = Soldiers.HomeOf(m, g); return JsMath.Hypot(q.x - ch.x, q.y - ch.y) > C.GuardFarM; });
            }
            if (changed && !m.InMelee) ClearGuard(m);
            if (full || !whole) RefreshGuard(m);
            for (int k = 0; k < m.Guard.Count; k++)
            {
                var g = m.Guard[k];
                if (!sp.outside) { g.SpotOn = false; continue; }
                var o = Formation.GuardRing(k, R); g.SpotOn = true; g.SpotX = sp.x + o.x; g.SpotY = sp.y + o.y;
            }
            if (full || !whole) foreach (var x in m.Men) if (x.SpotOn && x != cm && !x.Guard) x.SpotOn = false;
        }
        // Г136: командир дерётся как боец — удар по нему с долей GuardTakeShare принимает ближайший свитский, иначе с долей ArmorSave
        // спасает лучший доспех (падает сосед). Возвращает того, кто упадёт; число потерь не меняется (стол, Г88). Случайность — «рисунка»
        Man Shielded(Mover m, Man x)
        {
            var C = R.Command;
            if (!C.On || x == null || x != m.CommanderMan || !x.Alive) return x;
            double u = look();
            Man pick = null; double bd = double.MaxValue;
            if (u < C.GuardTakeShare)
            {
                foreach (var g in m.Guard) { if (!g.Alive) continue; double d = JsMath.Hypot(g.X - x.X, g.Y - x.Y); if (d < bd && d <= C.GuardTakeM) { bd = d; pick = g; } }
                if (pick != null) { events.Add($"«{m.P.U.Name}»: удар по командиру принял свитский"); return pick; }
            }
            if (u < C.GuardTakeShare + (1 - C.GuardTakeShare) * C.ArmorSave)
            {
                foreach (var g in m.Men) { if (!g.Alive || g == x || g.Fig == null) continue; double d = JsMath.Hypot(g.X - x.X, g.Y - x.Y); if (d < bd) { bd = d; pick = g; } }
                if (pick != null) return pick;
            }
            return x;
        }
        // свита: у именного полководца — Duel.GuardN, у отрядного командира — Command.LeaderGuardN, но не больше LeaderGuardShare отряда
        public int GuardSize(Mover m) => m.CmdNamed ? R.Duel.GuardN : Math.Max(0, Math.Min(R.Command.LeaderGuardN, (int)(R.Command.LeaderGuardShare * m.Men.Count(x => x.Alive))));
        void ClearGuard(Mover m) { foreach (var g in m.Guard) g.Guard = false; m.Guard.Clear(); }
        // свита стороны для показа и ИИ: устойчивый состав (пересчёт раз в ход и при перераскладке)
        public IReadOnlyList<Man> GuardOf(Mover m) => m.Guard;
        static void Post(Man x, double px, double py, double face) { x.PostX = px; x.PostY = py; x.PostFacing = face; }
        static void Release(Man x) { x.PostX = double.NaN; x.PostFacing = double.NaN; x.InDuel = false; x.Reseat = true; }

        // шаг поединков: выход командиров и стражи к кругу, раунды, исход; круги — в препятствия бойцов
        void DuelStep(double t, double dt)
        {
            MenBodies.Obstacles.Clear();
            foreach (var d in Duels)
            {
                if (d.Over) continue;
                var a = d.A; var b = d.B;
                if (!OnField(a) || !OnField(b) || a.Fleeing || b.Fleeing) { Finish(d, null, t); events.Add($"{At(t)} с · поединок «{d.CA.Name}» и «{d.CB.Name}» сорван — отряд бежит"); continue; }
                if (d.Pending)
                {
                    d.Pending = false; d.StartT = t;
                    d.X = (a.P.X + b.P.X) / 2; d.Y = (a.P.Y + b.P.Y) / 2;
                    d.AX = a.P.X; d.AY = a.P.Y; d.BX = b.P.X; d.BY = b.P.Y;
                    // полководцы и стража — телами (Алекс: «стража обоих полководцев образует кольцо»)
                    d.ManA = PickCommander(a); d.ManB = PickCommander(b);
                    foreach (var (m, cm) in new[] { (a, d.ManA), (b, d.ManB) })
                    {
                        if (cm == null) continue;
                        cm.InDuel = true;
                        RefreshGuard(m);   // Г121: кольцо держит та же свита, что идёт с полководцем
                    }
                }
                MenBodies.Obstacles.Add((d.X, d.Y, d.R));
                double ux = b.P.X - a.P.X, uy = b.P.Y - a.P.Y, ul = Math.Max(1e-9, JsMath.Hypot(ux, uy)); ux /= ul; uy /= ul;
                double ax = d.X - ux * 2, ay = d.Y - uy * 2, bx = d.X + ux * 2, by = d.Y + uy * 2;
                bool arrivedA, arrivedB;
                if (d.ManA != null && d.ManB != null)
                {
                    // тела идут на посты сами (MenBodies): полководцы в круг друг против друга, стража — по кольцу на своей половине, лицом внутрь
                    Post(d.ManA, ax, ay, MoveSim.HeadingOf(bx - ax, by - ay)); Post(d.ManB, bx, by, MoveSim.HeadingOf(ax - bx, ay - by));
                    double baseA = Math.Atan2(-uy, -ux), baseB = Math.Atan2(uy, ux), rr = d.R + 0.6;
                    for (int side = 0; side < 2; side++)
                    {
                        var g = side == 0 ? a.Guard : b.Guard; double ba = side == 0 ? baseA : baseB;
                        for (int k = 0; k < g.Count; k++)
                        {
                            double ang = ba + (k - (g.Count - 1) / 2.0) * Math.PI / Math.Max(1, g.Count);
                            double px = d.X + rr * Math.Cos(ang), py = d.Y + rr * Math.Sin(ang);
                            Post(g[k], px, py, MoveSim.HeadingOf(d.X - px, d.Y - py));
                        }
                    }
                    d.AX = d.ManA.X; d.AY = d.ManA.Y; d.AFacing = d.ManA.Facing; d.BX = d.ManB.X; d.BY = d.ManB.Y; d.BFacing = d.ManB.Facing;
                    arrivedA = JsMath.Hypot(d.ManA.X - ax, d.ManA.Y - ay) < 1.0; arrivedB = JsMath.Hypot(d.ManB.X - bx, d.ManB.Y - by) < 1.0;
                    if (!d.ManA.Alive || !d.ManB.Alive) { Finish(d, !d.ManA.Alive ? b : a, t); continue; }   // полководец пал от стрелы — поединок за другим
                }
                else
                {
                    // без тел (старый режим фигурок): командиры — точки, идут к кругу со скоростью WalkMps
                    arrivedA = Walk(ref d.AX, ref d.AY, ax, ay, R.Duel.WalkMps * dt);
                    arrivedB = Walk(ref d.BX, ref d.BY, bx, by, R.Duel.WalkMps * dt);
                    d.AFacing = MoveSim.HeadingOf(d.BX - d.AX, d.BY - d.AY); d.BFacing = MoveSim.HeadingOf(d.AX - d.BX, d.AY - d.BY);
                }
                if (!(arrivedA && arrivedB)) continue;
                if (!d.Fighting) { d.Fighting = true; d.NextRound = t + R.Duel.RoundSec; continue; }
                if (t + dt <= d.NextRound) continue;
                double at = d.NextRound; d.NextRound += R.Duel.RoundSec;
                double ra = Dice.Roll(Ctx.Rng, R.Duel.Die) + d.CA.Valor, rb = Dice.Roll(Ctx.Rng, R.Duel.Die) + d.CB.Valor;
                if (ra > rb) { d.WoundsB++; d.Strikes.Add((at, a.P.U.Id, true)); d.Strikes.Add((at, b.P.U.Id, false)); }
                else if (rb > ra) { d.WoundsA++; d.Strikes.Add((at, b.P.U.Id, true)); d.Strikes.Add((at, a.P.U.Id, false)); }
                else { d.Strikes.Add((at, a.P.U.Id, false)); d.Strikes.Add((at, b.P.U.Id, false)); }
                if (d.WoundsA < R.Duel.WoundsToLose && d.WoundsB < R.Duel.WoundsToLose) continue;
                Finish(d, d.WoundsA >= R.Duel.WoundsToLose ? b : a, at);
            }
        }
        static bool Walk(ref double x, ref double y, double tx, double ty, double step)
        {
            double dx = tx - x, dy = ty - y, dl = JsMath.Hypot(dx, dy);
            if (dl <= step) { x = tx; y = ty; return true; }
            x += dx / dl * step; y += dy / dl * step; return false;
        }
        void Finish(Duel d, Mover winner, double t)
        {
            // тела — обратно в строй
            foreach (var m in new[] { d.A, d.B }) foreach (var g in m.Guard) Release(g);   // Г121: свита остаётся свитой — обратно на свои места в строю
            if (d.ManA != null) Release(d.ManA); if (d.ManB != null) Release(d.ManB);
            d.Over = true; d.Fighting = false; d.EndT = t;
            if (winner == null) return;   // сорван
            var loser = winner == d.A ? d.B : d.A; var cw = winner == d.A ? d.CA : d.CB; var cl = winner == d.A ? d.CB : d.CA;
            d.Winner = winner; d.Loser = loser;
            d.LoserKilled = Dice.Roll(Ctx.Rng, 100) <= R.Duel.KillPct;
            if (d.LoserKilled)
            {
                cl.Dead = true; loser.P.U.CommanderId = null;
                ApplyMorale(new[] { loser }, "commanderDead", t);   // Г112 п.4: гибель полководца — единственный модификатор таблицы, что ставится сам
                var lm = loser == d.A ? d.ManA : d.ManB; var wm = winner == d.A ? d.ManA : d.ManB;
                if (lm != null && lm.Alive) { double ux = wm != null ? lm.X - wm.X : 0, uy = wm != null ? lm.Y - wm.Y : 1, ul = Math.Max(1e-9, JsMath.Hypot(ux, uy)); Fell(loser, lm, t, ux / ul, uy / ul); loser.CommanderMan = null; }
            }
            else cl.Wounded = true;
            var DR = R.Duel;
            foreach (var m in Movers)
            {
                if (!OnField(m)) continue;
                var u = m.P.U;
                if (m == winner) u.Morale = Math.Min(R.Morale.Max, u.Morale + DR.WinMorale);
                else if (m == loser) { if (!d.LoserKilled) u.Morale = Math.Max(0, u.Morale - DR.LoseMorale); }   // убит — таблица «гибель полководца» (Г112 п.4), а не −LoseMorale
                else if (!Enemies(u, winner.P.U)) u.Morale = Math.Min(R.Morale.Max, u.Morale + DR.WinSideMorale);
                else if (!Enemies(u, loser.P.U)) u.Morale = Math.Max(0, u.Morale - DR.LoseSideMorale);
            }
            events.Add($"{At(t)} с · ⚔ поединок: «{cw.Name}» ({cw.Valor:0}) одолел «{cl.Name}» ({cl.Valor:0}) — {(d.LoserKilled ? "убит" : "ранен")}; «{winner.P.U.Name}» БД +{Js.Num(DR.WinMorale)}, сторона +{Js.Num(DR.WinSideMorale)}; «{loser.P.U.Name}» БД {(d.LoserKilled ? "по таблице (гибель полководца)" : "−" + Js.Num(DR.LoseMorale))}, сторона −{Js.Num(DR.LoseSideMorale)}");
            // отряд проигравшего дрогнул — проверка на побег сразу
            var lu = loser.P.U;
            Check(t, MoraleRules.FleeCheck(lu, Ctx), lu);
            if (lu.Status == "fled") { Flee(loser, t, "проиграл поединок"); PanicFrom(loser, t); }
        }
    }
}
