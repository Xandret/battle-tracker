// ═══════════ Polygon.cs — полигон анимаций (В21, Алекс 01.12.2026) ═══════════
// Пункт главного меню: поле со станциями — маленькие настоящие бои на движке (двое, десять, тридцать бойцов), запись
// крутится по кругу. Слева — список станций (щелчок — камера к станции), внизу — пауза, скорость ×1 и ×0,25, стиль
// снаряжения, «Закрыть». Над каждой станцией — подпись. Станции, которых движок или рисунок ещё не умеют, стоят в
// списке серыми с пометкой, чего не хватает.
// Сцену строит ViewerScenes.Polygon() (там же список станций); бой считается в фоне один раз за запуск игры.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using Journal.Viewer;

namespace Journal.Play
{
    public sealed class Polygon
    {
        readonly VisualElement root, tagLayer; readonly Label status; readonly Button pauseBtn, slowBtn;
        readonly PlayController pc; readonly BattleViewer viewer;
        readonly List<(Label l, PolygonStation s)> tags = new List<(Label, PolygonStation)>();
        Task<Recording[]> job; Recording[] recs; Recording rec; int hall; string note = ""; bool wantStart, paused, slow;   // rec — запись зала, что на экране
        public bool Visible => !root.ClassListContains("hidden");
        public event Action Closed;

        static readonly Color Ink = new Color(0.10f, 0.085f, 0.07f, 0.94f), Gold = new Color(0.86f, 0.71f, 0.40f), Pale = new Color(0.93f, 0.89f, 0.78f), Dim = new Color(0.62f, 0.58f, 0.50f);

        public Polygon(VisualElement parent, PlayController pc, BattleViewer viewer)
        {
            this.pc = pc; this.viewer = viewer;
            root = new VisualElement(); root.AddToClassList("hidden"); root.pickingMode = PickingMode.Ignore;
            root.style.position = Position.Absolute; root.style.left = 0; root.style.top = 0; root.style.right = 0; root.style.bottom = 0;
            parent.Add(root);
            tagLayer = new VisualElement { pickingMode = PickingMode.Ignore }; tagLayer.style.position = Position.Absolute;
            tagLayer.style.left = 0; tagLayer.style.top = 0; tagLayer.style.right = 0; tagLayer.style.bottom = 0; root.Add(tagLayer);

            var panel = new ScrollView(ScrollViewMode.Vertical); Box(panel);
            panel.style.position = Position.Absolute; panel.style.left = 10; panel.style.top = 10; panel.style.bottom = 78; panel.style.width = 300;
            root.Add(panel);
            var title = new Label("Полигон"); title.style.fontSize = 22; title.style.color = Gold; title.style.marginBottom = 4; panel.Add(title);
            var sub = new Label("Настоящие маленькие бои на движке, запись идёт по кругу. Потери рукопашной замедлены для показа. Щелчок — камера к станции.");
            sub.style.fontSize = 12; sub.style.color = Dim; sub.style.whiteSpace = WhiteSpace.Normal; sub.style.marginBottom = 8; panel.Add(sub);
            foreach (var s in ViewerScenes.PolygonStations)
            {
                var st = s;
                var b = new Button(() => Look(st)) { text = s.Staged || s.Missing != null ? s.Name + "  —  " + (s.Missing ?? "постановка") : s.Name };
                Btn(b); b.style.unityTextAlign = TextAnchor.MiddleLeft; b.style.whiteSpace = WhiteSpace.Normal; b.style.marginBottom = 3;
                if (s.Missing != null) b.style.color = Dim;
                panel.Add(b);
                var l = new Label(s.Name) { pickingMode = PickingMode.Ignore };
                l.style.position = Position.Absolute; l.style.fontSize = 13; l.style.color = s.Missing != null ? Dim : Pale;
                l.style.backgroundColor = new Color(0.10f, 0.085f, 0.07f, 0.72f); l.style.paddingLeft = 6; l.style.paddingRight = 6; l.style.paddingTop = 1; l.style.paddingBottom = 2;
                tagLayer.Add(l); tags.Add((l, s));
            }

            var bar = new VisualElement(); Box(bar); bar.style.flexDirection = FlexDirection.Row; bar.style.alignItems = Align.Center;
            bar.style.position = Position.Absolute; bar.style.left = 10; bar.style.bottom = 10; bar.style.height = 58;
            root.Add(bar);
            pauseBtn = new Button(() => { paused = !paused; Apply(); }) { text = "Пауза" }; Btn(pauseBtn); bar.Add(pauseBtn);
            slowBtn = new Button(() => { slow = !slow; Apply(); }) { text = "×0,25" }; Btn(slowBtn); bar.Add(slowBtn);
            var again = new Button(() => { if (rec != null) { viewer.T = 0; paused = false; Apply(); } }) { text = "С начала" }; Btn(again); bar.Add(again);
            var style = new Button(() => viewer.NextStyle()) { text = "Стиль снаряжения" }; Btn(style); bar.Add(style);
            var all = new Button(() => { if (rec != null) viewer.FitView(); }) { text = "Всё поле" }; Btn(all); bar.Add(all);
            var close = new Button(Close) { text = "Закрыть" }; Btn(close); bar.Add(close);
            status = new Label(); status.style.color = Pale; status.style.fontSize = 13; status.style.marginLeft = 12; status.style.marginRight = 6; bar.Add(status);
        }
        static void Box(VisualElement e)
        {
            e.style.backgroundColor = Ink; e.style.paddingLeft = 12; e.style.paddingRight = 10; e.style.paddingTop = 8; e.style.paddingBottom = 8;
            e.style.borderLeftWidth = 1; e.style.borderRightWidth = 1; e.style.borderTopWidth = 1; e.style.borderBottomWidth = 1;
            var c = new Color(0.55f, 0.44f, 0.24f); e.style.borderLeftColor = c; e.style.borderRightColor = c; e.style.borderTopColor = c; e.style.borderBottomColor = c;
        }
        static void Btn(Button b)
        {
            b.style.backgroundColor = new Color(0.22f, 0.19f, 0.15f); b.style.color = Pale; b.style.fontSize = 13; b.style.marginRight = 6;
            b.style.paddingLeft = 10; b.style.paddingRight = 10; b.style.paddingTop = 6; b.style.paddingBottom = 6;
            b.style.borderLeftWidth = 1; b.style.borderRightWidth = 1; b.style.borderTopWidth = 1; b.style.borderBottomWidth = 1;
            var c = new Color(0.42f, 0.34f, 0.2f); b.style.borderLeftColor = c; b.style.borderRightColor = c; b.style.borderTopColor = c; b.style.borderBottomColor = c;
        }

