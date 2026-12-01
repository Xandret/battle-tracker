// ═══════════ ClipRecorder.cs — запись кадров боя для роликов (В21: приёмка движения по роликам станций полигона) ═══════════
// Только в редакторе. Ставит время показа, ждёт конца отрисовки кадра и сохраняет его в PNG — по кадру на шаг времени.
// Запуск из CLI: ClipRecorder.Run(смотрелка, t0, длительность, шаг времени, папка); по окончании в папке появляется done.txt.
#if UNITY_EDITOR
using System.Collections;
using System.IO;
using UnityEngine;

namespace Journal.Viewer
{
    public sealed class ClipRecorder : MonoBehaviour
    {
        public static void Run(BattleViewer v, double t0, double dur, double dt, string dir)
        {
            var go = new GameObject("Запись ролика");
            go.AddComponent<ClipRecorder>().StartCoroutine(Rec(go, v, t0, dur, dt, dir));
        }
        static IEnumerator Rec(GameObject go, BattleViewer v, double t0, double dur, double dt, string dir)
        {
            Directory.CreateDirectory(dir);
            int n = (int)(dur / dt);
            v.Playing = false;
            for (int i = 0; i < n; i++)
            {
                v.T = t0 + i * dt;
                yield return null;                        // кадр с новым временем посчитан в Update смотрелки
                yield return new WaitForEndOfFrame();     // и отрисован
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(dir, $"f{i:0000}.png"), tex.EncodeToPNG());
                Destroy(tex);
            }
            File.WriteAllText(Path.Combine(dir, "done.txt"), n.ToString());
            Destroy(go);
        }
    }
}
#endif
