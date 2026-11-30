// ═══════════ MiniatureLook.cs — «миниатюры на столе» (В15): цветокоррекция, тёплый свет, виньетка, размытие краёв ═══════════
// Глобальный объём постобработки URP, созданный в коде (сцены не трогаем): чуть больше контраста и насыщенности,
// тёплый баланс белого, мягкая виньетка. Размытие верха и низа кадра — проход TiltShift в 2D-рендерере (LookSetup),
// его сила — глобальная _JTilt. Вкл/выкл — On (клавиша F8 в смотрелке и в игре); свет на бойцах — F7 (MenView.Light);
// «бумага» на земле — F9 (FieldLook).
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Journal.Viewer
{
    public static class MiniatureLook
    {
        // свет и цвет кадра (Г145): земля стала темнее — контраста и цвета больше, края кадра затемняем и размываем слабее,
        // чтобы общий план читался как игра, а не как снимок макета
        const float Contrast = 16f;      // было 12
        const float Saturation = 5f;     // как было: при 10 трава уходила в ядовито-зелёный
        const float Exposure = 0.08f;    // было 0,03: компенсирует потемневшую землю
        const float VignetteK = 0.22f;   // было 0,3
        const float TiltMaxPx = 3f;      // наибольшее размытие края кадра, px при 1080 px высоты; было 5
        static Volume volume;
        static bool on = true;

        public static bool On
        {
            get => on;
            set { on = value; Apply(); }
        }

        // камера — с постобработкой; объём — один на сцену
        public static void Setup(Camera cam)
        {
            var cd = cam.GetComponent<UniversalAdditionalCameraData>() ?? cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            cd.renderPostProcessing = true;
            if (volume == null)
            {
                var go = new GameObject("Облик: миниатюры");
                volume = go.AddComponent<Volume>();
                volume.isGlobal = true; volume.priority = 10;
                var p = ScriptableObject.CreateInstance<VolumeProfile>();
                var ca = p.Add<ColorAdjustments>(true);
                ca.contrast.Override(Contrast); ca.saturation.Override(Saturation); ca.postExposure.Override(Exposure);
                var wb = p.Add<WhiteBalance>(true);
                wb.temperature.Override(4f); wb.tint.Override(3f);   // теплее, но трава не в жёлтое
                var vg = p.Add<Vignette>(true);
                vg.intensity.Override(VignetteK); vg.smoothness.Override(0.5f); vg.rounded.Override(false);
                volume.sharedProfile = p;
            }
            Apply();
        }

        static void Apply()
        {
            if (volume != null) volume.weight = on ? 1 : 0;
            Shader.SetGlobalFloat("_JTilt", on ? 1 : 0);
            Shader.SetGlobalFloat("_JTiltPx", TiltMaxPx * near);
        }

        // вблизи (в кадре меньше ~20 м по высоте) размытие краёв сходит на нет: бой бойцов должен читаться по всему кадру
        static float near = 1;
        public static void Zoom(float orthoSize)
        {
            float k = Mathf.Clamp01(Mathf.InverseLerp(6f, 16f, orthoSize));
            if (Mathf.Abs(k - near) < 0.01f) return;
            near = k; Apply();
        }
    }
}
