using System.Collections.Generic;
using KSP.UI;
using KSP.UI.Screens.Flight;
using UnityEngine;

namespace BestPartIsNoPart
{
    /// <summary>
    /// Zero-GC static fast-path state read by Harmony prefixes for Phase 4 optimizers:
    ///   - IVA portrait camera throttling &amp; pause-when-hidden (Map View, F2 HUD hidden, IVA mode)
    ///   - Read-only PAW label / thermal / aero display refresh throttling (sliders/buttons remain 60+ Hz)
    /// </summary>
    internal static class BPNPPerfGuardState
    {
        public static bool PortraitThrottleEnabled = true;
        public static bool PausePortraitsWhenHidden = true;
        public static float PortraitMinInterval = 0.25f;

        public static bool PawLabelThrottleEnabled = true;
        public static float PawLabelInterval = 1f / 15f;

        private static readonly Dictionary<int, float> LastPortraitRenderTime = new Dictionary<int, float>(16);

        private static int _lastPawFrame = -1;
        private static float _nextPawTime;
        private static bool _pawAllowThisFrame = true;
        private static int _forcePawUntilFrame = -1;

        public static void SyncFromSettings()
        {
            BPNPPerformanceSettings cfg = BPNPPerformanceSettings.Current;
            if (cfg == null)
            {
                PortraitThrottleEnabled = true;
                PausePortraitsWhenHidden = true;
                PortraitMinInterval = 0.25f;
                PawLabelThrottleEnabled = true;
                PawLabelInterval = 1f / 15f;
            }
            else
            {
                PortraitThrottleEnabled = cfg.enablePortraitThrottle;
                PausePortraitsWhenHidden = cfg.pausePortraitsWhenHidden;
                int pFps = Mathf.Clamp(cfg.portraitTargetFps, 1, 15);
                PortraitMinInterval = 1f / pFps;

                PawLabelThrottleEnabled = cfg.enablePawLabelThrottle;
                int pawHz = Mathf.Clamp(cfg.pawLabelTargetHz, 5, 30);
                PawLabelInterval = 1f / pawHz;
            }

            ForcePortraitRefresh(clearCache: false);
            ForcePawRefresh();
        }

        public static void ForcePortraitRefresh(bool clearCache)
        {
            // Clearing timestamps ensures every portrait's next coroutine tick renders immediately
            // once visible (stock KSP's Kerbal coroutine yields every ~0.10–0.15 s).
            if (clearCache || LastPortraitRenderTime.Count > 0)
                LastPortraitRenderTime.Clear();
        }

        public static void ForcePawRefresh()
        {
            _forcePawUntilFrame = Time.frameCount + 3;
            _lastPawFrame = -1;
        }

        public static bool ShouldAllowPortraitRender(Kerbal kerbal)
        {
            if (!PortraitThrottleEnabled || kerbal == null) return true;

            int id = kerbal.GetInstanceID();
            float now = Time.unscaledTime;

            // Always allow rendering when avatarTexture is uninitialized so portraits never stay blank
            if (kerbal.avatarTexture == null)
            {
                LastPortraitRenderTime[id] = now;
                return true;
            }

            // Skip completely while portraits are hidden from view
            if (PausePortraitsWhenHidden && ArePortraitsHidden())
                return false;

            if (!LastPortraitRenderTime.TryGetValue(id, out float lastTime) || (now - lastTime) >= PortraitMinInterval)
            {
                LastPortraitRenderTime[id] = now;
                return true;
            }

            return false;
        }

        private static bool ArePortraitsHidden()
        {
            if (MapView.MapIsEnabled) return true;

            UIMasterController ui = UIMasterController.Instance;
            if (ui != null && !ui.IsUIShowing) return true;

            CameraManager cam = CameraManager.Instance;
            if (cam != null && cam.currentCameraMode == CameraManager.CameraMode.IVA) return true;

            KerbalPortraitGallery gallery = KerbalPortraitGallery.Instance;
            if (gallery != null && !gallery.gameObject.activeInHierarchy) return true;

            return false;
        }

        public static bool ShouldAllowPawLabelUpdate(bool hasExistingText)
        {
            if (!PawLabelThrottleEnabled) return true;
            if (!hasExistingText) return true;

            int frame = Time.frameCount;
            if (frame != _lastPawFrame)
            {
                _lastPawFrame = frame;
                float now = Time.unscaledTime;
                if (frame <= _forcePawUntilFrame || now >= _nextPawTime)
                {
                    _pawAllowThisFrame = true;
                    if (now >= _nextPawTime)
                        _nextPawTime = now + PawLabelInterval;
                }
                else
                {
                    _pawAllowThisFrame = false;
                }
            }
            return _pawAllowThisFrame;
        }
    }

