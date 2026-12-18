using System;
using System.Collections.Generic;
using UnityEngine;

namespace BestPartIsNoPart
{
    /// <summary>
    /// Phase 3: Background Stationary Surface Base / Landed Vessel Physics Sleep.
    /// Uses KSP's native per-vessel VesselRanges (landed/prelaunch pack &amp; unpack) + GoOnRails()/GoOffRails()
    /// to put motionless background landed vessels (&gt;= MinPartsToSleep) on rails at SleepDistance (default 120 m,
    /// vs stock 350 m) after 3.0 continuous seconds of stillness, waking them cleanly at WakeDistance (default 90 m)
    /// or on switch/collision/save/scene change.
    /// Safe in atmospheres: Vessel.CheckKill explicitly skips LandedOrSplashed vessels.
    /// Zero GC steady-state, checked at 2 Hz (~0.005 ms).
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    internal sealed class BPNPBackgroundSleepAddon : MonoBehaviour
    {
        private const float CheckIntervalSec = 0.5f;
        private const float RequiredStillSeconds = 3.0f;
        private const double MaxSrfVelSqr = 0.01;     // < 0.1 m/s
        private const double MaxAngVelSqr = 0.0025;   // < 0.05 rad/s

        private struct SleepEntry
        {
            public float StillSeconds;
            public bool IsSleeping;
            public float OrigLandedPack;
            public float OrigLandedUnpack;
            public float OrigPrelaunchPack;
            public float OrigPrelaunchUnpack;
        }

        private readonly Dictionary<Guid, SleepEntry> _entries = new Dictionary<Guid, SleepEntry>(8);
        private readonly List<Guid> _removeKeys = new List<Guid>(8);
        private readonly HashSet<Guid> _seenKeys = new HashSet<Guid>();

        private float _nextCheckTime;
        private bool _eventsHooked;

        private void Awake()
        {
            if (!_eventsHooked)
            {
                GameEvents.onVesselChange.Add(OnVesselChange);
                GameEvents.onVesselWillDestroy.Add(OnVesselGone);
                GameEvents.onVesselUnloaded.Add(OnVesselGone);
                GameEvents.onCollision.Add(OnCollision);
                GameEvents.onGameStateSave.Add(OnGameStateSave);
                GameEvents.onGameSceneLoadRequested.Add(OnSceneLoadRequested);
                GameEvents.OnGameSettingsApplied.Add(OnSettingsApplied);
                _eventsHooked = true;
            }
        }

        private void OnDestroy()
        {
            RestoreAllTracked(unpackIfWithinOriginal: false);
            if (_eventsHooked)
            {
                GameEvents.onVesselChange.Remove(OnVesselChange);
                GameEvents.onVesselWillDestroy.Remove(OnVesselGone);
                GameEvents.onVesselUnloaded.Remove(OnVesselGone);
                GameEvents.onCollision.Remove(OnCollision);
                GameEvents.onGameStateSave.Remove(OnGameStateSave);
                GameEvents.onGameSceneLoadRequested.Remove(OnSceneLoadRequested);
                GameEvents.OnGameSettingsApplied.Remove(OnSettingsApplied);
                _eventsHooked = false;
            }
        }

        private void Update()
        {
            if (!HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready) return;

            float now = Time.unscaledTime;
            if (now < _nextCheckTime) return;
            _nextCheckTime = now + CheckIntervalSec;

            BPNPPerformanceSettings cfg = BPNPPerformanceSettings.Current;
            bool enabledSetting = cfg == null || cfg.enableBackgroundBaseSleep;
            if (!enabledSetting)
            {
                if (_entries.Count > 0)
                    RestoreAllTracked(unpackIfWithinOriginal: true);
                return;
            }

            // Do not interfere while KSP high-rate on-rails time warp manages vessel packing
            if (TimeWarp.fetch != null && TimeWarp.WarpMode == TimeWarp.Modes.HIGH && TimeWarp.CurrentRateIndex > 0)
                return;

            Vessel active = FlightGlobals.ActiveVessel;
            if (active == null || active.vesselTransform == null) return;

            int minParts = cfg != null ? Mathf.Clamp(cfg.sleepMinParts, 10, 500) : 30;
            float sleepDist = cfg != null ? Mathf.Clamp(cfg.sleepDistanceMeters, 50, 350) : 120f;
            float wakeDist = cfg != null ? Mathf.Clamp(cfg.wakeDistanceMeters, 30, 300) : 90f;
            if (wakeDist > sleepDist - 10f)
                wakeDist = Mathf.Max(20f, sleepDist - 10f);

            float sleepDistSq = sleepDist * sleepDist;
            float wakeDistSq = wakeDist * wakeDist;
            Vector3 activePos = active.vesselTransform.position;

            List<Vessel> vessels = FlightGlobals.VesselsLoaded;
            if (vessels == null) return;

            _seenKeys.Clear();

            for (int i = 0; i < vessels.Count; i++)
            {
                Vessel v = vessels[i];
                if (v == null || v == active || !v.loaded || v.vesselTransform == null) continue;

                Guid id = v.id;
                bool hasEntry = _entries.TryGetValue(id, out SleepEntry entry);
                if (hasEntry) _seenKeys.Add(id);

                float distSq = (v.vesselTransform.position - activePos).sqrMagnitude;

                if (hasEntry && entry.IsSleeping)
                {
                    bool stillValidSituation = IsSleepEligibleSituation(v, minParts);
                    if (!stillValidSituation || distSq < wakeDistSq || !v.packed)
                    {
                        RestoreVesselRanges(v, entry, unpack: distSq < wakeDistSq);
                        _entries.Remove(id);
                    }
                    else
                    {
                        // Keep native ranges synced in case the player adjusted Sleep/Wake Distance sliders
                        ApplySleepingRanges(v, entry, sleepDist, wakeDist);
                    }
                    continue;
                }

                // Candidate check: unpacked, stationary, landed/prelaunch, outside SleepDistance
                if (v.packed || distSq <= sleepDistSq || !IsSleepEligibleSituation(v, minParts) || !IsVesselStationary(v))
                {
                    if (hasEntry)
                        _entries.Remove(id);
                    continue;
                }

                entry.StillSeconds += CheckIntervalSec;
                if (entry.StillSeconds >= RequiredStillSeconds)
                {
                    PutVesselToSleep(v, ref entry, sleepDist, wakeDist);
                }

                _entries[id] = entry;
                _seenKeys.Add(id);
            }

            // Prune entries whose vessels are no longer loaded
            if (_entries.Count > _seenKeys.Count)
            {
                _removeKeys.Clear();
                foreach (var kv in _entries)
                {
                    if (!_seenKeys.Contains(kv.Key))
                        _removeKeys.Add(kv.Key);
                }
                for (int i = 0; i < _removeKeys.Count; i++)
                    _entries.Remove(_removeKeys[i]);
            }
        }

        private static bool IsSleepEligibleSituation(Vessel v, int minParts)
        {
            if (v.isEVA) return false;
            VesselType vt = v.vesselType;
            if (vt == VesselType.Flag || vt == VesselType.EVA || vt == VesselType.SpaceObject || vt == VesselType.Unknown)
                return false;

            if (!v.LandedOrSplashed) return false;
            Vessel.Situations sit = v.situation;
            if (sit != Vessel.Situations.LANDED && sit != Vessel.Situations.PRELAUNCH)
                return false;
            // Ensure OrbitPhysicsManager uses landed/prelaunch pack threshold and Vessel.CheckKill never fires
            if (v.BestSituation != sit) return false;

            return v.parts != null && v.parts.Count >= minParts;
        }

        private static bool IsVesselStationary(Vessel v)
        {
            if (v.srf_velocity.sqrMagnitude >= MaxSrfVelSqr) return false;
            if (v.angularVelocity.sqrMagnitude >= MaxAngVelSqr) return false;
            if (v.ctrlState != null && v.ctrlState.mainThrottle > 0.001f) return false;

            // Zero-GC check for any actively burning engine on the vessel
            List<Part> parts = v.parts;
            for (int i = 0; i < parts.Count; i++)
            {
                Part p = parts[i];
                if (p == null || p.Modules == null) continue;
                PartModuleList mods = p.Modules;
                for (int m = 0; m < mods.Count; m++)
                {
                    if (mods[m] is ModuleEngines eng && eng.EngineIgnited && eng.isOperational && eng.currentThrottle > 0.001f)
                        return false;
                }
            }

            return true;
        }

        private static void PutVesselToSleep(Vessel v, ref SleepEntry entry, float sleepDist, float wakeDist)
        {
            if (v.vesselRanges == null)
                v.vesselRanges = new VesselRanges(PhysicsGlobals.Instance.VesselRangesDefault);
            else if (ReferenceEquals(v.vesselRanges, PhysicsGlobals.Instance.VesselRangesDefault))
                v.vesselRanges = new VesselRanges(v.vesselRanges);

            entry.OrigLandedPack = v.vesselRanges.landed.pack;
            entry.OrigLandedUnpack = v.vesselRanges.landed.unpack;
            entry.OrigPrelaunchPack = v.vesselRanges.prelaunch.pack;
            entry.OrigPrelaunchUnpack = v.vesselRanges.prelaunch.unpack;

            ApplySleepingRanges(v, entry, sleepDist, wakeDist);

            if (!v.packed)
                v.GoOnRails();

            entry.IsSleeping = v.packed;
            if (!entry.IsSleeping)
            {
                // Revert ranges if KSP refused to pack this vessel
                RestoreVesselRanges(v, entry, unpack: false);
                entry.StillSeconds = 0f;
            }
        }

        private static void ApplySleepingRanges(Vessel v, SleepEntry entry, float sleepDist, float wakeDist)
        {
            if (v.vesselRanges == null) return;
            float lPack = Mathf.Min(entry.OrigLandedPack, sleepDist);
            float lUnpack = Mathf.Min(entry.OrigLandedUnpack, wakeDist, Mathf.Max(10f, lPack - 10f));
            v.vesselRanges.landed.pack = lPack;
            v.vesselRanges.landed.unpack = lUnpack;

            float pPack = Mathf.Min(entry.OrigPrelaunchPack, sleepDist);
            float pUnpack = Mathf.Min(entry.OrigPrelaunchUnpack, wakeDist, Mathf.Max(10f, pPack - 10f));
            v.vesselRanges.prelaunch.pack = pPack;
            v.vesselRanges.prelaunch.unpack = pUnpack;
        }

        private static void RestoreVesselRanges(Vessel v, SleepEntry entry, bool unpack)
        {
            if (v == null || !entry.IsSleeping) return;
            if (v.vesselRanges != null)
            {
                v.vesselRanges.landed.pack = entry.OrigLandedPack;
                v.vesselRanges.landed.unpack = entry.OrigLandedUnpack;
                v.vesselRanges.prelaunch.pack = entry.OrigPrelaunchPack;
                v.vesselRanges.prelaunch.unpack = entry.OrigPrelaunchUnpack;
            }

            if (unpack && v.loaded && v.packed &&
                !(TimeWarp.fetch != null && TimeWarp.WarpMode == TimeWarp.Modes.HIGH && TimeWarp.CurrentRateIndex > 0))
            {
                v.GoOffRails();
            }
        }

        private void WakeVesselByRef(Vessel v, bool unpack)
        {
            if (v == null) return;
            if (_entries.TryGetValue(v.id, out SleepEntry entry))
            {
                RestoreVesselRanges(v, entry, unpack);
                _entries.Remove(v.id);
            }
        }

        private void RestoreAllTracked(bool unpackIfWithinOriginal)
        {
            if (_entries.Count == 0) return;

            Vessel active = FlightGlobals.ActiveVessel;
            List<Vessel> vessels = FlightGlobals.VesselsLoaded;
            if (vessels != null)
            {
                for (int i = 0; i < vessels.Count; i++)
                {
                    Vessel v = vessels[i];
                    if (v == null || !_entries.TryGetValue(v.id, out SleepEntry entry)) continue;
                    bool shouldUnpack = false;
                    if (unpackIfWithinOriginal && entry.IsSleeping && active != null && v != active &&
                        v.vesselTransform != null && active.vesselTransform != null)
                    {
                        float dist = Vector3.Distance(v.vesselTransform.position, active.vesselTransform.position);
                        float origUnpack = v.situation == Vessel.Situations.PRELAUNCH ? entry.OrigPrelaunchUnpack : entry.OrigLandedUnpack;
                        shouldUnpack = dist < origUnpack;
                    }
                    RestoreVesselRanges(v, entry, unpack: shouldUnpack);
                }
            }
            _entries.Clear();
        }

        private void OnVesselChange(Vessel newActive) => WakeVesselByRef(newActive, unpack: false);
        private void OnVesselGone(Vessel v) => WakeVesselByRef(v, unpack: false);

        private void OnCollision(EventReport report)
        {
            if (_entries.Count == 0 || report == null) return;
            if (report.origin != null && report.origin.vessel != null)
                WakeVesselByRef(report.origin.vessel, unpack: true);
        }

        private void OnGameStateSave(ConfigNode node) => RestoreAllTracked(unpackIfWithinOriginal: false);
        private void OnSceneLoadRequested(GameScenes scene) => RestoreAllTracked(unpackIfWithinOriginal: false);

        private void OnSettingsApplied()
        {
            BPNPPerformanceSettings cfg = BPNPPerformanceSettings.Current;
            if (cfg != null && !cfg.enableBackgroundBaseSleep)
                RestoreAllTracked(unpackIfWithinOriginal: true);
            _nextCheckTime = 0f;
        }
    }
}
