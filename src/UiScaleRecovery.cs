using System.Collections;
using KSP.UI;
using UnityEngine;

namespace DirectQuickStart
{
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public sealed class UiScaleRecovery : MonoBehaviour
    {
        private const float SettleSeconds = .4f;
        private float restoreAfter;
        private Coroutine pending;

        private void Awake()
        {
            DontDestroyOnLoad(gameObject);
            GameEvents.onScreenResolutionModified.Add(ResolutionChanged);
            Display.onDisplaysUpdated += ScheduleRestore;
        }

        private void OnDestroy()
        {
            GameEvents.onScreenResolutionModified.Remove(ResolutionChanged);
            Display.onDisplaysUpdated -= ScheduleRestore;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused) ScheduleRestore();
        }

        private void ResolutionChanged(int width, int height) => ScheduleRestore();

        private void ScheduleRestore()
        {
            if (HighLogic.LoadedScene == GameScenes.LOADING) return;
            restoreAfter = Time.realtimeSinceStartup + SettleSeconds;
            if (pending == null) pending = StartCoroutine(RestoreWhenSettled());
        }

        private IEnumerator RestoreWhenSettled()
        {
            // Let Unity finish resizing and updating the canvas hierarchy.
            yield return null;
            while (Time.realtimeSinceStartup < restoreAfter) yield return null;
            pending = null;
            Restore();
        }

        internal static void Restore()
        {
            var ui = UIMasterController.Instance;
            var scale = GameSettings.UI_SCALE;
            var appScale = scale * GameSettings.UI_SCALE_APPS;
            if (ui == null || !IsValid(scale) || !IsValid(appScale)) return;

            var stockCanvases = new[]
            {
                ui.mainCanvas, ui.actionCanvas, ui.screenMessageCanvas, ui.dialogCanvas,
                ui.tooltipCanvas, ui.tweeningCanvas, ui.dragDropCanvas, ui.debugCanvas
            };

            var repaired = false;
            foreach (var canvas in stockCanvases) repaired |= RestoreCanvas(canvas, scale);
            repaired |= RestoreCanvas(ui.appCanvas, appScale);
            if (!repaired) return;

            // SetScale can skip its canvas updates when the controller's cached scale
            // already matches GameSettings. Repair the stock canvas values explicitly.
            ui.SetScale(scale);
            Canvas.ForceUpdateCanvases();
            Debug.Log($"[DirectQuickStart] Restored UI scale to {scale:P0} at {Screen.width}x{Screen.height}.");
        }

        private static bool IsValid(float scale) => scale > 0 && !float.IsInfinity(scale);

        private static bool RestoreCanvas(Canvas canvas, float scale)
        {
            if (canvas == null || Mathf.Approximately(canvas.scaleFactor, scale)) return false;
            canvas.scaleFactor = scale;
            return true;
        }
    }
}