    /// <summary>
    /// Event-driven coordinator that keeps BPNPPerfGuardState synced with Stock Difficulty Settings
    /// and triggers immediate portrait/PAW repaints on UI/camera/crew transitions.
    /// Zero per-frame CPU overhead (enabled = false).
    /// </summary>
    [KSPAddon(KSPAddon.Startup.FlightAndEditor, false)]
    internal sealed class BPNPPerfGuardAddon : MonoBehaviour
    {
        private bool _eventsHooked;

        private void Awake()
        {
            enabled = false;
            BPNPPerfGuardState.SyncFromSettings();

            if (!_eventsHooked)
            {
                GameEvents.onGameStateLoad.Add(OnGameStateLoad);
                GameEvents.OnGameSettingsApplied.Add(OnSettingsApplied);
                GameEvents.onPartActionUIShown.Add(OnPawShown);
                GameEvents.onPartActionUIDismiss.Add(OnPawDismiss);
                GameEvents.onEditorShipModified.Add(OnEditorShipModified);
                GameEvents.onVesselWasModified.Add(OnVesselModified);
                GameEvents.onVesselChange.Add(OnVesselChange);
                GameEvents.onVesselCrewWasModified.Add(OnCrewModified);
                GameEvents.onCrewTransferred.Add(OnCrewTransferred);
                GameEvents.onCrewOnEva.Add(OnCrewEva);
                GameEvents.OnCameraChange.Add(OnCameraChange);
                GameEvents.OnMapExited.Add(OnMapExited);
                GameEvents.onShowUI.Add(OnShowUI);
                _eventsHooked = true;
            }
        }

        private void OnDestroy()
        {
            BPNPPerfGuardState.ForcePortraitRefresh(clearCache: true);
            if (_eventsHooked)
            {
                GameEvents.onGameStateLoad.Remove(OnGameStateLoad);
                GameEvents.OnGameSettingsApplied.Remove(OnSettingsApplied);
                GameEvents.onPartActionUIShown.Remove(OnPawShown);
                GameEvents.onPartActionUIDismiss.Remove(OnPawDismiss);
                GameEvents.onEditorShipModified.Remove(OnEditorShipModified);
                GameEvents.onVesselWasModified.Remove(OnVesselModified);
                GameEvents.onVesselChange.Remove(OnVesselChange);
                GameEvents.onVesselCrewWasModified.Remove(OnCrewModified);
                GameEvents.onCrewTransferred.Remove(OnCrewTransferred);
                GameEvents.onCrewOnEva.Remove(OnCrewEva);
                GameEvents.OnCameraChange.Remove(OnCameraChange);
                GameEvents.OnMapExited.Remove(OnMapExited);
                GameEvents.onShowUI.Remove(OnShowUI);
                _eventsHooked = false;
            }
        }

        // Instance methods (not static) — KSP's EventData<T>.EvtDelegate reads evt.Target and throws NRE on static delegates!
        private void OnGameStateLoad(ConfigNode node) => BPNPPerfGuardState.SyncFromSettings();
        private void OnSettingsApplied() => BPNPPerfGuardState.SyncFromSettings();
        private void OnPawShown(UIPartActionWindow w, Part p) => BPNPPerfGuardState.ForcePawRefresh();
        private void OnPawDismiss(Part p) => BPNPPerfGuardState.ForcePawRefresh();
        private void OnEditorShipModified(ShipConstruct s) => BPNPPerfGuardState.ForcePawRefresh();
        private void OnVesselModified(Vessel v) => BPNPPerfGuardState.ForcePawRefresh();
        private void OnVesselChange(Vessel v) => BPNPPerfGuardState.ForcePortraitRefresh(clearCache: true);
        private void OnCrewModified(Vessel v) => BPNPPerfGuardState.ForcePortraitRefresh(clearCache: true);
        private void OnCrewTransferred(GameEvents.HostedFromToAction<ProtoCrewMember, Part> data) => BPNPPerfGuardState.ForcePortraitRefresh(clearCache: true);
        private void OnCrewEva(GameEvents.FromToAction<Part, Part> data) => BPNPPerfGuardState.ForcePortraitRefresh(clearCache: true);
        private void OnCameraChange(CameraManager.CameraMode mode) => BPNPPerfGuardState.ForcePortraitRefresh(clearCache: false);
        private void OnMapExited() => BPNPPerfGuardState.ForcePortraitRefresh(clearCache: false);
        private void OnShowUI() => BPNPPerfGuardState.ForcePortraitRefresh(clearCache: false);
    }
}
