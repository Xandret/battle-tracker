// ═══════════ PlayHud.cs — панели игры (И2, Г80): как в Total War, а не отладочные окошки ═══════════
// Сверху — ход, фаза, «Ход!», скорость показа, силы сторон; снизу — панель приказов с клавишами, вкладки сторон
// и карточки отрядов (род войск, бойцы, потери, БД, приказ, состояние); слева — выбранный отряд и что выйдет из
// приказа; справа — сводка хода (потери сторон и главные события, сырой журнал — под «Подробно»); слева во время хода —
// лента событий («бежит!», «натиск!», «сошлись») по мере показа; над отрядом под мышью — подсказка; над каждым отрядом — табличка (сторона, род войск,
// бойцы, имя), как в Iron Kings. Камера кадрирует бой в часть экрана, свободную от панелей. Разметка — PlayHud.uxml, облик — PlayHud.uss.
using System.Collections.Generic;
using System.Linq;
using BattleCore;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace Journal.Play
{
    [RequireComponent(typeof(UIDocument))]
    public sealed class PlayHud : MonoBehaviour
    {
        PlayController pc;
        Journal.Viewer.BattleViewer viewer;
        PlayBattle fittedFor, shownGame;                        // для какой битвы выбран первый кадр; для какой собраны таблички и карточки
        VisualElement tags, topBar, bottomDock;
        readonly Dictionary<Mover, Tag> tagOf = new Dictionary<Mover, Tag>();
        float lastDockH; int dockStable;                        // первый кадр — когда низ панелей (карточки) устоялся
        readonly List<(Tag t, Rect r)> placed = new List<(Tag, Rect)>();
        VisualElement root, hud, powerBox, notices, progressFill, speedGroup, detail, detailRows, ordersBar, sideTabs, cardsRow, tip, toast, over, logPanel, powerSeg1, powerSeg2;
        Label turnNumber, phaseText, phaseSub, detailName, detailType, detailOrder, detailPlan, tipName, tipLine1, tipLine2, toastText, overTitle, overSub, logTitle, powerName1, powerName2, powerNum1, powerNum2;
        Button goButton, pauseButton, speed1, speed2, speed4, againButton, menuButton, menuClose;
        VisualElement menu, menuList; Label menuStatus;
        LineupPanel lineup;                 // состав битвы из сохранения трекера (Г98)
        MainMenu mainMenu; SettingsPanel settings; ArmyBattlePanel armyBattle; CampaignPanel campaign;
        GmJournal journal; SurrenderDialog surrender; ReviewDialog review;   // журнал ГМа и капитуляция (Алекс 13.10)
        Polygon polygon;                    // полигон анимаций (В21)
        MapEditor mapEditor;                // редактор карт (Г102)   // главное меню, настройки, бой своими армиями
        VisualElement overTable; object overBuilt;   // итог битвы «кто сколько потерял» — строится раз на конец битвы
        ArmyEditor armies;                                      // редактор армий (Г93, шаг 1)
        bool menuBusy;
        Icon detailIcon;
        readonly Dictionary<string, VisualElement> orderBtn = new Dictionary<string, VisualElement>();
        readonly Dictionary<Mover, Card> cards = new Dictionary<Mover, Card>();
        int cardsSide = -1, cardsCount = -1, logShown = -1;
        VisualElement feed, summaryBox, detailsBox; Label detailsToggle; ScrollView detailsScroll;
        int feedFrame = -1; readonly Dictionary<long, float> pairShown = new Dictionary<long, float>();

        MenuMusic music;
        sealed class Tag { public VisualElement Root; public Label Men, Name, Cmd; public Icon Kind, State; }
        sealed class Card
        {
            public VisualElement Root, HpFill, MoFill; public Label Men, Flag, Ai; public Icon Order, State; public string FlagText = "";
        }

        // Start, а не OnEnable: корень UIDocument строится в его OnEnable — к Start он уже есть
        void Start()
        {
            pc = GetComponent<PlayController>();
            root = GetComponent<UIDocument>().rootVisualElement;
            hud = root.Q("hud"); tags = root.Q("tags"); topBar = root.Q("topBar"); bottomDock = root.Q("bottomDock");
            ApplyFont();
            turnNumber = root.Q<Label>("turnNumber"); phaseText = root.Q<Label>("phaseText"); phaseSub = root.Q<Label>("phaseSub");
            progressFill = root.Q("progressFill"); goButton = root.Q<Button>("goButton"); speedGroup = root.Q("speedGroup");
            pauseButton = root.Q<Button>("pauseButton"); speed1 = root.Q<Button>("speed1"); speed2 = root.Q<Button>("speed2"); speed4 = root.Q<Button>("speed4");
            powerSeg1 = root.Q("powerSeg1"); powerSeg2 = root.Q("powerSeg2"); powerName1 = root.Q<Label>("powerName1"); powerName2 = root.Q<Label>("powerName2"); powerNum1 = root.Q<Label>("powerNum1"); powerNum2 = root.Q<Label>("powerNum2");
            powerBox = root.Q("power"); notices = root.Q("notices");
            logPanel = root.Q("logPanel"); logTitle = root.Q<Label>("logTitle");
            detail = root.Q("detail"); detailRows = root.Q("detailRows"); detailIcon = root.Q<Icon>("detailIcon");
            detailName = root.Q<Label>("detailName"); detailType = root.Q<Label>("detailType"); detailOrder = root.Q<Label>("detailOrder"); detailPlan = root.Q<Label>("detailPlan");
            ordersBar = root.Q("ordersBar"); sideTabs = root.Q("sideTabs"); cardsRow = root.Q("cardsRow");
            tip = root.Q("tip"); tipName = root.Q<Label>("tipName"); tipLine1 = root.Q<Label>("tipLine1"); tipLine2 = root.Q<Label>("tipLine2");
            toast = root.Q("toast"); toastText = root.Q<Label>("toastText");
            over = root.Q("over"); overTitle = root.Q<Label>("overTitle"); overSub = root.Q<Label>("overSub"); againButton = root.Q<Button>("againButton");

            // звук интерфейса: любая кнопка — щелчок, «Ход!» — клинок из ножен
            root.RegisterCallback<ClickEvent>(e => { if (e.target is VisualElement ve && (ve is Button || ve.GetFirstAncestorOfType<Button>() != null)) Journal.Viewer.BattleAudio.Ui(ve == goButton || ve.GetFirstAncestorOfType<Button>() == goButton ? "go" : "click"); }, TrickleDown.TrickleDown);
            goButton.clicked += () => pc.Go();
            pauseButton.clicked += () => pc.Paused = !pc.Paused;
            speed1.clicked += () => pc.Speed = 1; speed2.clicked += () => pc.Speed = 2; speed4.clicked += () => pc.Speed = 4;
            menu = root.Q("menu"); menuList = root.Q("menuList"); menuStatus = root.Q<Label>("menuStatus");
            menuButton = root.Q<Button>("menuButton"); menuClose = root.Q<Button>("menuClose");
            againButton.clicked += ShowMenu;
            menuButton.clicked += ShowMain;
            menuButton.text = "Меню";
            menuClose.clicked += () => { menu.AddToClassList("hidden"); ShowMain(); };
            menuClose.text = "Назад";
            GameSettings.Init(GetComponent<UIDocument>()); GameSettings.ApplyAudio();
            music = gameObject.AddComponent<MenuMusic>();   // музыка заставки (Алекс 10.10.2026)
            armies = new ArmyEditor(hud);
            lineup = new LineupPanel(hud, (path, ids) => { pc.NewBattle(() => PlayScenarios.FromSave(path, ids)); menu.AddToClassList("hidden"); }, ShowMenu);
            armyBattle = new ArmyBattlePanel(hud, (a, b, map, seed, place) => { pc.NewBattle(() => PlayScenarios.FromArmies(a, b, map, seed, place)); menu.AddToClassList("hidden"); }, ShowMenu);
            settings = new SettingsPanel(hud, () => { if (!mapEditor.Visible) ShowMain(); });   // из меню редактора карт — назад в редактор
            settings.Changed += ApplySettings;
            mapEditor = new MapEditor(hud, pc, FindAnyObjectByType<Journal.Viewer.BattleViewer>());
            mainMenu = new MainMenu(hud, () => { }, ShowMenu, () => armies.Show(), () => mapEditor.Show(), settings.Show, Quit, () => pc.LeaveBattle(), () => surrender.Show(), () => review.Show(), () => polygon.Show(), () => campaign.Show());
            campaign = new CampaignPanel(hud, pc, ShowMain);   // Алекс 02.12.2026: тестовая кампания
            polygon = new Polygon(hud, pc, FindAnyObjectByType<Journal.Viewer.BattleViewer>()); polygon.Closed += ShowMain;
            journal = new GmJournal(hud, pc, () => review.Show()); surrender = new SurrenderDialog(hud, pc); review = new ReviewDialog(hud, pc);
            mapEditor.Closed += ShowMain;
            mapEditor.Settings = settings;   // «Настройки» в меню редактора (Алекс 11.10)
            mapEditor.Test += f => armyBattle.Show(null, f);
            armies.Closed += ShowMain;
            armies.PlayFile += path => armyBattle.Show(path);
            pc.MenuRequested += () => { ShowMain(); escHandled = true; };   // тот же Esc не должен сразу закрыть меню
            ApplySettings();
            overTable = new ScrollView(ScrollViewMode.Vertical); overTable.AddToClassList("over-table");
            againButton.parent.Insert(againButton.parent.IndexOf(againButton), overTable);
            var overLog = new Button(() => journal.Show()) { text = "Журнал боя" }; overLog.AddToClassList("menu-close"); overLog.style.marginBottom = 6;
            againButton.parent.Insert(againButton.parent.IndexOf(againButton), overLog);
            ShowMain();   // в начале — главное меню (под ним — поле-заставка)
            if (SmokeTest.On) StartCoroutine(SmokeTest.Run(pc, lineup, mainMenu));   // Journal.exe -smoke: проверка сборки без рук
            // сводка хода сворачивается в строку заголовка — щелчок по ней; метка ▾ / ▸ показывает, что так можно
            var logFold = root.Q<Label>("logFold"); var logHead = root.Q("logHead");
            logHead.tooltip = "Щелчок — свернуть или развернуть сводку хода";
            logHead.RegisterCallback<ClickEvent>(_ => { logPanel.ToggleInClassList("is-collapsed"); logFold.text = logPanel.ClassListContains("is-collapsed") ? "▸" : "▾"; });
            feed = root.Q("feed");
            var gmjOpen = new Label("Журнал ГМа — расчёты, весь бой (J)"); gmjOpen.AddToClassList("sum-toggle"); gmjOpen.AddToClassList("gmj-open"); logPanel.Add(gmjOpen);
            gmjOpen.RegisterCallback<ClickEvent>(_ => journal.Show());
            // сводка — в прокрутке: длинная (много событий и разбор адъютанта) не режется нижней кромкой панели, а «Подробно» остаётся видно
            var sumScroll = new ScrollView(ScrollViewMode.Vertical); sumScroll.AddToClassList("sum-scroll"); sumScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden; logPanel.Add(sumScroll);
            summaryBox = new VisualElement(); summaryBox.AddToClassList("sum-box"); sumScroll.Add(summaryBox);
            detailsToggle = new Label("Подробно ▸"); detailsToggle.AddToClassList("sum-toggle"); logPanel.Add(detailsToggle);
            detailsScroll = new ScrollView(ScrollViewMode.Vertical); detailsScroll.AddToClassList("sum-details"); detailsScroll.AddToClassList("hidden"); logPanel.Add(detailsScroll);
            detailsToggle.RegisterCallback<ClickEvent>(_ =>
            {
                bool open = detailsScroll.ClassListContains("hidden");
                detailsScroll.EnableInClassList("hidden", !open); detailsToggle.text = open ? "Подробно ▾  (сводка — ▴)" : "Подробно ▸";
                logPanel.EnableInClassList("is-details", open);   // открыт журнал — сводка свёрнута, журнал на всю панель (Алекс 11.10)
            });
            BuildOrders();
            pc.SetUiPicker(OverUi);
            viewer = FindAnyObjectByType<Journal.Viewer.BattleViewer>();
            if (viewer != null) viewer.OverExternalUi = OverUi;   // над панелями колесо и средняя кнопка камеру не двигают
        }

        // ── меню битв: учебное поле и сохранения трекера; большую битву строить ~секунду — сначала надпись, потом стройка ──
        void ShowMenu()
        {
            menuList.Clear(); menuStatus.text = "";
            foreach (var (name, note, make) in PlayScenarios.All())
            {
                var item = new VisualElement(); item.AddToClassList("menu-item");
                if (pc.Game != null && pc.Game.Name == name) item.AddToClassList("is-current");
                var n = new Label(name); n.AddToClassList("menu-item-name"); item.Add(n);
                var d = new Label(note); d.AddToClassList("menu-item-note"); item.Add(d);
                var mk = make; var nm = name;
                item.RegisterCallback<ClickEvent>(_ =>
                {
                    if (menuBusy) return;
                    menuBusy = true; menuStatus.text = $"Строю «{nm}»…";
                    root.schedule.Execute(() =>
                    {
                        try { pc.NewBattle(mk); menu.AddToClassList("hidden"); }
                        catch (System.Exception e) { Debug.LogException(e); menuStatus.text = "Не вышло: " + e.Message; }
                        menuBusy = false;
                    }).ExecuteLater(30);
                });
                menuList.Add(item);
            }
            // идёт битва — можно закончить её между ходами и посмотреть итог (Г98: сыграл 3 хода — увидел итог)
            if (pc.Game != null && pc.Phase == PlayPhase.Orders && pc.Summaries.Count > 0)
            {
                var end = new VisualElement(); end.AddToClassList("menu-item"); end.AddToClassList("menu-end");
                var en = new Label("Закончить битву — итог"); en.AddToClassList("menu-item-name"); end.Add(en);
                var ed = new Label($"«{pc.Game.Name}», сыграно ходов: {pc.Summaries.Count}. Кто сколько потерял — по сторонам и отрядам."); ed.AddToClassList("menu-item-note"); end.Add(ed);
                end.RegisterCallback<ClickEvent>(_ => { menu.AddToClassList("hidden"); pc.EndBattle(); });
                menuList.Insert(0, end);
            }
            if (pc.CanSurrender && pc.Chosen)
            {
                var sur = new VisualElement(); sur.AddToClassList("menu-item"); sur.AddToClassList("menu-end");
                var sn = new Label("Капитуляция"); sn.AddToClassList("menu-item-name"); sur.Add(sn);
                var sd = new Label("Одна из сторон сдаётся — битва кончается, победа другой стороне."); sd.AddToClassList("menu-item-note"); sur.Add(sd);
                sur.RegisterCallback<ClickEvent>(_ => { menu.AddToClassList("hidden"); surrender.Show(); });
                menuList.Insert(menuList.childCount > 0 && menuList[0].ClassListContains("menu-end") ? 1 : 0, sur);
            }
            // своя армия против армии: армии из редактора «Армии» (или из сохранений трекера), расстановка — сама
            var ab = new VisualElement(); ab.AddToClassList("menu-item"); ab.AddToClassList("menu-armies");
            var abn = new Label("⚔ Своя армия против армии"); abn.AddToClassList("menu-item-name"); ab.Add(abn);
            var abd = new Label("Армии из редактора «Армии»: на каждую сторону — файл и фракция, кто выйдет; карта — поле, лес, холмы, река, пустыня."); abd.AddToClassList("menu-item-note"); ab.Add(abd);
            ab.RegisterCallback<ClickEvent>(_ => { menu.AddToClassList("hidden"); armyBattle.Show(); });
            menuList.Insert(menuList.childCount > 0 && menuList[0].ClassListContains("menu-end") ? 1 : 0, ab);
            // сохранения трекера: открыть файл где угодно или из недавних — дальше выбор состава
            var open = new VisualElement(); open.AddToClassList("menu-item"); open.AddToClassList("menu-open");
            var on = new Label("Открыть сохранение трекера…"); on.AddToClassList("menu-item-name"); open.Add(on);
            var od = new Label("armiya_hodN.txt из любой папки: расстановка как в нём, состав выбираешь сам (для первой битвы — малый)."); od.AddToClassList("menu-item-note"); open.Add(od);
            open.RegisterCallback<ClickEvent>(_ =>
            {
                var f = FileDialog.OpenSave(FileDialog.LastDir());
                if (f == null) return;
                OpenLineup(f);
            });
            menuList.Add(open);
            // сохранения из папки Saves в списке не показываем (Алекс 10.10.2026) — открываются через «Открыть сохранение трекера…»
            menu.RemoveFromClassList("hidden");
        }

        // Esc в окне — на шаг назад: настройки, выбор битвы, состав → главное меню; главное меню в бою → к битве
        bool escHandled;
        void Back()
        {
            if (review.Visible) { review.Hide(); return; }
            if (surrender.Visible) { surrender.Hide(); return; }
            if (journal.Visible) { journal.Hide(); return; }
            if (armies.Visible) { armies.Escape(); return; }   // крупный вид, список файлов; само окно — своей кнопкой (правки)
            if (mapEditor.Visible) return;   // у редактора карт свой Esc — меню редактора
            if (mainMenu.Visible) { if (mainMenu.CanContinue) mainMenu.Hide(); return; }
            ShowMain();
        }

        // главное меню: при запуске и по Esc / «Меню» в бою; «Продолжить» — когда идёт выбранная игроком битва
        void ShowMain()
        {
            menu.AddToClassList("hidden"); lineup.Hide(); armyBattle.Hide(); settings.Hide();
            mainMenu.Show(pc.Game != null && pc.Chosen && pc.Phase != PlayPhase.Over);
        }
        void ApplySettings()
        {
            tags.style.display = GameSettings.Tags ? DisplayStyle.Flex : DisplayStyle.None;
            if (pc.Phase == PlayPhase.Orders) pc.Speed = GameSettings.Speed;
        }
        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void OpenLineup(string f)
        {
            if (lineup.Show(f)) { FileDialog.Remember(f); menu.AddToClassList("hidden"); }
            else menuStatus.text = $"Не читается как сохранение трекера: {System.IO.Path.GetFileName(f)}";
        }

        // Открыть экран по имени — чтобы снимать кадры интерфейса из кода (чат «Графика»), без мыши:
        // main, battles, settings, armies, map, map-folded, journal, over (закончить битву и показать итог),
        // cards-folded / cards (свернуть и вернуть карточки отрядов), log-folded / log (сводка хода), battle (закрыть окна)
        public void ShowScreen(string name)
        {
            if (name != "cards-folded" && name != "cards" && name != "log-folded" && name != "log")
            {
                menu.AddToClassList("hidden"); lineup.Hide(); armyBattle.Hide(); settings.Hide(); mainMenu.Hide(); journal.Hide();
                if (mapEditor.Visible && name != "map" && name != "map-folded") mapEditor.Hide();
                if (armies.Visible && name != "armies") armies.Hide();
            }
            switch (name)
            {
                case "main": ShowMain(); break;
                case "battles": ShowMenu(); break;
                case "settings": settings.Show(); break;
                case "armies": armies.Show(); break;
                case "map": if (!mapEditor.Visible) mapEditor.Show(); mapEditor.Fold(false, false); break;
                case "map-folded": if (!mapEditor.Visible) mapEditor.Show(); mapEditor.Fold(true, true); break;
                case "journal": journal.Show(); break;
                case "over": pc.EndBattle(); break;
                case "cards-folded": cardsFolded = true; break;
                case "cards": cardsFolded = false; break;
                case "log-folded": logPanel.AddToClassList("is-collapsed"); break;
                case "log": logPanel.RemoveFromClassList("is-collapsed"); break;
            }
        }

        // итог битвы: по сторонам и отрядам — было, убито, ранено, бежало, в строю (разница с началом битвы)
        void BuildOver()
        {
            overTable.Clear();
            var s = pc.Session; var b = pc.Battle;
            Label Cell(VisualElement row, string t, string cls) { var l = new Label(t); l.AddToClassList(cls); row.Add(l); return l; }
            VisualElement Row(VisualElement parent, string cls) { var r = new VisualElement(); r.AddToClassList("over-row"); if (cls != null) r.AddToClassList(cls); parent.Add(r); return r; }
            foreach (int side in s.Sides.Take(2))
            {
                var units = b.Movers.Where(m => PlayController.SideOf(m) == side && pc.AtStart.ContainsKey(m)).OrderByDescending(m => pc.AtStart[m].Men).ToList();
                double start = 0, killed = 0, wounded = 0, fled = 0, line = 0;
                var rows = new List<string[]>();
                foreach (var m in units)
                {
                    var u = m.P.U; var a = pc.AtStart[m];
                    double k = System.Math.Max(0, u.TotKilled - a.Killed), w = System.Math.Max(0, u.TotWounded - a.Wounded), now = System.Math.Max(0, u.Soldiers);
                    bool dead = u.Status == "destroyed" || now <= 0, gone = m.Gone, flee = m.Fleeing;
                    double f = !dead && (gone || flee) ? now : 0, l = !dead && !gone && !flee ? now : 0;
                    start += a.Men; killed += k; wounded += w; fled += f; line += l;
                    rows.Add(new[] { u.Name, $"{a.Men:0}", $"{k:0}", $"{w:0}", f > 0 ? $"{f:0}" : "—", $"{l:0}", dead ? "уничтожен" : gone ? "ушёл с поля" : flee ? "бежит" : "в строю" });
                }
                var head = Row(overTable, side == 1 ? "is-side1" : "is-side2"); head.AddToClassList("over-side");
                Cell(head, s.Name(side), "over-side-name");
                Cell(head, $"было {start:0} · потеряно {start - line - fled:0} (убито {killed:0}, ранено {wounded:0}) · бежало {fled:0} · в строю {line:0}", "over-side-sum");
                var hr = Row(overTable, "over-hdr");
                foreach (var (t, c) in new[] { ("Отряд", "oc-name"), ("было", "oc-num"), ("убито", "oc-num"), ("ранено", "oc-num"), ("бежало", "oc-num"), ("в строю", "oc-num"), ("", "oc-state") }) Cell(hr, t, c);
                foreach (var r in rows)
                {
                    var row = Row(overTable, null);
                    Cell(row, r[0], "oc-name"); for (int i = 1; i <= 5; i++) Cell(row, r[i], "oc-num"); Cell(row, r[6], "oc-state");
                }
            }
        }

        // Шрифт с кириллицей и засечками из системы (Palatino, Georgia…); нет — шрифт темы
        void ApplyFont()
        {
            foreach (var fam in new[] { "Palatino Linotype", "Book Antiqua", "Georgia", "Cambria" })
            {
                FontAsset f = null;
                try { f = FontAsset.CreateFontAsset(fam, "Regular"); } catch { }
                if (f == null) continue;
                hud.style.unityFontDefinition = FontDefinition.FromSDFFont(f);
                return;
            }
        }

        // Мышь над панелью — карте клики не достаются
        bool OverUi(Vector2 screen)
        {
            var panel = root?.panel;
            if (panel == null) return false;
            var pos = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screen.x, Screen.height - screen.y));
            var picked = panel.Pick(pos);
            return picked != null && picked != hud && picked != root;
        }

        // ── панель приказов: значок, подпись, клавиша (Г80) ──
        // строи (Г101 глубина, Г106 фигуры): одна кнопка «Строй» в панели — над ней ряд всех строев по группам
        VisualElement formPop; Icon formIcon;
        readonly Dictionary<string, VisualElement> formBtn = new Dictionary<string, VisualElement>();
        static readonly (string kind, string label, string group, string tip)[] Forms =
        {
            ("f-skirmish", "Цепь", "Глубина", "Вдвое мельче строя по столу: шире фронт, меньше шеренг"),
            ("f-line", "Линия", "Глубина", "Строй по столу"),
            ("f-deep", "Глубокий", "Глубина", "Глубокий строй: вдвое больше шеренг, уже фронт"),
            ("f-column", "Колонна", "Глубина", "Колонна: вчетверо глубже — для узостей и марша"),
            ("f-open", "Разомкнуть", "Ряды", "Разомкнутые ряды: шире интервалы — меньше потерь от стрел, слабее в рукопашной"),
            ("f-close", "Сомкнуть", "Ряды", "Сомкнутые ряды: плечом к плечу — крепче в рукопашной, уязвимее для стрел"),
            ("f-wedge", "Клин", "Фигура", "Клин: острие вперёд — пробить строй врага"),
            ("f-crescent", "Полумесяц", "Фигура", "Полумесяц: крылья вперёд — охватить врага с флангов"),
            ("f-square", "Каре", "Фигура", "Каре: лицом на все четыре стороны — против конницы"),
            ("f-circle", "Круг", "Фигура", "Круг: оборона со всех сторон, когда окружили"),
        };
        void ToggleForms(bool? show = null)
        {
            bool on = show ?? formPop.ClassListContains("hidden");
            formPop.EnableInClassList("hidden", !on);
        }
        void PickForm(string kind)
        {
            switch (kind)
            {
                case "f-skirmish": pc.SetFormation(0.5); break;
                case "f-line": pc.SetFormation(1); break;
                case "f-deep": pc.SetFormation(2); break;
                case "f-column": pc.SetFormation(4); break;
                default: pc.SetShape(kind.Substring(2)); break;
            }
            ToggleForms(false);
        }

        void BuildOrders()
        {
            ordersBar.Clear(); orderBtn.Clear(); formBtn.Clear();
            VisualElement Btn(string kind, string label, string key, System.Action act, string tipText)
            {
                // значок и ярлык клавиши — в одном ряду (значок слева, клавиша в правом углу), название — строкой ниже:
                // всё в потоке раскладки, поэтому «ПКМ» не ложится на значок ни при каком масштабе окна
                var b = new VisualElement(); b.AddToClassList("order-btn");
                var top = new VisualElement(); top.AddToClassList("order-top"); top.pickingMode = PickingMode.Ignore; b.Add(top);
                var ic = new Icon(kind); ic.AddToClassList("order-icon"); top.Add(ic);
                if (key != null) { var k = new Label(key); k.AddToClassList("order-key"); k.pickingMode = PickingMode.Ignore; top.Add(k); }
                else b.AddToClassList("no-key");
                var l = new Label(label); l.AddToClassList("order-label"); l.pickingMode = PickingMode.Ignore; b.Add(l);
                b.tooltip = tipText;
                if (act != null) b.RegisterCallback<ClickEvent>(_ => act());
                // состояние «нажата» (USS: .is-down — вдавленная плитка): у простого элемента нет :active, ставим класс сами
                b.RegisterCallback<PointerDownEvent>(_ => b.AddToClassList("is-down"));
                b.RegisterCallback<PointerUpEvent>(_ => b.RemoveFromClassList("is-down"));
                b.RegisterCallback<PointerLeaveEvent>(_ => b.RemoveFromClassList("is-down"));
                return b;
            }
            void Add(string kind, string label, string key, System.Action act, string tipText) { var b = Btn(kind, label, key, act, tipText); ordersBar.Add(b); orderBtn[kind] = b; }
            // ряд строев — над панелью приказов
            if (formPop == null)
            {
                formPop = new VisualElement(); formPop.AddToClassList("formation-pop"); formPop.AddToClassList("panel"); formPop.AddToClassList("frame"); formPop.AddToClassList("hidden");
                ordersBar.parent.Insert(ordersBar.parent.IndexOf(ordersBar), formPop);
            }
            formPop.Clear();
            string grp = null; VisualElement row = null;
            foreach (var f in Forms)
            {
                if (f.group != grp)
                {
                    if (grp != null) { var sep = new VisualElement(); sep.AddToClassList("formation-sep"); formPop.Add(sep); }
                    grp = f.group;
                    var col = new VisualElement(); col.AddToClassList("formation-col"); formPop.Add(col);
                    var gl = new Label(grp); gl.AddToClassList("formation-group"); col.Add(gl);
                    row = new VisualElement(); row.AddToClassList("formation-row"); col.Add(row);
                }
                string kind = f.kind;
                var b = Btn(kind, f.label, null, () => PickForm(kind), f.tip); b.AddToClassList("formation-btn");
                b.RegisterCallback<PointerEnterEvent>(_ => pc.FormHover = kind); b.RegisterCallback<PointerLeaveEvent>(_ => { if (pc.FormHover == kind) pc.FormHover = null; });
                row.Add(b); formBtn[kind] = b;
            }
            Add("move", "Идти", "ПКМ", null, "ПКМ по земле — идти; протянуть — куда встать лицом");
            Add("attack", "Атаковать", "ПКМ", null, "ПКМ по врагу — атаковать; стрелки — стрелять");
            Add("charge", "Натиск", "Alt", () => { if (pc.Selection.Any(m => Units.IsCav(m.P.U))) pc.ChargeMode = !pc.ChargeMode; else pc.Say("Натиск — только конница"); }, "Следующая атака — с натиском (только конница, разбег ≥ 50 м по чистому)");
            Add("hold", "Держать", "Д", () => pc.Hold(), "Стоять на месте");
            Add("retreat", "Отступить", "О", () => pc.Retreat(), "Пятиться лицом к врагу на половине нормы");
            Add("rally", "Сплотить", "С", () => pc.Rally(), "Бегущим: когда враг дальше 150 м — бросок d100 ≤ дисциплина");
            Add("follow", "Следом", "Л", () => pc.ToggleFollow(), "Идти следом за отрядом — своим или вражеским: нажми (Л), потом ПКМ по нему; или Ctrl + ПКМ. Отряд держится рядом с целью и сам в бой не вступает; напали — отвечает. Цель пропала — встаёт.");
            Add("cancel", "Отменить", "⌫", () => pc.Cancel(), "Снять новый приказ — отряд продолжит прежний");
            // построение (Г101, Г106): кнопка «Строй» — значок текущего строя, щелчок — ряд всех строев над панелью
            Add("formation", "Строй", "▴", () => ToggleForms(), "Строй отряда: глубина, ряды, фигура. Перестраиваются на месте, бойцы идут на новые места шагом");
            formIcon = orderBtn["formation"].Q<Icon>(); formIcon.Kind = "f-line";
            // Г104: гарнизон — пехота на ближайшую стену фронтом наружу (до первого хода — сразу, потом — идёт)
            Add("wall", "На стену", "Н", () => pc.WallSelected(), "Пехота — на ближайшую стену (до 60 м) фронтом наружу; кто не влез — во дворе. Можно и перетащить отряд на стену до первого хода");
            // Г108: поединок полководцев — потом ПКМ по вражескому отряду с полководцем
            Add("duel", "Поединок", "П", () => pc.ToggleDuel(), "Вызвать вражеского полководца на поединок: нажми, потом ПКМ по его отряду (до 80 м). Отказ бьёт по боевому духу его войска");
            Hint(orderBtn["duel"], () => pc.DuelWhy(pc.Selected) is string w ? $"Поединок сейчас нельзя: {w}." : "Вызвать вражеского полководца на поединок: нажми (П), потом ПКМ по его отряду. Отказ бьёт по боевому духу его войска");
        }

        void LateUpdate()
        {
            var lk = pc?.ViewRec;
            if (lk == null) LateBody(); else lock (lk) LateBody();
        }
        void LateBody()
        {
            if (pc?.Session == null || turnNumber == null) return;
            pc.Blocked = !menu.ClassListContains("hidden") || journal.Visible || surrender.Visible || review.Visible || armies.Visible || lineup.Visible || mainMenu.Visible || settings.Visible || armyBattle.Visible || mapEditor.Visible || campaign.Visible;
            mapEditor.Tick(); polygon.Tick();
            if (polygon.Visible) pc.Blocked = true;
            pc.ViewerHeld = polygon.Visible;
            hud.EnableInClassList("is-bare", !pc.Chosen || mapEditor.Visible || polygon.Visible);   // поле-заставка за главным меню — без панелей битвы
            pc.DemoHold = mapEditor.Visible || armies.Visible || polygon.Visible;   // в редакторах заставка не водит камеру
            tags.style.display = GameSettings.Tags && pc.Chosen && !mapEditor.Visible && !polygon.Visible ? DisplayStyle.Flex : DisplayStyle.None;   // и без табличек отрядов
            // музыка — в меню и пока битва не выбрана; бой под ней тише
            if (music != null) { music.Want = mainMenu.Visible || !pc.Chosen || !menu.ClassListContains("hidden") || lineup.Visible || armyBattle.Visible; Journal.Viewer.BattleAudio.Duck = music.Want ? 0.35f : 1; }
            var kb = UnityEngine.InputSystem.Keyboard.current;
            // печатают в поле (имя отряда у ГМа, поиск…) — клавиши не игре; щелчок по карте — поле отпускает
            var focused = hud.panel?.focusController?.focusedElement as VisualElement;
            bool typing = false; for (var e = focused; e != null; e = e.parent) if (e.ClassListContains("unity-base-text-field")) { typing = true; break; }
            var ms = UnityEngine.InputSystem.Mouse.current;
            if (typing && ms != null && (ms.leftButton.wasPressedThisFrame || ms.rightButton.wasPressedThisFrame))
            {
                var mp = ms.position.ReadValue(); var picked = hud.panel.Pick(RuntimePanelUtils.ScreenToPanel(hud.panel, new Vector2(mp.x, Screen.height - mp.y)));
                if (picked == null || picked == hud) { focused.Blur(); typing = false; }
            }
            Journal.Viewer.BattleViewer.KeysBlocked = typing;
            if (kb != null && kb.jKey.wasPressedThisFrame && !typing && pc.Chosen && pc.Session != null && (journal.Visible || !pc.Blocked)) journal.Toggle();
            journal.Tick();
            if (kb != null && kb.escapeKey.wasPressedThisFrame && typing) { focused.Blur(); escHandled = true; }   // Esc в поле — выйти из поля
            if (kb != null && kb.escapeKey.wasPressedThisFrame && pc.Blocked && !escHandled) Back();
            escHandled = false;
            if (viewer != null) viewer.InputBlocked = pc.Blocked && !(mapEditor.Visible && !mapEditor.Typing && !settings.Visible) && !polygon.Visible;   // в редакторе карт камера своя   // набор текста в окнах не двигает камеру
            var s = pc.Session; var bt = pc.Battle;
            if (shownGame != pc.Game)   // новая битва: таблички, вкладки, карточки, журнал — заново; кадр — когда низ устоится
            {
                shownGame = pc.Game; tags.Clear(); tagOf.Clear(); sideTabs.Clear(); cardsCount = -1; logShown = -1;
                feed.Clear(); feedFrame = -1; pairShown.Clear();
                fittedFor = null; dockStable = 0; lastDockH = -1;
            }
            float ny = powerBox.worldBound.yMax;   // всплывающая строка и поединки — сразу под верхней панелью, какой бы высоты она ни была
            notices.style.top = float.IsNaN(ny) || ny <= 0 ? 118 : ny + 6;
            Frame();
            Tags();
            bool orders = pc.Phase == PlayPhase.Orders, showing = pc.Phase == PlayPhase.Showing;
            // верх
            int turn = showing ? s.Turn - (s.Phase == BattleCore.Phase.Playing ? 0 : 1) : s.Turn;
            turnNumber.text = Mathf.Max(1, turn).ToString();
            double tin = pc.ShowTime - pc.TurnStartTime;
            phaseText.text = pc.Phase == PlayPhase.Over ? "Битва окончена" : pc.Deploying ? "Расстановка" : orders ? "Приказы" : pc.Paused ? "Пауза" : "Идёт ход";
            goButton.text = pc.Deploying ? "К БОЮ" : "ХОД!";
            phaseSub.text = orders && pc.Dragging ? "Колесо — повернуть строй · Q/E — по 15° · тяни слева направо — фронт вперёд · Shift — приказ следом" : orders && pc.MidTurn ? $"Пауза посреди хода ({tin:0.0} с): приказы — с этого мига · Enter — дальше" : orders ? (pc.DeployWall ? "Отпусти — отряд встанет на стену фронтом наружу" : pc.GateHover >= 0 ? "Щелчок по воротам — открыть или закрыть" : pc.CanDeploy ? (pc.DeployDragging && !pc.DeployOk ? "Здесь не встать: за своей зоной или нет места" : "ЛКМ — тянуть отряд · ПКМ протяжкой — встать линией под углом · Q/E — повернуть") : $"Новых приказов: {s.Pending.Count} · ПКМ по врагу — атака · Ctrl + ПКМ по отряду — идти следом · Shift + ПКМ — приказ в очередь · Enter — «Ход!»") : showing ? (pc.Computing && GameSettings.ComputeFirst ? $"Считаю ход… {pc.ComputeProgress * 100:0}%" : $"{tin:0.0} с из {bt.R.Move.TurnSec:0} · пробел — пауза" + (pc.ShowLag < 0.85f ? $" · счёт не успевает — показ ×{pc.ShowLag * pc.Speed:0.0}" : "")) : s.Outcome ?? "";
            progressFill.style.width = Length.Percent(showing ? (float)(100 * tin / bt.R.Move.TurnSec) : orders ? 0 : 100);
            goButton.EnableInClassList("hidden", !orders);
            speedGroup.EnableInClassList("hidden", !showing);
            pauseButton.text = pc.Paused ? "▶" : "❚❚";
            speed1.EnableInClassList("is-on", Mathf.Approximately(pc.Speed, 1)); speed2.EnableInClassList("is-on", Mathf.Approximately(pc.Speed, 2)); speed4.EnableInClassList("is-on", Mathf.Approximately(pc.Speed, 4));
            Power(s);
            Duels(s);
            Hints();
            SideTabs(s);
            Cards(s);
            Detail();
            Orders();
            Tip();
            Log(s);
            Feed();
            toast.EnableInClassList("hidden", Time.time > pc.ToastUntil || string.IsNullOrEmpty(pc.Toast));
            toastText.text = pc.Toast;
            over.EnableInClassList("hidden", pc.Phase != PlayPhase.Over || !menu.ClassListContains("hidden") || lineup.Visible || mainMenu.Visible || settings.Visible || armyBattle.Visible || armies.Visible || campaign.Visible);
            hud.EnableInClassList("is-over", !over.ClassListContains("hidden"));   // под окном итога панели боя не нужны — их края торчали из-за окна
            if (pc.Phase == PlayPhase.Over)
            {
                overTitle.text = pc.EndedByPlayer ? "Итог битвы" : s.Outcome ?? "Битва окончена";
                overSub.text = (pc.EndedByPlayer ? $"Битва остановлена после хода {pc.Summaries.Count}" : $"Ходов: {pc.Summaries.Count}") + $" · «{pc.Game.Name}»";
                if (overBuilt != (object)pc.Game) { overBuilt = pc.Game; BuildOver(); }
            }
        }

        void Power(BattleSession s)
        {
            var sides = s.Sides.Take(2).ToArray();
            if (sides.Length < 2) return;
            // туман (Г107): чужих — только кого видно, и словами-округлением («≈ 1 200»)
            double Sum(int sd) => s.UnitsOf(sd).Where(m => PlayController.Present(m) && pc.SeenNow(m)).Sum(m => m.P.U.Soldiers);
            double a = Sum(sides[0]), b = Sum(sides[1]);
            float share = (float)(a + b <= 0 ? 0.5 : a / (a + b));
            powerSeg1.style.width = Length.Percent(100 * share); powerSeg2.style.width = Length.Percent(100 * (1 - share));
            string N(int sd, double v) => pc.ViewSide > 0 && pc.ViewSide != sd ? $"видно ≈ {System.Math.Round(v / 100) * 100:0}" : $"{v:0}";
            // число — отдельной подписью: длинное имя стороны сокращается многоточием, число видно всегда
            powerName1.text = s.Name(sides[0]); powerNum1.text = N(sides[0], a); powerNum2.text = N(sides[1], b); powerName2.text = s.Name(sides[1]);
        }

        // ── поединки (Г108): вызовы — «принять / отказаться»; идущий поединок — полоса сверху с ранами и «к поединку» ──
        VisualElement duelBox; int duelShown = -1; string duelKey;
        void Duels(BattleSession s)
        {
            if (duelBox == null)
            {
                duelBox = new VisualElement(); duelBox.AddToClassList("duel-box"); duelBox.pickingMode = PickingMode.Ignore;
                notices.Add(duelBox);
            }
            var bt = pc.Battle; var sb = new System.Text.StringBuilder();
            bool orders = pc.Phase == PlayPhase.Orders;
            if (orders) foreach (var c in bt.Challenges) sb.Append(c.from.P.U.Id).Append('>').Append(c.to.P.U.Id).Append(';');
            var d = pc.ActiveDuel();
            if (d != null) sb.Append($"d{d.A}-{d.B}-{d.WoundsA}-{d.WoundsB}-{d.Over}-{d.Winner}");
            string key = sb.ToString();
            if (key == duelKey) return;
            duelKey = key; duelBox.Clear();
            if (orders)
                foreach (var c in bt.Challenges.ToList())
                {
                    var ca = pc.CommanderOf(c.from); var cb = pc.CommanderOf(c.to);
                    var row = new VisualElement(); row.AddToClassList("duel-row"); row.AddToClassList("panel");
                    row.Add(new Label($"⚔ «{ca?.Name}» ({ca?.Valor:0}) вызывает «{cb?.Name}» ({cb?.Valor:0}) на поединок — ответ за «{s.Name(PlayController.SideOf(c.to))}»") { name = "duel-text" });
                    var to = c.to;
                    var yes = new Button(() => pc.AnswerDuel(to, true)) { text = "Принять" }; yes.AddToClassList("army-btn"); yes.AddToClassList("is-gold");
                    var no = new Button(() => pc.AnswerDuel(to, false)) { text = "Отказаться" }; no.AddToClassList("army-btn");
                    row.Add(yes); row.Add(no); duelBox.Add(row);
                }
            if (d != null)
            {
                var row = new VisualElement(); row.AddToClassList("duel-row"); row.AddToClassList("panel");
                string Pips(int w) => new string('●', w) + new string('○', Mathf.Max(0, 3 - w));
                string head = d.Over || d.Winner >= 0
                    ? $"⚔ Поединок окончен: «{(d.Winner == d.A ? d.NameA : d.NameB)}» одолел «{(d.Winner == d.A ? d.NameB : d.NameA)}»{(d.LoserKilled ? " — убит" : " — ранен")}"
                    : $"⚔ Поединок: «{d.NameA}» (доблесть {d.ValorA:0}, раны {Pips(d.WoundsA)})  против  «{d.NameB}» (доблесть {d.ValorB:0}, раны {Pips(d.WoundsB)})";
                row.Add(new Label(head));
                var go = new Button(() => pc.LookAtDuel(pc.ActiveDuel())) { text = "К поединку" }; go.AddToClassList("army-btn");
                row.Add(go); duelBox.Add(row);
            }
        }

        // ── Г116а: всплывающие подсказки — при наведении на приказ, кнопку или цифру отряда, через 0,4 с; текст — tooltip элемента
        // (в игре Unity сам его не показывает) или живой текст (hints) — для чисел, что меняются ──
        Label hintBox; VisualElement hintOn; float hintSince;
        readonly Dictionary<VisualElement, System.Func<string>> hints = new Dictionary<VisualElement, System.Func<string>>();
        static readonly Dictionary<string, string> DetailHints = new Dictionary<string, string>
        {
            ["Бойцов"] = "Сколько бойцов в строю сейчас и сколько было в начале битвы. Убитые и раненые выбывают из строя.",
            ["Боевой дух"] = "БД. Падает от потерь, удара во фланг или тыл, засады, проигранного поединка; растёт от победы и полководца. Чем ниже, тем ближе отряд к бегству.",
            ["Дисциплина"] = "Выучка: по ней бросают проверки на бегство и «сплотить» бегущих (d100 ≤ дисциплина).",
            ["Усталость"] = "Копится на марше, бегом и в рукопашной; отдых — стоя.",
            ["Норма хода"] = "Сколько метров отряд проходит за ход (15 с) по ровному полю; лес, холм, брод и строй в беспорядке — медленнее.",
            ["Местность"] = "Что под отрядом и что это даёт по правилам: ход медленнее или быстрее, укрытие от стрел (на сколько меньше урона), усталость, нельзя ли натиск, обзор; на высоте — удар сверху сильнее, снизу слабее.",
        };
        void Hint(VisualElement e, System.Func<string> text) { hints[e] = text; }
        void Hints()
        {
            if (hintBox == null)
            {
                hintBox = new Label(); hintBox.AddToClassList("hint-box"); hintBox.AddToClassList("hidden"); hintBox.pickingMode = PickingMode.Ignore;
                root.Add(hintBox);
            }
            if (root.panel == null) return;   // панель ещё не готова (выход из игры, перестройка)
            var mp = Mouse.current?.position.ReadValue() ?? Vector2.zero;
            var pos = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(mp.x, Screen.height - mp.y));
            VisualElement on = null; string text = null;
            for (var e = root.panel.Pick(pos); e != null && e != root; e = e.parent)
            {
                if (hints.TryGetValue(e, out var f)) { text = f(); on = e; break; }
                if (!string.IsNullOrEmpty(e.tooltip)) { text = e.tooltip; on = e; break; }
            }
            if (on != hintOn) { hintOn = on; hintSince = Time.unscaledTime; }
            bool show = on != null && !string.IsNullOrEmpty(text) && Time.unscaledTime - hintSince > 0.4f;
            hintBox.EnableInClassList("hidden", !show);
            if (!show) return;
            hintBox.text = text;
            float w = float.IsNaN(hintBox.resolvedStyle.width) ? 280 : hintBox.resolvedStyle.width, h = float.IsNaN(hintBox.resolvedStyle.height) ? 40 : hintBox.resolvedStyle.height;
            var size = root.layout.size;
            float x = Mathf.Min(pos.x + 16, size.x - w - 6), y = pos.y + 20 + h > size.y - 6 ? pos.y - h - 10 : pos.y + 20;
            hintBox.style.left = Mathf.Max(6, x); hintBox.style.top = Mathf.Max(6, y);
            hintBox.BringToFront();
        }

        // в схватке ли отряд сейчас — по записи (колонны боя меняет поток счёта хода, перебирать их отсюда нельзя)
        bool FightingNow(Mover m)
        {
            var rec = viewer?.Rec; int i = pc.Battle.Movers.IndexOf(m);
            if (rec == null || i < 0 || rec.Fights.Count == 0) return false;
            var pairs = rec.Fights[Mathf.Clamp((int)(viewer.T / rec.Dt), 0, rec.Fights.Count - 1)];
            foreach (var x in pairs) if (x == i) return true;
            return false;
        }

        Label viewTab, allTab, cardsTab; bool cardsFolded;   // карточки отрядов свёрнуты (вкладка «Отряды ▾») — полю больше места; помним между битвами
        void SideTabs(BattleSession s)
        {
            if (sideTabs.childCount != s.Sides.Count() + 3)   // + «Все», «Вид» и «Отряды» (свернуть карточки)
            {
                sideTabs.Clear();
                foreach (var side in s.Sides)
                {
                    var t = new Label(s.Name(side)); t.AddToClassList("side-tab"); t.AddToClassList("side-" + side);
                    int sd = side; t.RegisterCallback<ClickEvent>(_ => { pc.CardsAll = false; pc.ActiveSide = sd; pc.Select(null); if (pc.ViewSide > 0) pc.ViewSide = sd; });
                    t.userData = side; sideTabs.Add(t);
                }
                // ГМ (Г112): «Все» — карточки обеих сторон, приказы за любую без переключения
                allTab = new Label("Все"); allTab.AddToClassList("side-tab"); allTab.userData = 0; allTab.tooltip = "Карточки обеих сторон разом: выбирай любой отряд и отдавай приказ без переключения стороны (вид ГМа)";
                allTab.RegisterCallback<ClickEvent>(_ => pc.CardsAll = true); sideTabs.Add(allTab);
                // чьими глазами (Г18): ГМ — видно всё; сторона — туман войны для чужих
                viewTab = new Label(); viewTab.AddToClassList("side-tab"); viewTab.AddToClassList("view-tab");
                viewTab.tooltip = "Чьими глазами смотреть (М): ГМ видит всё, сторона — только тех чужих, кого видит";
                viewTab.RegisterCallback<ClickEvent>(_ => pc.CycleView()); viewTab.userData = -1; sideTabs.Add(viewTab);
                // свернуть карточки: панель приказов и вкладки остаются, ряд карточек уходит — камера сама берёт освободившееся место
                cardsTab = new Label(); cardsTab.AddToClassList("side-tab"); cardsTab.AddToClassList("fold-tab");
                cardsTab.tooltip = "Свернуть или развернуть карточки отрядов — без них полю больше места (отряды выбираются и на карте)";
                cardsTab.RegisterCallback<ClickEvent>(_ => cardsFolded = !cardsFolded); cardsTab.userData = -2; sideTabs.Add(cardsTab);
            }
            foreach (var t in sideTabs.Children()) t.EnableInClassList("is-on", (int)t.userData == pc.ActiveSide && !(pc.CardsAll && pc.ViewSide == 0) || (int)t.userData == 0 && pc.CardsAll && pc.ViewSide == 0);
            if (allTab != null) allTab.EnableInClassList("hidden", pc.ViewSide != 0);
            if (viewTab != null) viewTab.text = pc.ViewSide == 0 ? "Вид: ГМ" : $"Вид: {s.Name(pc.ViewSide)}";
            if (cardsTab != null) cardsTab.text = cardsFolded ? "Отряды ▴" : "Отряды ▾";
            cardsRow.EnableInClassList("is-folded", cardsFolded);
        }

        // ── карточки отрядов активной стороны ──
        void Cards(BattleSession s)
        {
            bool all = pc.CardsAll && pc.ViewSide == 0;
            var units = (all ? s.Battle.Movers.OrderBy(PlayController.SideOf).ToList() : s.UnitsOf(pc.ActiveSide).ToList());
            if (cardsSide != (all ? 0 : pc.ActiveSide) || cardsCount != units.Count) BuildCards(units);
            foreach (var kv in cards)
            {
                var m = kv.Key; var c = kv.Value; var u = m.P.U;
                double start = pc.Game.StartMen.TryGetValue(m, out var sm) ? sm : u.Soldiers;
                float hp = (float)(start <= 0 ? 0 : u.Soldiers / start);
                c.Men.text = $"{u.Soldiers:0}";
                c.HpFill.style.width = Length.Percent(100 * Mathf.Clamp01(hp));
                c.HpFill.EnableInClassList("is-low", hp < 0.5f);
                c.MoFill.style.width = Length.Percent(100 * pc.MoraleBar(m));
                c.Root.EnableInClassList("is-selected", pc.IsSelected(m));
                bool present = PlayController.Present(m);
                c.Root.EnableInClassList("is-out", !present);
                string flag = m.Gone ? "УШЁЛ" : u.Status == "destroyed" || u.Soldiers <= 0 ? "УНИЧТОЖЕН" : m.Fleeing ? (m.RallyPending ? "СПЛАЧИВАЮТ" : "БЕЖИТ") : u.Morale <= 0 ? "СЛОМЛЕН" : u.Morale < 20 ? "ДРОГНУЛ" : "";
                c.FlagText = flag; c.Flag.text = flag; c.Flag.EnableInClassList("hidden", flag == "");
                c.Root.EnableInClassList("is-flagged", flag != "");   // флаг встаёт на место имени (USS), в мини-карточке — красная рамка
                var o = s.OrderOf(m);
                c.Order.Kind = o == null ? "hold" : OrderIcon(o);
                c.Order.EnableInClassList("is-new", s.Pending.ContainsKey(m));
                bool fighting = FightingNow(m);
                c.State.Kind = m.Fleeing ? "flee" : fighting ? "fight" : u.Morale <= 0 ? "broken" : "";
                c.State.EnableInClassList("hidden", c.State.Kind == "");
                c.Ai.EnableInClassList("hidden", pc.ViewSide != 0 && pc.ViewSide != PlayController.SideOf(m) || pc.AiTaskOf(m) == null);
            }
        }
        void BuildCards(List<Mover> units)
        {
            foreach (var c0 in cards.Values) c0.Root.Query<VisualElement>().ForEach(e => hints.Remove(e));   // подсказки старых карточек (и вложенных значков)
            foreach (var c0 in cards.Values) hints.Remove(c0.Root);
            cardsRow.Clear(); cards.Clear();
            bool compact = units.Count > 10;   // много отрядов — мини-карточки в несколько рядов
            cardsRow.EnableInClassList("is-compact", compact); bottomDock.EnableInClassList("is-wide", compact);
            cardsSide = pc.CardsAll && pc.ViewSide == 0 ? 0 : pc.ActiveSide; cardsCount = units.Count;
            foreach (var m in units)
            {
                var c = new Card { Root = new VisualElement() };
                c.Root.AddToClassList("card");
                var stripe = new VisualElement(); stripe.AddToClassList("card-stripe"); stripe.AddToClassList("side-" + PlayController.SideOf(m)); c.Root.Add(stripe);
                // верх: приказ — род войск — состояние, каждый в своей ячейке; ниже имя (или флаг «БЕЖИТ» на его месте),
                // бойцы с меткой «ИИ» рядом, полосы. Ничего не стоит поверх другого — всё в потоке раскладки
                var top = new VisualElement(); top.AddToClassList("card-top"); c.Root.Add(top);
                c.Order = new Icon("hold"); c.Order.AddToClassList("card-order"); c.Order.pickingMode = PickingMode.Position; top.Add(c.Order);   // значок ловит мышь — у приказа своя подсказка
                var ic = new Icon(Icon.OfType(pc.Game.Tpl.TryGetValue(m, out var tpl) ? tpl : "", m.P.U.Type)); ic.AddToClassList("card-icon"); top.Add(ic);
                var slot = new VisualElement(); slot.AddToClassList("card-slot"); top.Add(slot);
                c.State = new Icon(""); c.State.AddToClassList("card-state"); slot.Add(c.State);
                var name = new Label(m.P.U.Name); name.AddToClassList("card-name"); c.Root.Add(name);
                c.Flag = new Label(); c.Flag.AddToClassList("card-flag"); c.Flag.AddToClassList("hidden"); c.Root.Add(c.Flag);
                var foot = new VisualElement(); foot.AddToClassList("card-foot"); c.Root.Add(foot);
                c.Men = new Label(); c.Men.AddToClassList("card-men"); foot.Add(c.Men);
                c.Ai = new Label("ИИ"); c.Ai.AddToClassList("card-ai"); c.Ai.AddToClassList("hidden"); foot.Add(c.Ai);
                var hp = new VisualElement(); hp.AddToClassList("bar"); c.HpFill = new VisualElement(); c.HpFill.AddToClassList("bar-fill"); hp.Add(c.HpFill); c.Root.Add(hp);
                var mo = new VisualElement(); mo.AddToClassList("bar"); c.MoFill = new VisualElement(); c.MoFill.AddToClassList("bar-fill"); c.MoFill.AddToClassList("morale"); mo.Add(c.MoFill); c.Root.Add(mo);
                var mm = m;
                c.Root.RegisterCallback<ClickEvent>(e => { if (e.ctrlKey) pc.Toggle(mm); else pc.Select(mm); if (e.clickCount >= 2) pc.FocusOn(mm); });   // Ctrl — к группе; двойной — камера к отряду
                c.Root.RegisterCallback<PointerEnterEvent>(_ => pc.UiHover = mm);
                c.Root.RegisterCallback<PointerLeaveEvent>(_ => { if (pc.UiHover == mm) pc.UiHover = null; });
                var cc = c;
                Hint(c.Root, () => $"{mm.P.U.Name}: {mm.P.U.Soldiers:0} бойцов, БД {pc.MoraleText(mm)}{(cc.FlagText != "" ? " · " + cc.FlagText.ToLowerInvariant() : "")}.\nЩелчок — выбрать, Ctrl — добавить к группе, двойной — камера к отряду.");
                Hint(hp, () => $"Бойцы: {mm.P.U.Soldiers:0} из {(pc.Game.StartMen.TryGetValue(mm, out var s0) ? s0 : mm.P.U.Soldiers):0} в начале битвы");
                Hint(mo, () => $"Боевой дух: {pc.MoraleText(mm)}");
                Hint(c.Order, () => $"Приказ: {OrderText(pc.Session.OrderOf(mm))}" + (pc.Session.Pending.ContainsKey(mm) ? " (новый, уйдёт по «Ход!»)" : ""));
                Hint(c.Ai, () => { var t = pc.AiTaskOf(mm); return t == null ? null : $"Поручение ИИ: {pc.AiText(t)}" + (t.Why != "" ? $"\nПоследнее решение: {t.Why}" : "") + "\nПриказ на этот ход от ГМа важнее — ИИ его не тронет."; });
                cardsRow.Add(c.Root); cards[m] = c;
            }
        }
        static string OrderIcon(MoveOrder o) => o.Kind switch
        {
            OrderKind.Attack => o.Charge ? "charge" : "attack",
            OrderKind.Hold => "hold",
            OrderKind.Retreat => "retreat",
            OrderKind.Follow => "follow",
            OrderKind.Rally => "rally",
            _ => "move",
        };

        // ── выбранный отряд и что выйдет из приказа ──
        void Detail()
        {
            var m = pc.Selected;
            detail.EnableInClassList("hidden", m == null);
            if (m == null) return;
            var u = m.P.U;
            detailIcon.Kind = Icon.OfType(pc.Game.Tpl.TryGetValue(m, out var tpl) ? tpl : "", u.Type);
            detailName.text = u.Name;
            int more = pc.Selection.Count - 1;
            detailType.text = $"{TypeName(u)} · {pc.Session.Name(PlayController.SideOf(m))}" + (more > 0 ? $" · и ещё {more} в группе" : "");
            double start = pc.Game.StartMen.TryGetValue(m, out var sm) ? sm : u.Soldiers;
            var st = Units.MoraleStage(u.Morale);
            if (pc.IsFoe(m))
            {
                // отряд врага: числа — на глаз (до десятков), дух — словом, приказа и замысла ИИ не видно
                Rows(("Бойцов", $"видно ≈ {System.Math.Round(u.Soldiers / 10) * 10:0}"), ("Боевой дух", pc.MoraleText(m)), ("Норма хода", $"{BattleMap.UnitSpeed(u, pc.Battle.R):0} м"), ("Местность", TerrainText(m)));
                detailOrder.text = "Отряд врага: приказать ему нельзя.";
                Adjutant(); GmBox();
                detailPlan.RemoveFromClassList("is-bad"); detailPlan.RemoveFromClassList("is-good"); detailPlan.text = "";
                return;
            }
            Rows(("Бойцов", $"{u.Soldiers:0} из {start:0}"), ("Боевой дух", pc.MoraleText(m)), ("Дисциплина", $"{u.Discipline:0}"), ("Усталость", $"{u.Fatigue:0}%"),
                 ("Норма хода", $"{BattleMap.UnitSpeed(u, pc.Battle.R):0} м"), ("Местность", TerrainText(m)));
            var o = pc.Session.OrderOf(m);
            var task = pc.ViewSide == 0 || pc.ViewSide == PlayController.SideOf(m) ? pc.AiTaskOf(m) : null;
            detailOrder.text = "Приказ: " + OrderText(o) + (pc.Session.Pending.ContainsKey(m) ? " (новый)" : "")
                + (task != null ? $"\nИИ: {pc.AiText(task)}" + (task.Why != "" ? $" — {task.Why}" : "") : "");
            Adjutant();
            GmBox();
            var p = pc.Dragging ? pc.DragPreview : pc.PreviewOf(m);
            detailPlan.RemoveFromClassList("is-bad"); detailPlan.RemoveFromClassList("is-good");
            detailPlan.text = p == null ? "" : PlanText(p);
            if (p?.ChargeOk == false || p?.Note != null && p.Note.Contains("нет")) detailPlan.AddToClassList("is-bad");
            else if (p?.ChargeOk == true || p?.InRange == true) detailPlan.AddToClassList("is-good");
        }
        // местность под отрядом и что она даёт по правилам (Алекс 13.10: «видеть баффы и дебаффы от местности») — числа
        // из Rules.Map (движок), здесь только подписи
        string TerrainText(Mover m)
        {
            var u = m.P.U; var R = pc.Battle.R;
            var g = BattleMap.GroundUnder(u, pc.Battle.Geo, R);
            if (g == null || g.Key == null || g.Share < 0.5) return g != null && g.Z > 0 ? $"поле, высота {g.Z:0}" : "поле";   // вид — если он под большей частью строя
            var parts = new List<string> { g.Name.ToLowerInvariant() + (g.Z > 0 ? $", высота {g.Z:0}" : "") };
            if (R.Map.Terrain.TryGetValue(g.Key, out var t))
            {
                if (t.Move != null) { double k = t.Move[Units.IsCav(u) ? 1 : 0]; if (System.Math.Abs(k - 1) > 1e-9) parts.Add(k > 1 ? $"ход медленнее в {k:0.#} раза" : $"ход быстрее ×{1 / k:0.#}"); }
                if (t.Cover > 0) parts.Add($"стрелы −{t.Cover:0}%");
                if (t.Fatigue > 0) parts.Add($"устаёт ×{t.Fatigue:0.#}");
                if (t.NoCharge) parts.Add("без натиска");
                if (t.Sight != null) parts.Add($"обзор {t.Sight:0} м");
            }
            if (g.Z > 0) parts.Add($"сверху ×{R.Map.Height.DownhillMelee:0.##}");
            if (m.Garrisoned) parts.Add("на стене");
            return string.Join(" · ", parts);
        }
        // ── Г116б: адъютант — замечания к приказу: пока тянешь ПКМ — живые, по отдаче — всплывают на 8 с ──
        VisualElement adjBox; string adjKey;
        void Adjutant()
        {
            if (adjBox == null)
            {
                adjBox = new VisualElement(); adjBox.AddToClassList("adj-box"); adjBox.pickingMode = PickingMode.Ignore;
                detailPlan.parent.Insert(detailPlan.parent.IndexOf(detailPlan) + 1, adjBox);
            }
            List<string> L;
            if (pc.Dragging) L = pc.DragAdvice;
            else if (Time.time < pc.AdviceUntil) L = pc.Advice.Select(a => pc.Advice.Select(x => x.m).Distinct().Count() > 1 ? $"«{a.m.P.U.Name}»: {a.text}" : a.text).ToList();
            else L = new List<string>();
            string key = string.Join("\n", L);
            if (key == adjKey) return;
            adjKey = key; adjBox.Clear();
            adjBox.EnableInClassList("hidden", L.Count == 0);
            if (L.Count == 0) return;
            adjBox.Add(Line("Адъютант:", "adj-head"));
            foreach (var h in L) { var l = Line("• " + h, "adj-line"); l.EnableInClassList("is-important", PlayController.IsImportant(h)); adjBox.Add(l); }
        }

        // ── Г112: раздел ГМа под панелью отряда — «ГМ ▸» раскрывает: БД и усталость выбранных ±, модификаторы БД по таблице этапа 3
        // (отряду или всей его стороне), отмена правки, последние правки. Только в виде ГМа и между ходами ──
        VisualElement gmBox, gmBody, gmMenRow; Label gmHead, gmFatigue, gmMorale, gmMen, gmLogLabel; DropdownField gmMod, gmTpl, gmSide, gmAi; bool gmOpen; string gmKey;
        Button gmRemove, gmAdd, gmSub, gmRollback, gmMid; IntegerField gmAddMen; TextField gmAddName;
        void GmBox()
        {
            if (gmBox == null)
            {
                gmBox = new VisualElement(); gmBox.AddToClassList("gm-box"); detail.Add(gmBox);
                gmHead = new Label("ГМ ▸"); gmHead.AddToClassList("gm-head"); gmHead.tooltip = "Инструменты ГМа: правка боевого духа и усталости, модификаторы БД по таблице, отмена";
                gmHead.RegisterCallback<ClickEvent>(_ => { gmOpen = !gmOpen; gmKey = null; }); gmBox.Add(gmHead);
                gmBody = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }; gmBody.AddToClassList("gm-body"); gmBox.Add(gmBody);   // на низком экране — прокрутка, а не за край
                VisualElement Line2(string label, out Label val, System.Action<double> step, string tipText, double mul = 1)
                {
                    var r = new VisualElement(); r.AddToClassList("gm-row");
                    var k = new Label(label); k.AddToClassList("gm-key"); r.Add(k);
                    foreach (var d in new[] { -10.0, -5.0 }) { var dd = d * mul; var b = new Button(() => step(dd)) { text = $"{dd:0}" }; b.AddToClassList("gm-btn"); r.Add(b); }
                    val = new Label(); val.AddToClassList("gm-val"); r.Add(val);
                    foreach (var d in new[] { 5.0, 10.0 }) { var dd = d * mul; var b = new Button(() => step(dd)) { text = $"+{dd:0}" }; b.AddToClassList("gm-btn"); r.Add(b); }
                    r.tooltip = tipText; gmBody.Add(r); return r;
                }
                Line2("БД", out gmMorale, d => pc.GmMorale(pc.Selection, d), "Боевой дух выбранных отрядов — правка ГМа, с журналом и отменой");
                Line2("Усталость", out gmFatigue, d => pc.GmFatigue(pc.Selection, d), "Усталость выбранных, % — правка ГМа");
                gmMenRow = Line2("Бойцов", out gmMen, d => pc.GmSoldiers(pc.Selected, d), "Численность выбранного отряда ±50/±100 — до первого хода (строй раскладывается заново)", 10);
                gmMod = new DropdownField("Модификатор", pc.MoraleMods.Select(x => $"{x.name} {(x.value >= 0 ? "+" : "")}{x.value:0}").ToList(), 0); gmMod.AddToClassList("gm-mod"); gmBody.Add(gmMod);
                var mr = new VisualElement(); mr.AddToClassList("gm-row"); mr.AddToClassList("gm-wrap");
                var toUnit = new Button(() => pc.GmMod(pc.Selection, gmMod.index)) { text = "Выбранным" }; toUnit.AddToClassList("army-btn"); toUnit.AddToClassList("small"); mr.Add(toUnit);
                var toSide = new Button(() => { if (pc.Selected != null) pc.GmMod(pc.SideUnits(PlayController.SideOf(pc.Selected)), gmMod.index); }) { text = "Всей стороне" }; toSide.AddToClassList("army-btn"); toSide.AddToClassList("small"); mr.Add(toSide);
                gmSub = new Button(() => { var m0 = pc.Selected; if (m0?.P.U.SubfactionId != null) pc.GmMod(pc.Battle.Movers.Where(x => x.P.U.SubfactionId == m0.P.U.SubfactionId && PlayController.SideOf(x) == PlayController.SideOf(m0)), gmMod.index); }) { text = "Подфракции" };
                gmSub.AddToClassList("army-btn"); gmSub.AddToClassList("small"); gmSub.tooltip = "Модификатор — всем отрядам подфракции выбранного"; mr.Add(gmSub);
                var undo = new Button(() => pc.GmUndo()) { text = "Отменить" }; undo.AddToClassList("army-btn"); undo.AddToClassList("small"); mr.Add(undo);
                gmBody.Add(mr);
                // состав (до первого хода): убрать выбранный, добавить новый — шаблон, сторона, бойцов, имя, потом щелчок по карте
                var rr = new VisualElement(); rr.AddToClassList("gm-row"); rr.AddToClassList("gm-wrap");
                gmRemove = new Button(() => pc.GmRemove(pc.Selected)) { text = "Убрать с поля" }; gmRemove.AddToClassList("army-btn"); gmRemove.AddToClassList("small"); rr.Add(gmRemove);
                gmMid = new Button(() => pc.EnterMidOrders()) { text = "Приказы сейчас" }; gmMid.AddToClassList("army-btn"); gmMid.AddToClassList("small");
                gmMid.tooltip = "Посреди хода, на паузе: отдать приказы, которые подействуют с этого мига (бой пересчитывается до паузы — тот же, что показан)";
                rr.Add(gmMid);
                gmRollback = new Button(() => pc.RollbackTurn()) { text = "Откатить ход" }; gmRollback.AddToClassList("army-btn"); gmRollback.AddToClassList("small");
                gmRollback.tooltip = "Вернуть бой к началу прошлого хода: бойцы, потери, БД, журнал — как были; приказы — отдать заново (до 5 ходов назад)";
                rr.Add(gmRollback);
                gmBody.Add(rr);
                gmTpl = new DropdownField("Новый отряд", Templates.Base.Select(x => x.Name).ToList(), 1); gmTpl.AddToClassList("gm-mod"); gmBody.Add(gmTpl);
                gmSide = new DropdownField("Сторона", new List<string> { "1", "2" }, 0); gmSide.AddToClassList("gm-mod"); gmBody.Add(gmSide);
                gmAddMen = new IntegerField("Бойцов") { value = 500 }; gmAddMen.AddToClassList("gm-mod"); gmBody.Add(gmAddMen);
                gmAddName = new TextField("Имя") { value = "" }; gmAddName.AddToClassList("gm-mod"); gmBody.Add(gmAddName);
                gmAdd = new Button(() => pc.GmStartAdd(Templates.Base[System.Math.Max(0, gmTpl.index)].Id, System.Math.Max(0, gmSide.index) + 1, gmAddMen.value, gmAddName.value)) { text = "Поставить щелчком по карте" };
                gmAdd.AddToClassList("army-btn"); gmAdd.AddToClassList("small"); gmBody.Add(gmAdd);
                // Г113: поручения ИИ — выбранным или всей стороне; цель — щелчком; «Снять» — вернуть в руки ГМа
                gmAi = new DropdownField("ИИ", PlayController.AiKinds.Select(k => k.name).ToList(), 0); gmAi.AddToClassList("gm-mod"); gmBody.Add(gmAi);
                gmAi.tooltip = "ИИ сам раздаёт приказы отрядам с поручением в каждый «Ход!», видя только то, что видит их сторона. Отряд, которому ты отдал приказ на этот ход, ИИ не тронет";
                gmAi.RegisterValueChangedCallback(_ => gmAi.tooltip = PlayController.AiKinds[System.Math.Max(0, gmAi.index)].tip);
                var ar = new VisualElement(); ar.AddToClassList("gm-row"); ar.AddToClassList("gm-wrap");
                var aiSel = new Button(() => pc.AiStart(gmAi.index, pc.Selection, 0)) { text = "Выбранным" }; aiSel.AddToClassList("army-btn"); aiSel.AddToClassList("small"); ar.Add(aiSel);
                var aiSide = new Button(() => { if (pc.Selected != null) pc.AiStart(gmAi.index, null, PlayController.SideOf(pc.Selected)); }) { text = "Всей стороне" }; aiSide.AddToClassList("army-btn"); aiSide.AddToClassList("small"); ar.Add(aiSide);
                aiSide.tooltip = "Поручение всем отрядам стороны выбранного — например, отдать врагу ИИ-противника";
                var aiOff = new Button(() => pc.AiClear(pc.Selection, 0)) { text = "Снять" }; aiOff.AddToClassList("army-btn"); aiOff.AddToClassList("small"); ar.Add(aiOff);
                aiOff.tooltip = "Снять поручение ИИ с выбранных — приказы снова отдаёшь сам";
                var aiOffSide = new Button(() => { if (pc.Selected != null) pc.AiClear(null, PlayController.SideOf(pc.Selected)); }) { text = "Снять со стороны" }; aiOffSide.AddToClassList("army-btn"); aiOffSide.AddToClassList("small"); ar.Add(aiOffSide);
                gmBody.Add(ar);
                gmLogLabel = new Label(); gmLogLabel.AddToClassList("gm-log"); gmBody.Add(gmLogLabel);
            }
            bool can = pc.ViewSide == 0;
            gmBox.EnableInClassList("hidden", !can);
            if (!can) return;
            var m = pc.Selected; bool edit = pc.GmCanEdit;
            string key = $"{gmOpen}|{edit}|{m?.P.U.Morale}|{m?.P.U.Fatigue}|{m?.P.U.Soldiers}|{pc.GmLog.Count}|{pc.GmUndoCount}|{pc.Selection.Count}|{pc.GmRosterWhy}|{pc.Session.SideNames.Count}|{pc.TurnSnapCount}|{pc.CanMidOrders}|{pc.MidTurn}";
            if (key == gmKey) return;
            gmKey = key;
            gmHead.text = gmOpen ? "ГМ ▾" : "ГМ ▸";
            gmBody.EnableInClassList("hidden", !gmOpen);
            gmBody.SetEnabled(edit || pc.CanMidOrders);
            if (gmMid != null) gmMid.SetEnabled(pc.CanMidOrders);
            if (m == null) return;
            string more = pc.Selection.Count > 1 ? $" (и ещё {pc.Selection.Count - 1})" : "";
            gmMorale.text = $"{m.P.U.Morale:0}{more}"; gmFatigue.text = $"{m.P.U.Fatigue:0}%"; gmMen.text = $"{m.P.U.Soldiers:0}";
            bool roster = pc.GmRosterWhy == null;
            gmMenRow.SetEnabled(roster); gmRemove.SetEnabled(roster); gmAdd.SetEnabled(roster); gmRollback.SetEnabled(pc.TurnSnapCount > 0);
            gmSub.EnableInClassList("hidden", m.P.U.SubfactionId == null);   // подфракция есть только у отрядов из файла армии
            gmMenRow.tooltip = roster ? "Численность выбранного отряда ±50/±100: меньше — лишние уходят с хвоста строя без павших, больше — строй собирается заново" : "Численность — " + pc.GmRosterWhy;
            gmSide.choices = pc.Session.Sides.Select(sd => pc.Session.Name(sd)).ToList();
            gmLogLabel.text = (edit ? "" : "Правки — между ходами.\n") + string.Join("\n", pc.GmLog.Skip(System.Math.Max(0, pc.GmLog.Count - 4)));
        }

        void Rows(params (string k, string v)[] rows)
        {
            while (detailRows.childCount < rows.Length)
            {
                var r = new VisualElement(); r.AddToClassList("detail-row");
                var k = new Label(); k.AddToClassList("detail-key"); var v = new Label(); v.AddToClassList("detail-val");
                r.Add(k); r.Add(v); detailRows.Add(r);
                Hint(r, () => DetailHints.TryGetValue(k.text, out var h) ? h : null);
            }
            for (int i = rows.Length; i < detailRows.childCount; i++) detailRows[i].style.display = DisplayStyle.None;   // лишние строки (панель врага короче)
            for (int i = 0; i < rows.Length; i++)
            {
                var r = detailRows[i];
                r.style.display = DisplayStyle.Flex; ((Label)r[0]).text = rows[i].k; ((Label)r[1]).text = rows[i].v;
            }
        }
        string OrderText(MoveOrder o)
        {
            if (o == null) return "стоять";
            switch (o.Kind)
            {
                case OrderKind.Attack: { var t = pc.Battle.ById(o.TargetId); return (o.Charge ? "натиск на " : "атаковать ") + $"«{t?.P.U.Name}»"; }
                case OrderKind.Hold: return "держать позицию";
                case OrderKind.Retreat: return "отступить";
                case OrderKind.Follow: { var t = pc.Battle.ById(o.TargetId); return $"идти следом за «{t?.P.U.Name}»"; }
                case OrderKind.Rally: return "сплотиться";
                default: return "идти";
            }
        }
        static string PlanText(OrderPreview p)
        {
            var parts = new List<string>();
            if (p.Note != null) parts.Add(p.Note);
            if (p.InRange != null) parts.Add(p.InRange == true ? $"достаёт: {p.Gap:0} из {p.Range:0} м" : $"не достаёт: {p.Gap:0} м при дальности {p.Range:0} — подойдёт");
            if (p.Cost > 0) parts.Add(p.ReachThisTurn ? $"дойдёт за ход ({p.Cost:0} м нормы)" : $"за ход {p.ThisTurn:0} из {p.Cost:0} м нормы");
            if (p.ChargeOk == true) parts.Add("натиск: разбега хватит");
            else if (p.ChargeOk == false) parts.Add("натиск: " + p.ChargeWhy);
            return string.Join(" · ", parts);
        }
        static string TypeName(Unit u) => u.Type switch
        {
            "cavalry" => "конница", "archer" => "стрелки", "pike" => "пикинёры", _ => "пехота",
        };

        void Orders()
        {
            bool can = pc.Phase == PlayPhase.Orders && pc.Selection.Count > 0;
            bool anyFlee = pc.Selection.Any(m => m.Fleeing), anyLine = pc.Selection.Any(m => !m.Fleeing);
            bool anyWall = pc.HasWalls && pc.Selection.Any(m => !m.Fleeing && m.P.U.Type != "cavalry");
            foreach (var kv in orderBtn)
            {
                bool on = can && (kv.Key == "charge" ? pc.Selection.Any(m => !m.Fleeing && Units.IsCav(m.P.U)) : kv.Key == "rally" ? anyFlee : kv.Key == "wall" ? anyWall : kv.Key == "duel" ? pc.DuelMode || pc.DuelWhy(pc.Selected) == null : kv.Key == "cancel" || anyLine);
                kv.Value.EnableInClassList("is-off", !on);
            }
            orderBtn["charge"].EnableInClassList("is-on", pc.ChargeMode);
            orderBtn["duel"].EnableInClassList("is-on", pc.DuelMode); orderBtn["follow"].EnableInClassList("is-on", pc.FollowMode);
            string rn = pc.Selected != null && pc.Battle != null ? pc.Battle.RanksName(pc.Selected.P.U) : null;
            string cur = "f-line";
            foreach (var (k, name) in new[] { ("f-skirmish", "цепь"), ("f-line", "линия"), ("f-deep", "глубокий строй"), ("f-column", "колонна") })
            {
                bool on = rn == name && !pc.Selected.Fleeing;
                formBtn[k].EnableInClassList("is-on", on); if (on) cur = k;
            }
            string sh = pc.ShapeOf(pc.Selected);   // Г106: фигура строя (клин, каре…), null — нет
            foreach (var kv in formBtn)
            {
                bool shape = kv.Key != "f-skirmish" && kv.Key != "f-line" && kv.Key != "f-deep" && kv.Key != "f-column";
                if (shape) { bool on = sh != null && kv.Key == "f-" + sh; kv.Value.EnableInClassList("is-on", on); if (on) cur = kv.Key; }
                kv.Value.EnableInClassList("is-soon", shape && !pc.ShapesReady);
                kv.Value.EnableInClassList("is-off", !can || !anyLine);
            }
            if (formIcon != null && formIcon.Kind != cur) formIcon.Kind = cur;
            orderBtn["formation"].EnableInClassList("is-on", !formPop.ClassListContains("hidden"));
            if (!can && !formPop.ClassListContains("hidden")) ToggleForms(false);
        }

        // ── подсказка над отрядом под мышью ──
        void Tip()
        {
            var m = pc.Hover;
            tip.EnableInClassList("hidden", m == null);
            if (m == null) return;
            var u = m.P.U;
            tipName.text = u.Name;
            tipLine1.text = $"{pc.Session.Name(PlayController.SideOf(m))} · {u.Soldiers:0} бойцов";
            tipLine2.text = m.Fleeing ? "бежит" : $"БД {pc.MoraleText(m)}";
            var mp = Mouse.current?.position.ReadValue() ?? Vector2.zero;
            var pos = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(mp.x, Screen.height - mp.y));
            // у правого и нижнего края подсказка переворачивается на другую сторону от мыши, а не уходит за экран
            float tw = float.IsNaN(tip.resolvedStyle.width) ? 200 : tip.resolvedStyle.width, tph = float.IsNaN(tip.resolvedStyle.height) ? 60 : tip.resolvedStyle.height;
            var size = root.layout.size;
            tip.style.left = Mathf.Max(6, pos.x + 18 + tw > size.x - 6 ? pos.x - tw - 12 : pos.x + 18);
            tip.style.top = Mathf.Max(6, pos.y + 14 + tph > size.y - 6 ? pos.y - tph - 10 : pos.y + 14);
        }

        // ── кадр: панели занимают верх и низ экрана — камера кадрирует бой в остаток; в начале битвы — оба войска ──
        void Frame()
        {
            if (viewer == null || root.panel == null || float.IsNaN(root.layout.height) || root.layout.height <= 0) return;
            float k = Screen.height / root.layout.height;   // пикселей экрана на единицу панели
            float top = powerBox.worldBound.yMax * k, bottom = (root.layout.height - bottomDock.worldBound.yMin) * k;
            if (float.IsNaN(top) || float.IsNaN(bottom)) return;
            viewer.Insets = new Vector4(0, top + 8, 0, bottom + 8);
            if (fittedFor == pc.Game) return;
            // карточки и вкладки строятся в первых кадрах — ждём, пока высота низа не перестанет меняться
            float dh = bottomDock.layout.height;
            dockStable = cardsRow.childCount > 0 && Mathf.Abs(dh - lastDockH) < 0.5f ? dockStable + 1 : 0; lastDockH = dh;
            if (dockStable < 2) return;
            fittedFor = pc.Game;
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (var m in pc.Battle.Movers)
            {
                if (!PlayController.Present(m)) continue;
                float r = (float)System.Math.Max(m.P.Fp.Front, m.P.Fp.Depth) / 2;
                x0 = Mathf.Min(x0, (float)m.P.X - r); x1 = Mathf.Max(x1, (float)m.P.X + r);
                y0 = Mathf.Min(y0, (float)m.P.Y - r); y1 = Mathf.Max(y1, (float)m.P.Y + r);
            }
            if (x0 < x1) viewer.FitRect(x0 - 60, y0 - 60, x1 + 60, y1 + 60);
            else viewer.FitView();
        }

        // ── таблички над отрядами: где отряд нарисован (запись смотрелки в момент показа), над верхним краем строя ──
        void Tags()
        {
            var rec = viewer?.Rec;
            if (rec == null || rec.Frames.Count == 0 || root.panel == null) return;
            var movers = pc.Battle.Movers;
            int f0 = Mathf.Clamp((int)System.Math.Floor(viewer.T / rec.Dt), 0, rec.Frames.Count - 1);
            float ppm = Screen.height / (2 * viewer.Cam.orthographicSize);
            bool names = ppm >= 1.2f;   // имена — вблизи; издали — значок и бойцы (имя — у выбранного и под мышью)
            placed.Clear();
            for (int i = 0; i < movers.Count; i++)
            {
                var m = movers[i];
                if (!tagOf.TryGetValue(m, out var t)) tagOf[m] = t = BuildTag(m);
                bool show = PlayController.Present(m) && i < rec.Frames[f0].Length && rec.Visible(i, f0, pc.ViewSide);   // туман (Г18)
                t.Root.EnableInClassList("hidden", !show);
                if (!show) continue;
                // над серединой отряда, на верхней кромке его рамки (где отряд виден): вертикаль через середину выходит из
                // рамки через t = min(фронт/2 / |sin h|, глубина/2 / |cos h|)
                pc.BoxOf(m, out var x, out var y, out var hd, out var bw, out var bd);
                float h = hd * Mathf.Deg2Rad, sh = Mathf.Abs(Mathf.Sin(h)), ch = Mathf.Abs(Mathf.Cos(h));
                float tUp = Mathf.Min(sh > 1e-3f ? bw / 2 / sh : float.MaxValue, ch > 1e-3f ? bd / 2 / ch : float.MaxValue);
                var spt = viewer.MapToScreen(new Vector2(x, y - tUp));
                float sx = spt.x, top = spt.y;
                // знамя (Banners) стоит в строю и торчит вверх на ~27 px — табличка над ним, а не на нём
                if (!m.Fleeing || m.RallyPending) top = Mathf.Max(top, viewer.MapToScreen(Journal.Viewer.Banners.Base(x, y, hd, Mathf.Min(bd, (float)m.P.Fp.Depth))).y + Journal.Viewer.Banners.TopPx(ppm) + 2);
                var pp = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(sx, Screen.height - top));
                // таблички соседей не налезают: занятое место — выше, пока не свободно
                // ширина и высота — настоящие (после раскладки), с зазором по бокам; попыток — сколько табличек уже стоит:
                // в плотной толпе (десятки отрядов рядом) табличка находит свободную ступень, а не ложится на соседа
                float w = (float.IsNaN(t.Root.resolvedStyle.width) || t.Root.resolvedStyle.width < 1 ? 60 : t.Root.resolvedStyle.width) + 4;
                float th = float.IsNaN(t.Root.resolvedStyle.height) || t.Root.resolvedStyle.height < 1 ? 20 : t.Root.resolvedStyle.height, ty = pp.y - 4;
                for (int guard = 0; guard <= placed.Count; guard++)
                {
                    var r = new Rect(pp.x - w / 2, ty - th, w, th);
                    bool hit = false;
                    foreach (var (_, pr) in placed) if (pr.Overlaps(r)) { ty = pr.yMin - 2; hit = true; break; }
                    if (!hit) break;
                }
                placed.Add((t, new Rect(pp.x - w / 2, ty - th, w, th)));
                t.Root.style.left = pp.x; t.Root.style.top = ty;
                var u = m.P.U;
                t.Men.text = $"{u.Soldiers:0}";
                bool sel = pc.IsSelected(m), hov = m == pc.Hover;
                t.Name.EnableInClassList("hidden", !(names || sel || hov));
                var cmd = pc.CommanderOf(m); bool hasCmd = cmd != null && !cmd.Dead;
                if (hasCmd) t.Cmd.text = cmd.Name + (cmd.Wounded ? " (ранен)" : "");   // золотая черта слева — метка полководца (★ в шрифте нет)
                t.Cmd.EnableInClassList("hidden", !hasCmd);
                t.Root.EnableInClassList("has-cmd", hasCmd);
                t.Root.EnableInClassList("is-selected", sel);
                t.Root.EnableInClassList("is-hover", hov && !sel);
                t.Root.EnableInClassList("is-flee", m.Fleeing);
                bool fighting = FightingNow(m);
                t.State.Kind = m.Fleeing ? "flee" : fighting ? "fight" : "";
                t.State.EnableInClassList("hidden", t.State.Kind == "");
            }
        }
        Tag BuildTag(Mover m)
        {
            var t = new Tag { Root = new VisualElement() };
            t.Root.AddToClassList("unit-tag"); t.Root.AddToClassList("side-" + PlayController.SideOf(m));
            var stripe = new VisualElement(); stripe.AddToClassList("tag-stripe"); t.Root.Add(stripe);
            t.Kind = new Icon(Icon.OfType(pc.Game.Tpl.TryGetValue(m, out var tpl) ? tpl : "", m.P.U.Type)); t.Kind.AddToClassList("tag-icon"); t.Root.Add(t.Kind);
            t.Men = new Label(); t.Men.AddToClassList("tag-men"); t.Root.Add(t.Men);
            t.Cmd = new Label(); t.Cmd.AddToClassList("tag-cmd"); t.Cmd.AddToClassList("hidden"); t.Root.Add(t.Cmd);   // Г121: полководец — видно и издали
            t.Name = new Label(m.P.U.Name); t.Name.AddToClassList("tag-name"); t.Root.Add(t.Name);
            t.State = new Icon(""); t.State.AddToClassList("tag-state"); t.Root.Add(t.State);
            var mm = m;
            t.Root.RegisterCallback<ClickEvent>(e => { if (e.ctrlKey) pc.Toggle(mm); else pc.Select(mm); if (e.clickCount >= 2) pc.FocusOn(mm); });
            t.Root.RegisterCallback<PointerEnterEvent>(_ => pc.UiHover = mm);
            t.Root.RegisterCallback<PointerLeaveEvent>(_ => { if (pc.UiHover == mm) pc.UiHover = null; });
            tags.Add(t.Root);
            return t;
        }

        // ── сводка хода справа: потери сторон, главные события (щелчок — камера к отряду), сырой журнал — под «Подробно» ──
        void Log(BattleSession s)
        {
            int key = ((pc.Summaries.Count * 1000 + s.Logs.Count) * 8 + GameSettings.Adjutant) * 8 + System.Math.Max(0, pc.ViewSide);
            if (logShown == key) return;
            logShown = key;
            summaryBox.Clear(); detailsScroll.Clear();
            var sum = pc.LastSummary;
            detailsToggle.EnableInClassList("hidden", s.Logs.Count == 0);
            if (sum == null) { logTitle.text = "Итогов пока нет"; summaryBox.Add(Line("Отдайте приказы и жмите «Ход!» — здесь будут потери и главные события хода.", "sum-hint")); return; }
            logTitle.text = $"Итоги хода {sum.Turn}";
            foreach (var side in s.Sides)
            {
                if (!sum.Sides.TryGetValue(side, out var v)) continue;
                var row = new VisualElement(); row.AddToClassList("sum-side");
                var stripe = new VisualElement(); stripe.AddToClassList("sum-stripe"); stripe.AddToClassList("side-" + side); row.Add(stripe);
                var name = new Label(s.Name(side)); name.AddToClassList("sum-side-name"); row.Add(name);
                var loss = new Label(v.lost >= 1 ? $"−{v.lost:0}" : "без потерь"); loss.AddToClassList("sum-loss"); loss.EnableInClassList("is-none", v.lost < 1); row.Add(loss);
                summaryBox.Add(row);
                // убитых и раненых стол пишет, когда окно удара закрылось; схватка идёт дальше — часть выбывших ещё без итога
                double open = v.lost - v.killed - v.wounded;
                if (v.lost >= 1) summaryBox.Add(Line($"убито {v.killed:0} · ранено {v.wounded:0}" + (open >= 1 ? $" · {open:0} — итог после схватки" : "") + $" · в строю {v.now:0}", "sum-sub"));
                else summaryBox.Add(Line($"в строю {v.now:0}", "sum-sub"));
            }
            int shown = 0;
            foreach (var e in sum.Events)
            {
                if (shown++ >= 6) break;
                var row = new VisualElement(); row.AddToClassList("sum-event"); row.AddToClassList("side-" + e.Side);
                var ic = new Icon(e.Icon); ic.AddToClassList("sum-icon"); row.Add(ic);
                var t = new Label(e.Text); t.AddToClassList("sum-text"); row.Add(t);
                var m = e.Unit;
                if (m != null) { row.RegisterCallback<ClickEvent>(_ => { pc.FocusOn(m); pc.Select(m); }); row.tooltip = "Показать отряд"; }
                summaryBox.Add(row);
            }
            if (sum.Events.Count == 0) summaryBox.Add(Line("Ход прошёл без боя: отряды шли и стояли.", "sum-hint"));
            if (sum.Arrows > 0) summaryBox.Add(Line($"Стрел за ход: {sum.Arrows}, выбыло от них: {sum.ArrowHits}", "sum-sub"));
            Review(s);
            if (s.Logs.Count > 0) foreach (var line in s.Logs[s.Logs.Count - 1]) { var l = Line(line, "log-line"); l.EnableInClassList("is-ai", line.StartsWith("ИИ:")); detailsScroll.Add(l); }
            if (s.Logs.Count > 0 && detailsScroll.childCount == 0) detailsScroll.Add(Line("За этот ход записей в журнале нет.", "log-line"));
        }
        // Г116в: разбор хода адъютантом — для стороны, чьими глазами смотрим; у ГМа — для всех сторон. Щелчок по строке — к отряду
        void Review(BattleSession s)
        {
            if (GameSettings.Adjutant == 2 || pc.Reviews.Count == 0) return;
            var sides = pc.ViewSide > 0 ? new[] { pc.ViewSide } : s.Sides.ToArray();
            var rows = new List<(int side, string text)>();
            foreach (var sd in sides) if (pc.Reviews.TryGetValue(sd, out var L)) foreach (var h in PlayController.AdviceFilter(L)) rows.Add((sd, h));
            summaryBox.Add(Line(rows.Count == 0 ? "Адъютант: замечаний нет" : "Адъютант — разбор хода:", "adj-head"));
            var box = new ScrollView(ScrollViewMode.Vertical); box.AddToClassList("adj-scroll"); box.horizontalScrollerVisibility = ScrollerVisibility.Hidden; summaryBox.Add(box);
            int shown = 0;
            foreach (var (sd, h) in rows)
            {
                if (shown++ >= 12) { box.Add(Line($"…и ещё {rows.Count - 12}", "sum-sub")); break; }
                var row = new VisualElement(); row.AddToClassList("sum-event"); row.AddToClassList("side-" + sd);
                var t = new Label(h); t.AddToClassList("sum-text"); t.AddToClassList("adj-line"); t.EnableInClassList("is-important", PlayController.IsImportant(h)); row.Add(t);
                var m = pc.UnitNamed(h, sd);
                if (m != null) { row.RegisterCallback<ClickEvent>(_ => { pc.FocusOn(m); pc.Select(m); }); row.tooltip = "Показать отряд"; }
                box.Add(row);
            }
        }
        static Label Line(string text, string cls) { var l = new Label(text); l.AddToClassList(cls); return l; }

        // ── лента событий во время хода: по мере показа — бегство, сплочение, уход, новые схватки и натиск ──
        void Feed()
        {
            // отжившие — гаснут и уходят
            foreach (var it in feed.Children().ToList())
            {
                float born = (float)it.userData, age = Time.time - born;
                if (age > 6) it.RemoveFromHierarchy();
                else it.style.opacity = Mathf.Clamp01((6 - age) / 1.2f);
            }
            var rec = viewer?.Rec;
            if (rec == null || rec.Frames.Count == 0) return;
            int frame = Mathf.Clamp((int)System.Math.Floor(viewer.T / rec.Dt), 0, rec.Frames.Count - 1);
            if (feedFrame < 0 || pc.Phase != PlayPhase.Showing) { feedFrame = frame; return; }
            var movers = pc.Battle.Movers;
            for (int f = feedFrame + 1; f <= frame; f++)
            {
                for (int ui = 0; ui < rec.Units.Count && ui < movers.Count; ui++)
                {
                    var L = rec.States?[ui]; if (L == null) continue;
                    for (int i = 0; i < L.Count; i += 2)
                    {
                        if (L[i] != f) continue;
                        var m = movers[ui]; string n = $"«{m.P.U.Name}»";
                        switch (L[i + 1])
                        {
                            case 1: Toast("flee", $"{n} бежит!", m); break;
                            case 2: Toast("gone", $"{n} ушёл с поля", m); break;
                            case 3: Toast("rally", $"{n}: сплачивают", m); break;
                            case 4: Toast("rally", $"{n} сплотился!", m); break;
                        }
                    }
                }
                if (f < rec.Fights.Count)
                {
                    var now = rec.Fights[f]; var before = f > 0 ? rec.Fights[f - 1] : System.Array.Empty<int>();
                    for (int q = 0; q + 1 < now.Length; q += 2)
                    {
                        int a = now[q], b = now[q + 1];
                        bool was = false; for (int k = 0; k + 1 < before.Length && !was; k += 2) was = before[k] == a && before[k + 1] == b;
                        long key = (long)Mathf.Min(a, b) << 32 | (uint)Mathf.Max(a, b);
                        if (was || (pairShown.TryGetValue(key, out var tShown) && (float)viewer.T - tShown < 10)) continue;
                        pairShown[key] = (float)viewer.T;
                        if (a >= movers.Count || b >= movers.Count) continue;
                        var A = movers[a]; var B = movers[b];
                        // натиск — из записи (бой в это время считает другой поток)
                        bool charge = rec.Charges.TryGetValue(key, out var by);
                        var C = charge ? movers[by] : A; var D = charge ? (by == a ? B : A) : B;
                        Toast(charge ? "charge" : "fight", charge ? $"Натиск «{C.P.U.Name}» на «{D.P.U.Name}»!" : $"«{A.P.U.Name}» и «{B.P.U.Name}» сошлись", C);
                    }
                }
            }
            feedFrame = frame;
        }
        void Toast(string icon, string text, Mover m)
        {
            var row = new VisualElement(); row.AddToClassList("feed-row"); row.AddToClassList("side-" + PlayController.SideOf(m));
            var ic = new Icon(icon); ic.AddToClassList("feed-icon"); row.Add(ic);
            var t = new Label(text); t.AddToClassList("feed-text"); row.Add(t);
            row.userData = Time.time;
            row.RegisterCallback<ClickEvent>(_ => pc.FocusOn(m));
            feed.Insert(0, row);
            while (feed.childCount > 5) feed.RemoveAt(feed.childCount - 1);
        }
    }
}
