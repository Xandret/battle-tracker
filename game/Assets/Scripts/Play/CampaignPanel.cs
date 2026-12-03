// ═══════════ CampaignPanel.cs — окна тестовой кампании (Campaign.cs) ═══════════
// Вступление и задача боя (цели, войско) → бой (табличка целей на поле) → итог боя → после третьего — анкета отзыва
// с кнопкой «Скопировать»: ответы вместе с итогами боёв и версией игры — в буфер, тестер вставляет их в Discord сам.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Journal.Play
{
    public sealed class CampaignPanel
    {
        readonly VisualElement root, box, goalsBox;
        readonly PlayController pc; readonly Action back;
        object shownFor;   // бой, по которому итог уже показан
        bool ending;
        public bool Visible => !root.ClassListContains("hidden");

        static readonly string[] Marks = { "Понятно ли, что делать", "Приказы и управление", "Картинка и анимации боя", "Интересно ли играть" };
        static readonly string[] Questions =
        {
            "Что понравилось больше всего?",
            "Что мешало или раздражало?",
            "Что было непонятно (цели, приказы, почему отряд сделал не то)?",
            "Ошибки и странности: что сломалось, где, на каком ходу?",
            "Противник: как вёл себя ИИ, было ли слишком легко или трудно?",
            "Что добавить или изменить в первую очередь?",
        };
        readonly List<TextField> answers = new List<TextField>(); readonly List<SliderInt> marks = new List<SliderInt>();

        public CampaignPanel(VisualElement parent, PlayController pc, Action back)
        {
            this.pc = pc; this.back = back;
            // табличка целей на поле — слева под кнопкой «Меню» (справа — итоги хода)
            goalsBox = new VisualElement(); goalsBox.AddToClassList("panel"); goalsBox.AddToClassList("hidden"); goalsBox.pickingMode = PickingMode.Ignore;
            goalsBox.style.position = Position.Absolute; goalsBox.style.left = 10; goalsBox.style.top = 56; goalsBox.style.width = 330;
            goalsBox.style.paddingLeft = 10; goalsBox.style.paddingRight = 10; goalsBox.style.paddingTop = 6; goalsBox.style.paddingBottom = 6; goalsBox.style.opacity = 0.92f;
            parent.Add(goalsBox);
            root = new VisualElement(); root.AddToClassList("menu"); root.AddToClassList("hidden"); parent.Add(root);
            var sv = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }; sv.AddToClassList("panel");
            sv.style.width = 760; sv.style.maxHeight = Length.Percent(88); sv.style.paddingLeft = 28; sv.style.paddingRight = 28; sv.style.paddingTop = 18; sv.style.paddingBottom = 18;
            root.Add(sv); box = sv;
            pc.Changed += OnChanged;
        }

        // ── кирпичи ──
        Label Text(string s, int size = 14, bool dim = false, bool bold = false)
        {
            var l = new Label(s); l.style.whiteSpace = WhiteSpace.Normal; l.style.fontSize = size; l.style.marginBottom = 6;
            if (dim) l.style.opacity = 0.7f; if (bold) l.style.unityFontStyleAndWeight = FontStyle.Bold;
            box.Add(l); return l;
        }
        void Title(string s) { var l = new Label(s); l.AddToClassList("menu-title"); l.style.whiteSpace = WhiteSpace.Normal; box.Add(l); }
        VisualElement Row() { var r = new VisualElement(); r.style.flexDirection = FlexDirection.Row; r.style.justifyContent = Justify.Center; r.style.marginTop = 12; box.Add(r); return r; }
        static Button Btn(VisualElement row, string text, Action act, bool gold = false)
        {
            var b = new Button(act) { text = text }; b.AddToClassList(gold ? "go-button" : "menu-close");
            if (gold) { b.style.width = StyleKeyword.Auto; b.style.paddingLeft = 24; b.style.paddingRight = 24; b.style.fontSize = 17; b.style.letterSpacing = 1; }
            b.style.marginLeft = 6; b.style.marginRight = 6; row.Add(b); return b;
        }
        static string Mark(int st) => st > 0 ? "✔" : st < 0 ? "✘" : "•";
        static Color MarkColor(int st) => st > 0 ? new Color(0.55f, 0.85f, 0.45f) : st < 0 ? new Color(0.95f, 0.45f, 0.4f) : new Color(0.9f, 0.86f, 0.75f);
        void GoalLines(VisualElement to, IEnumerable<(string text, bool main, int st)> goals, int size)
        {
            foreach (var (text, main, st) in goals)
            {
                var l = new Label($"{Mark(st)} {(main ? "Главная" : "Побочная")}: {text}"); l.style.whiteSpace = WhiteSpace.Normal; l.style.fontSize = size; l.style.color = MarkColor(st);
                if (main) l.style.unityFontStyleAndWeight = FontStyle.Bold; l.style.marginBottom = 3; to.Add(l);
            }
        }
        void Open() { root.RemoveFromClassList("hidden"); }
        public void Hide() => root.AddToClassList("hidden");
        void Close() { Hide(); back(); }

        // ── вход из главного меню ──
        public void Show()
        {
            if (Campaign.State == null) Campaign.Load();
            box.Clear(); Title(Campaign.Title); Text(Campaign.Intro);
            var row = Row();
            if (Campaign.State != null && Campaign.Finished) Btn(row, "К анкете отзыва", ShowFeedback, true);
            else if (Campaign.State != null) Btn(row, $"Продолжить — бой {Campaign.State.Index + 1} из {Campaign.Missions.Length}", ShowBrief, true);
            Btn(row, Campaign.State == null ? "Начать" : "Начать заново", () => { Campaign.StartNew(); ShowBrief(); }, Campaign.State == null);
            Btn(row, "Назад", Close);
            Open();
        }

        void ShowBrief()
        {
            var m = Campaign.Current; if (m == null) { ShowFeedback(); return; }
            box.Clear(); Title($"Бой {Campaign.State.Index + 1} из {Campaign.Missions.Length}: {m.Name}");
            Text(m.Brief); Text($"Ходов на бой: {m.MaxTurns}. Противником управляет ИИ.", 13, true);
            Text("Цели", 16, false, true);
            GoalLines(box, m.Goals.Select(g => (g.Text, g.Main, 0)), 14);
            Text("Твоё войско", 16, false, true).style.marginTop = 10;
            foreach (var u in Campaign.State.Roster) Text($"{u.Name} — {u.Men:0}" + (u.Men < u.Full ? $" из {u.Full:0}" : ""), 14);
            if (Campaign.State.Roster.Count == 0) Text("В строю никого не осталось — начни кампанию заново.", 14);
            var row = Row();
            if (Campaign.State.Roster.Count > 0) Btn(row, "В бой", StartBattle, true);
            Btn(row, "В главное меню", Close);
            Open();
        }

        void StartBattle()
        {
            Hide(); shownFor = null;
            pc.NewBattle(Campaign.MakeBattle);
            pc.LockSide = Campaign.Side; pc.ViewSide = Campaign.Side;   // туман: видишь то, что видят твои
            RefreshGoals();
        }

        // ── в бою: цели на поле; бой кончился — итог ──
        void OnChanged()
        {
            if (!Campaign.Active || pc.Game != Campaign.CurrentGame) { goalsBox.AddToClassList("hidden"); if (Campaign.Active && pc.Game != Campaign.CurrentGame) Campaign.Leave(); return; }
            if (pc.Phase == PlayPhase.Over && shownFor != (object)pc.Game) { shownFor = pc.Game; ShowResult(); return; }
            if (pc.Phase == PlayPhase.Showing) return;
            RefreshGoals();
            // главная цель решена между ходами (выполнена или провалена) — бой кончен, итог
            if (pc.Phase == PlayPhase.Orders && !pc.Deploying && !pc.MidTurn && pc.Summaries.Count > 0 && !ending)
            {
                var st = Campaign.Check(pc, false); var m = Campaign.Current; bool all = true, fail = false;
                for (int i = 0; i < st.Length; i++) if (m.Goals[i].Main) { all &= st[i] > 0; fail |= st[i] < 0; }
                if (all || fail) { ending = true; try { pc.EndBattle(); } finally { ending = false; } }
            }
        }
        void RefreshGoals()
        {
            var m = Campaign.Current; if (m == null || !Campaign.Active) { goalsBox.AddToClassList("hidden"); return; }
            goalsBox.Clear();
            var head = new Label($"{m.Name} · ход {Mathf.Min(pc.Summaries.Count + 1, m.MaxTurns)} из {m.MaxTurns}"); head.style.unityFontStyleAndWeight = FontStyle.Bold; head.style.marginBottom = 4; goalsBox.Add(head);
            var st = Campaign.Check(pc, false);
            GoalLines(goalsBox, m.Goals.Select((g, i) => (g.Text, g.Main, st[i])), 12);
            goalsBox.RemoveFromClassList("hidden");
        }

        void ShowResult()
        {
            goalsBox.AddToClassList("hidden");
            int total = Campaign.Missions.Length, idx = Campaign.State.Index;
            var r = Campaign.Finish(pc);
            box.Clear(); Title(r.Won ? $"«{r.Name}»: главная цель выполнена" : $"«{r.Name}»: главная цель не выполнена");
            Text($"Ходов: {r.Turns}. Твои: {r.MenStart:0} → {r.MenEnd:0}. Враг: {r.FoeStart:0} → {r.FoeEnd:0}.", 14, true);
            GoalLines(box, r.Goals.Select(g => (g.Text, g.Main, g.State)), 15);
            var row = Row();
            if (r.Won && idx + 1 < total) Btn(row, "К следующему бою", ShowBrief, true);
            else if (r.Won) Btn(row, "К анкете отзыва", ShowFeedback, true);
            else Btn(row, "Переиграть бой", () => { Campaign.CountAttempt(); StartBattle(); }, true);
            Btn(row, "Посмотреть поле", Hide);
            Btn(row, "В главное меню", () => { pc.LeaveBattle(); Close(); });
            Open();
        }

        // ── анкета ──
        void ShowFeedback()
        {
            box.Clear(); Title("Отзыв о кампании");
            Text("Ответь на вопросы — чем подробнее, тем полезнее. «Скопировать отзыв» положит в буфер ответы вместе с итогами боёв и версией игры: вставь их в Discord.");
            if (marks.Count == 0)
            {
                foreach (var q in Marks)
                {
                    var s = new SliderInt(q, 1, 5) { value = 3 }; s.style.marginBottom = 4; marks.Add(s);
                    var v = new Label("3"); v.style.width = 24; v.style.unityTextAlign = TextAnchor.MiddleRight; v.style.unityFontStyleAndWeight = FontStyle.Bold; s.Add(v);
                    s.RegisterValueChangedCallback(e => v.text = e.newValue.ToString());
                }
                foreach (var q in Questions) { var t = new TextField { multiline = true }; t.style.minHeight = 64; t.style.whiteSpace = WhiteSpace.Normal; t.style.marginBottom = 10; answers.Add(t);
                    var inp = t.Q(className: TextField.inputUssClassName);   // тёмное поле под цвет окна
                    if (inp != null) { inp.style.backgroundColor = new Color(0.12f, 0.1f, 0.08f); inp.style.color = new Color(0.93f, 0.89f, 0.8f); inp.style.borderTopColor = inp.style.borderBottomColor = inp.style.borderLeftColor = inp.style.borderRightColor = new Color(0.45f, 0.36f, 0.2f); inp.style.whiteSpace = WhiteSpace.Normal; inp.style.unityTextAlign = TextAnchor.UpperLeft; } }
            }
            Text("Оценки от 1 до 5", 16, false, true);
            foreach (var s in marks) box.Add(s);
            for (int i = 0; i < Questions.Length; i++) { Text(Questions[i], 15, false, true).style.marginTop = 8; box.Add(answers[i]); }
            var note = Text("", 13, true);
            var row = Row();
            Btn(row, "Скопировать отзыв", () =>
            {
                GUIUtility.systemCopyBuffer = Campaign.Report(Questions.Select((q, i) => (q, answers[i].value)), Marks.Select((q, i) => (q, marks[i].value)));
                note.text = "Скопировано — вставь в Discord (Ctrl+V).";
            }, true);
            Btn(row, "В главное меню", () => { pc.LeaveBattle(); Close(); });
            Open();
        }
    }
}
