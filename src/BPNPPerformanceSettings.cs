using System.Reflection;

namespace BestPartIsNoPart
{
    /// <summary>
    /// Stock KSP Difficulty Settings panel (Settings -> Difficulty Options -> BestPartIsNoPart)
    /// controlling optional Phase 3 &amp; 4 runtime CPU/GC optimizers.
    /// Zero extra toolbar icons; 100% compatible with Deferred, Scatterer, EVE, TUFX, and Parallax.
    /// </summary>
    public sealed class BPNPPerformanceSettings : GameParameters.CustomParameterNode
    {
        public override string Title => "Performance & Optimizers";
        public override string DisplaySection => "BestPartIsNoPart";
        public override string Section => "BestPartIsNoPart";
        public override int SectionOrder => 1;
        public override GameParameters.GameMode GameMode => GameParameters.GameMode.ANY;
        public override bool HasPresets => false;

        // --- Phase 3: Background Stationary Surface Base Physics Sleep ---

        [GameParameters.CustomParameterUI(
            "Background Base Physics Sleep",
            toolTip = "Puts motionless, unmanned/unactive LANDED or PRELAUNCH background vessels (with >= Min Parts) onto KSP's native packed rails beyond Sleep Distance, waking them instantly when approached or switched to.")]
        public bool enableBackgroundBaseSleep = true;

        [GameParameters.CustomIntParameterUI(
            "Min Parts to Sleep",
            minValue = 10, maxValue = 200, stepSize = 5,
            toolTip = "Only background landed vessels with at least this many parts are put to sleep (small rovers/probes stay untouched).")]
        public int sleepMinParts = 30;

        [GameParameters.CustomIntParameterUI(
            "Sleep Distance (m)",
            minValue = 50, maxValue = 350, stepSize = 10,
            toolTip = "Stationary landed background vessels farther than this distance (default 120 m, vs stock 350 m) are packed after 3 s of stillness.")]
        public int sleepDistanceMeters = 120;

        [GameParameters.CustomIntParameterUI(
            "Wake Distance (m)",
            minValue = 30, maxValue = 300, stepSize = 10,
            toolTip = "Sleeping background vessels unpack automatically when the active vessel comes closer than this distance (kept >= 10 m below Sleep Distance for hysteresis).")]
        public int wakeDistanceMeters = 90;

        // --- Phase 4A: IVA Portrait Camera Rate Limiter ---

        [GameParameters.CustomParameterUI(
            "Throttle IVA Portrait Cameras",
            toolTip = "Reduces IVA crew portrait camera render frequency to cut secondary camera & reflection overhead. Deferred-safe (never touches main camera or shaders).")]
        public bool enablePortraitThrottle = true;

        [GameParameters.CustomIntParameterUI(
            "Portrait Max FPS",
            minValue = 1, maxValue = 15, stepSize = 1,
            toolTip = "Maximum portrait camera refresh rate (Hz). Note: stock KSP 1.12.5 renders portraits at ~7–10 FPS; values below that (e.g. 2–5 FPS) further reduce overhead without ever exceeding stock rate.")]
        public int portraitTargetFps = 4;

        [GameParameters.CustomParameterUI(
            "Pause Portraits When Hidden",
            toolTip = "Skips IVA portrait camera rendering while in Map View, when the HUD is hidden (F2), or while inside IVA view. Refreshes immediately when visible again.")]
        public bool pausePortraitsWhenHidden = true;

        // --- Phase 4B: PAW Read-Only Label String-GC Throttler ---

        [GameParameters.CustomParameterUI(
            "Throttle PAW Read-Only Labels",
            toolTip = "Limits refresh rate of read-only PAW text labels, thermal displays, and aero displays to eliminate periodic string.Format GC spikes. Sliders, toggles, and buttons stay full framerate.")]
        public bool enablePawLabelThrottle = true;

        [GameParameters.CustomIntParameterUI(
            "PAW Label Refresh (Hz)",
            minValue = 5, maxValue = 30, stepSize = 1,
            toolTip = "Refresh rate for read-only PAW text displays (default 15 Hz cuts Gen-0 string allocations by ~75% at 60 FPS).")]
        public int pawLabelTargetHz = 15;

        public override void SetDifficultyPreset(GameParameters.Preset preset)
        {
            // No difficulty-dependent presets; keep user's performance choices intact.
        }

        public override bool Interactible(MemberInfo member, GameParameters parameters)
        {
            if (member == null) return true;
            string name = member.Name;
            if (name == nameof(sleepMinParts) || name == nameof(sleepDistanceMeters) || name == nameof(wakeDistanceMeters))
                return enableBackgroundBaseSleep;
            if (name == nameof(portraitTargetFps) || name == nameof(pausePortraitsWhenHidden))
                return enablePortraitThrottle;
            if (name == nameof(pawLabelTargetHz))
                return enablePawLabelThrottle;
            return true;
        }

        public static BPNPPerformanceSettings Current
        {
            get
            {
                Game game = HighLogic.CurrentGame;
                return game != null && game.Parameters != null
                    ? game.Parameters.CustomParams<BPNPPerformanceSettings>()
                    : null;
            }
        }
    }
}
