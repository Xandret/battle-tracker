// ═══════════ FieldLook.cs — поле и свет (Г145): переключатели облика земли, не зависящие от сцены ═══════════
// Ставит себя сам при запуске (сцены и смотрелку не трогаем): один объект на всю игру, живёт между сценами.
// F9 — «бумага»: тетрадная клетка 10 м, горизонтали и зерно в шейдере земли (глобальная _JPaper). По умолчанию выключена:
// чистое поле — земля, трава, вода, как в Iron Kings. Соседние клавиши облика: F6 — стиль, F7 — свет, F8 — миниатюры.
using UnityEngine;
using UnityEngine.InputSystem;

namespace Journal.Viewer
{
    public sealed class FieldLook : MonoBehaviour
    {
        const float ToastSec = 2.5f;   // сколько секунд держится подпись после нажатия — как у подписи стиля (F6)
        static readonly int PaperId = Shader.PropertyToID("_JPaper");
        static bool paper;             // «бумага» включена
        float toast;

        public static bool Paper
        {
            get => paper;
            set { paper = value; Shader.SetGlobalFloat(PaperId, paper ? 1 : 0); }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            Paper = false;
            var go = new GameObject("Облик: поле и свет");
            DontDestroyOnLoad(go);
            go.AddComponent<FieldLook>();
            go.AddComponent<FieldMarks>();   // следы боя: вытоптанная трава, пыль, обломки
        }

        void Update()
        {
            // в поле ввода печатают или окно не в фокусе — клавишу не слушаем (то же правило, что у смотрелки)
            var kb = BattleViewer.KeysBlocked || !Application.isFocused ? null : Keyboard.current;
            if (kb != null && kb.f9Key.wasPressedThisFrame) { Paper = !Paper; toast = Time.unscaledTime + ToastSec; }
        }

        void OnGUI()
        {
            if (Time.unscaledTime >= toast) return;
            // третья строка подписей справа сверху: 52 — стиль (F6), 78 — блоки (B), 104 — бумага
            GUI.Label(new Rect(Screen.width - 330, 104, 320, 26), paper ? "Бумага: клетка 10 м и горизонтали (F9)" : "Чистое поле (F9)",
                new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight, normal = { textColor = new Color(0.98f, 0.95f, 0.85f) } });
        }
    }
}