        public void Show()
        {
            root.RemoveFromClassList("hidden"); paused = false;
            if (rec != null) Attach(); else if (job == null) wantStart = true;
        }
        public void Hide() { root.AddToClassList("hidden"); viewer.Speed = 1; viewer.Insets = Vector4.zero; }
        void Close() { Hide(); pc.ReShow(); Closed?.Invoke(); }
        void Attach()
        {
            viewer.Insets = new Vector4(330, 0, 0, 80);
            viewer.SetLive(rec); viewer.T = 0; Apply();
        }
        void Apply()
        {
            if (rec == null) return;
            viewer.Speed = slow ? 0.25f : 1; viewer.Playing = !paused;
            pauseBtn.text = paused ? "Дальше" : "Пауза"; slowBtn.text = slow ? "×1" : "×0,25";
        }
        void Look(PolygonStation s)
        {
            if (rec == null) return;
            if (s.Hall != hall) { hall = s.Hall; rec = recs[hall]; Attach(); }   // станция в другом зале — сменить запись
            viewer.FitRect(s.X - s.R, s.Y - s.R * 0.6f, s.X + s.R, s.Y + s.R * 0.6f);
        }

        public void Tick()
        {
            if (!Visible) return;
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) { Close(); return; }
            // два боя разом движок не считает: ждём, пока заставка досчитает свой ход
            if (wantStart && !pc.ComputeBusy)
            {
                wantStart = false; note = "строю сцену";
                job = Task.Run(() => new[] { BattleRecord.Run(ViewerScenes.Polygon(0), s => note = "пары — " + s), BattleRecord.Run(ViewerScenes.Polygon(1), s => note = "строи — " + s) });
            }
            if (job != null && job.IsCompleted)
            {
                if (job.IsFaulted) { Debug.LogException(job.Exception); note = "ошибка: " + job.Exception.InnerException?.Message; }
                else { recs = job.Result; hall = 0; rec = recs[0]; Attach(); }
                job = null;
            }
            foreach (var (l, st) in tags) l.style.display = rec != null && viewer.Rec == rec && st.Hall == hall ? DisplayStyle.Flex : DisplayStyle.None;
            if (rec == null) { status.text = wantStart ? "Жду, пока досчитается заставка…" : "Считаю бои полигона: " + note; return; }
            if (viewer.Rec != rec) return;
            if (kb != null && kb.spaceKey.wasPressedThisFrame && !BattleViewer.KeysBlocked) { paused = !paused; Apply(); }
            if (!paused && viewer.T >= rec.Seconds - 0.05) { viewer.T = 0; viewer.Playing = true; }   // по кругу
            status.text = $"{viewer.T:0.0} из {rec.Seconds:0} с" + (slow ? " · замедление" : "") + " · пробел — пауза";
            // подписи над станциями: карта → экран → раскладка панели
            var vt = root.panel?.visualTree; float pw = vt != null && vt.layout.width > 0 ? vt.layout.width : Screen.width, k = pw / Screen.width;
            foreach (var (l, s) in tags)
            {
                var p = viewer.MapToScreen(new Vector2(s.X, s.Y - s.R * 0.6f));
                l.style.left = p.x * k - 60; l.style.top = (Screen.height - p.y) * k - 26;
            }
        }
    }
}
