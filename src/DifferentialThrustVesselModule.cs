using System;
using UnityEngine;

namespace BestPartIsNoPart
{
    /// <summary>
    /// Ultra-lightweight, zero-GC VesselModule coordinating N1-style Differential Thrust Steering
    /// across all participating clusters AND separate single engines on the same vessel.
    /// Automatically disables itself (0.000 ms CPU) on vessels with no Differential Thrust engines enabled.
    /// </summary>
    public sealed class BPNPDifferentialThrustVesselModule : VesselModule
    {
        private struct EngineEntry
        {
            public ModuleBPNPEngineCluster Cluster;
            public ModuleEngines Engine;
            public EngineBaseline Baseline;
            public int EngineInstanceId;
            public int PartIdx;
            public int FirstNozzle;
            public int NozzleCount;
            public float LastAppliedScale;
            public bool WasModulated;
            public bool PlumesDirty;
        }

        private struct NozzleEntry
        {
            public int EngineEntryIdx;
            public int TransformIdx;
            public int SlotIndex;
            public float BaseShare;
            public Transform ThrustTransform;
            public float TauX;
            public float TauZ;
            public float FactorU;
        }

        private ModuleBPNPEngineCluster[] _parts = Array.Empty<ModuleBPNPEngineCluster>();
        private int _partCount;

        private EngineEntry[] _engines = Array.Empty<EngineEntry>();
        private int _engineCount;

        private NozzleEntry[] _nozzles = Array.Empty<NozzleEntry>();
        private int _nozzleCount;

        private float[] _slotRatioScratch = Array.Empty<float>();

        private bool _topologyDirty = true;
        private bool _coverageDirty = true;
        private bool _wasModulatingAny;
        private float _smoothedPitch;
        private float _smoothedYaw;

        public override Activation GetActivation() => Activation.FlightScene | Activation.LoadedVessels;

        protected override void OnStart()
        {
            base.OnStart();
            GameEvents.onVesselWasModified.Add(OnVesselModified);
            GameEvents.onPartDie.Add(HandlePartDie);
            _topologyDirty = true;
            RebuildTopologyIfNeeded();
        }

        public override void OnLoadVessel()
        {
            base.OnLoadVessel();
            _topologyDirty = true;
            enabled = true;
        }

        public override void OnGoOffRails()
        {
            base.OnGoOffRails();
            _topologyDirty = true;
            enabled = true;
        }

        private void OnDestroy()
        {
            GameEvents.onVesselWasModified.Remove(OnVesselModified);
            GameEvents.onPartDie.Remove(HandlePartDie);
            ClearAllRegistryEntries();
        }

        private void OnVesselModified(Vessel v)
        {
            if (v == vessel)
            {
                _topologyDirty = true;
                enabled = true;
            }
        }

        private void HandlePartDie(Part p)
        {
            if (p != null && p.vessel == vessel)
            {
                _topologyDirty = true;
                enabled = true;
            }
        }

        /// <summary>
        /// Called by ModuleBPNPEngineCluster whenever Diff. Thrust toggle, floor, scope, or ring state changes.
        /// </summary>
        public void NotifyConfigChanged()
        {
            _topologyDirty = true;
            enabled = true;
        }

        private void ClearAllRegistryEntries()
        {
            for (int i = 0; i < _engineCount; i++)
                DifferentialThrustRegistry.Remove(_engines[i].EngineInstanceId);
        }

        private void RebuildTopologyIfNeeded()
        {
            if (!_topologyDirty) return;
            _topologyDirty = false;

            // Remove stale registry scales & restore clean multipliers before rebuilding
            ResetAllActiveModulations();
            ClearAllRegistryEntries();

            _partCount = 0;
            _engineCount = 0;
            _nozzleCount = 0;

            if (vessel == null || !vessel.loaded || vessel.Parts == null)
            {
                enabled = false;
                return;
            }

            var vParts = vessel.Parts;
            int vCount = vParts.Count;

            for (int p = 0; p < vCount; p++)
            {
                Part part = vParts[p];
                if (part == null) continue;

                ModuleBPNPEngineCluster uec = part.FindModuleImplementing<ModuleBPNPEngineCluster>();
                if (uec == null || !uec.diffThrustEnabled) continue;

                // Ensure capacity for _parts
                if (_partCount >= _parts.Length)
                    Array.Resize(ref _parts, Mathf.Max(8, _parts.Length * 2));
                int partIdx = _partCount++;
                _parts[partIdx] = uec;
                uec.SetCachedTorque(Vector3.zero, Vector3.zero);

                EngineBaseline[] baselines = uec.GetEngineBaselines();
                if (baselines == null || baselines.Length == 0) continue;

                bool[] slotActive = uec.SlotActive;

                for (int e = 0; e < baselines.Length; e++)
                {
                    EngineBaseline eb = baselines[e];
                    if (eb == null || eb.Engine == null || eb.Engine.thrustTransforms == null) continue;

                    int tfCount = eb.Engine.thrustTransforms.Count;
                    if (tfCount == 0) continue;

                    if (_engineCount >= _engines.Length)
                        Array.Resize(ref _engines, Mathf.Max(8, _engines.Length * 2));

                    int engIdx = _engineCount++;
                    int firstNozzle = _nozzleCount;

                    for (int k = 0; k < tfCount; k++)
                    {
                        Transform tt = eb.Engine.thrustTransforms[k];
                        if (tt == null) continue;

                        int sIdx = (eb.TransformToSlotIndex != null && k < eb.TransformToSlotIndex.Length)
                            ? eb.TransformToSlotIndex[k]
                            : 0;

                        // Skip nozzles belonging to shut-down rings!
                        if (slotActive != null && sIdx >= 0 && sIdx < slotActive.Length && !slotActive[sIdx])
                            continue;

                        float share = (eb.TransformBaseShare != null && k < eb.TransformBaseShare.Length)
                            ? eb.TransformBaseShare[k]
                            : (1f / tfCount);

                        if (_nozzleCount >= _nozzles.Length)
                            Array.Resize(ref _nozzles, Mathf.Max(32, _nozzles.Length * 2));

                        _nozzles[_nozzleCount++] = new NozzleEntry
                        {
                            EngineEntryIdx = engIdx,
                            TransformIdx = k,
                            SlotIndex = sIdx,
                            BaseShare = share,
                            ThrustTransform = tt,
                            FactorU = 1f
                        };
                    }

                    int added = _nozzleCount - firstNozzle;
                    if (added == 0)
                    {
                        _engineCount--;
                        continue;
                    }

                    _engines[engIdx] = new EngineEntry
                    {
                        Cluster = uec,
                        Engine = eb.Engine,
                        Baseline = eb,
                        EngineInstanceId = eb.Engine.GetInstanceID(),
                        PartIdx = partIdx,
                        FirstNozzle = firstNozzle,
                        NozzleCount = added,
                        LastAppliedScale = 1f,
                        WasModulated = false,
                        PlumesDirty = false
                    };
                }
            }

            // ZERO-CPU OPTIMIZATION: disable FixedUpdate completely on vessels without Diff. Thrust engines!
            if (_engineCount == 0)
            {
                _smoothedPitch = 0f;
                _smoothedYaw = 0f;
                _wasModulatingAny = false;
                enabled = false;
            }
            else
            {
                // Evaluate per-part axis coverage ONCE on topology rebuild (or deferred until ReferenceTransform is ready)
                _coverageDirty = true;
                UpdateGimbalCoverageForAllParts();
                enabled = true;
            }
        }

        private void UpdateGimbalCoverageForAllParts()
        {
            if (vessel == null || vessel.ReferenceTransform == null) return;
            _coverageDirty = false;
            Transform refTf = vessel.ReferenceTransform;
            Vector3 localCoM = refTf.InverseTransformPoint(vessel.CurrentCoM);

            float globalLx = 0f;
            float globalLz = 0f;

            for (int e = 0; e < _engineCount; e++)
            {
                bool isVesselWide = _engines[e].Cluster.diffThrustVesselWide;
                int start = _engines[e].FirstNozzle;
                int end = start + _engines[e].NozzleCount;
                for (int n = start; n < end; n++)
                {
                    Transform tt = _nozzles[n].ThrustTransform;
                    if (tt == null) continue;
                    DifferentialThrustMath.ComputeUnitPitchYawTorque(refTf, localCoM, tt, out float tx, out float tz);
                    _nozzles[n].TauX = tx;
                    _nozzles[n].TauZ = tz;

                    if (isVesselWide)
                    {
                        float ax = tx < 0f ? -tx : tx;
                        float az = tz < 0f ? -tz : tz;
                        if (ax > globalLx) globalLx = ax;
                        if (az > globalLz) globalLz = az;
                    }
                }
            }

            for (int p = 0; p < _partCount; p++)
            {
                ModuleBPNPEngineCluster uec = _parts[p];
                if (uec == null) continue;

                float lx, lz;
                if (uec.diffThrustVesselWide)
                {
                    lx = globalLx;
                    lz = globalLz;
                }
                else
                {
                    lx = 0f;
                    lz = 0f;
                    for (int e = 0; e < _engineCount; e++)
                    {
                        if (_engines[e].PartIdx != p) continue;
                        int start = _engines[e].FirstNozzle;
                        int end = start + _engines[e].NozzleCount;
                        for (int n = start; n < end; n++)
                        {
                            float ax = _nozzles[n].TauX < 0f ? -_nozzles[n].TauX : _nozzles[n].TauX;
                            float az = _nozzles[n].TauZ < 0f ? -_nozzles[n].TauZ : _nozzles[n].TauZ;
                            if (ax > lx) lx = ax;
                            if (az > lz) lz = az;
                        }
                    }
                }

                DifferentialThrustMath.EvaluateAxisCoverage(
                    lx, lz, uec.diffThrustPitch, uec.diffThrustYaw,
                    out bool pitchCovered, out bool yawCovered);
                uec.ApplyDetectedAxisCoverage(pitchCovered, yawCovered);
            }
        }

        private void FixedUpdate()
        {
            if (!HighLogic.LoadedSceneIsFlight) return;

            if (_topologyDirty)
            {
                RebuildTopologyIfNeeded();
                if (!enabled) return;
            }

            if (vessel == null || !vessel.loaded || vessel.packed || vessel.ReferenceTransform == null)
            {
                if (_wasModulatingAny)
                    ResetAllActiveModulations();
                return;
            }

            if (_coverageDirty)
                UpdateGimbalCoverageForAllParts();

            // Quick scan: check if ANY participating engine is currently ignited and producing thrust
            bool anyBurning = false;
            float maxResponseSpeed = 0f;
            bool hasInstantResponse = false;

            for (int i = 0; i < _engineCount; i++)
            {
                ModuleEngines eng = _engines[i].Engine;
                if (eng != null && eng.EngineIgnited && eng.isOperational && !eng.flameout && (eng.finalThrust > 0.001f || eng.requestedThrottle > 0.001f))
                {
                    anyBurning = true;
                    float rs = _engines[i].Cluster.diffThrustResponseSpeed;
                    if (rs <= 0.01f) hasInstantResponse = true;
                    else if (rs > maxResponseSpeed) maxResponseSpeed = rs;
                }
            }

            if (!anyBurning)
            {
                if (_wasModulatingAny)
                    ResetAllActiveModulations();
                ZeroAllCachedTorques();
                _smoothedPitch = 0f;
                _smoothedYaw = 0f;
                return;
            }

            Transform refTf = vessel.ReferenceTransform;
            Vector3 localCoM = refTf.InverseTransformPoint(vessel.CurrentCoM);

            // 1. Compute live unit pitch/yaw torques (tauX, tauZ) & global Vessel-Wide normalization (Lx, Lz)
            float globalLx = 0f;
            float globalLz = 0f;

            for (int e = 0; e < _engineCount; e++)
            {
                ModuleEngines eng = _engines[e].Engine;
                if (eng == null || !eng.EngineIgnited || !eng.isOperational || eng.flameout)
                    continue;

                bool isVesselWide = _engines[e].Cluster.diffThrustVesselWide;
                int start = _engines[e].FirstNozzle;
                int end = start + _engines[e].NozzleCount;

                for (int n = start; n < end; n++)
                {
                    Transform tt = _nozzles[n].ThrustTransform;
                    if (tt == null) continue;

                    DifferentialThrustMath.ComputeUnitPitchYawTorque(refTf, localCoM, tt, out float tx, out float tz);
                    _nozzles[n].TauX = tx;
                    _nozzles[n].TauZ = tz;

                    if (isVesselWide)
                    {
                        float ax = tx < 0f ? -tx : tx;
                        float az = tz < 0f ? -tz : tz;
                        if (ax > globalLx) globalLx = ax;
                        if (az > globalLz) globalLz = az;
                    }
                }
            }

            float globalInvLx = globalLx > DifferentialThrustMath.MinLeverArmMeters ? (1f / globalLx) : 0f;
            float globalInvLz = globalLz > DifferentialThrustMath.MinLeverArmMeters ? (1f / globalLz) : 0f;

            // 2. Update cached ITorqueProvider potential torques ONCE per FixedUpdate for SAS & MechJeb2
            ZeroAllCachedTorques();
            UpdatePotentialTorques(globalInvLx, globalInvLz);

            // 3. Read pilot / Stock SAS / MechJeb2 Pitch & Yaw commands with optional response smoothing
            float rawPitch = Mathf.Clamp(vessel.ctrlState.pitch, -1f, 1f);
            float rawYaw = Mathf.Clamp(vessel.ctrlState.yaw, -1f, 1f);

            if (hasInstantResponse || maxResponseSpeed <= 0.01f)
            {
                _smoothedPitch = rawPitch;
                _smoothedYaw = rawYaw;
            }
            else
            {
                float alpha = Mathf.Clamp01(maxResponseSpeed * TimeWarp.fixedDeltaTime);
                _smoothedPitch = Mathf.Lerp(_smoothedPitch, rawPitch, alpha);
                _smoothedYaw = Mathf.Lerp(_smoothedYaw, rawYaw, alpha);
            }

            bool steeringActive =
                Mathf.Abs(_smoothedPitch) > DifferentialThrustMath.InputDeadzone ||
                Mathf.Abs(_smoothedYaw) > DifferentialThrustMath.InputDeadzone;

            if (!steeringActive)
            {
                if (_wasModulatingAny)
                    ResetAllActiveModulations();
                _smoothedPitch = 0f;
                _smoothedYaw = 0f;
                return;
            }

            // 4. Solve per-nozzle u_k in [floor, 1.0] & per-engine average scale u_bar
            _wasModulatingAny = true;

            for (int e = 0; e < _engineCount; e++)
            {
                ref EngineEntry entry = ref _engines[e];
                ModuleEngines eng = entry.Engine;
                ModuleBPNPEngineCluster uec = entry.Cluster;

                if (eng == null || !eng.EngineIgnited || !eng.isOperational || eng.flameout)
                {
                    if (entry.WasModulated)
                        ResetSingleEngine(ref entry);
                    continue;
                }

                float cmdP = (uec.diffThrustPitch && uec.PitchCoveredByDiffThrust) ? _smoothedPitch : 0f;
                float cmdY = (uec.diffThrustYaw && uec.YawCoveredByDiffThrust) ? _smoothedYaw : 0f;

                if (Mathf.Abs(cmdP) <= DifferentialThrustMath.InputDeadzone &&
                    Mathf.Abs(cmdY) <= DifferentialThrustMath.InputDeadzone)
                {
                    if (entry.WasModulated)
                        ResetSingleEngine(ref entry);
                    continue;
                }

                float invLx = globalInvLx;
                float invLz = globalInvLz;

                // Cluster-Only scope uses strictly this part's own lever arms
                if (!uec.diffThrustVesselWide)
                {
                    float localLx = 0f, localLz = 0f;
                    int s0 = entry.FirstNozzle;
                    int s1 = s0 + entry.NozzleCount;
                    for (int n = s0; n < s1; n++)
                    {
                        float ax = _nozzles[n].TauX < 0f ? -_nozzles[n].TauX : _nozzles[n].TauX;
                        float az = _nozzles[n].TauZ < 0f ? -_nozzles[n].TauZ : _nozzles[n].TauZ;
                        if (ax > localLx) localLx = ax;
                        if (az > localLz) localLz = az;
                    }
                    invLx = localLx > DifferentialThrustMath.MinLeverArmMeters ? (1f / localLx) : 0f;
                    invLz = localLz > DifferentialThrustMath.MinLeverArmMeters ? (1f / localLz) : 0f;
                }

                if (invLx == 0f && invLz == 0f)
                {
                    if (entry.WasModulated)
                        ResetSingleEngine(ref entry);
                    continue;
                }

                float floor = Mathf.Clamp(uec.diffThrustMinFloorPct * 0.01f, 0f, 0.95f);

                int start = entry.FirstNozzle;
                int end = start + entry.NozzleCount;
                float baseSum = 0f;
                float weightedSum = 0f;

                for (int n = start; n < end; n++)
                {
                    float u = DifferentialThrustMath.ComputeNozzleFactor(
                        cmdP, cmdY, _nozzles[n].TauX, _nozzles[n].TauZ, invLx, invLz, floor);
                    _nozzles[n].FactorU = u;

                    float share = _nozzles[n].BaseShare;
                    baseSum += share;
                    weightedSum += share * u;
                }

                if (baseSum <= 1e-6f || weightedSum <= 1e-6f)
                    continue;

                float uBar = weightedSum / baseSum;
                if (uBar < floor) uBar = floor;
                if (uBar > 1f) uBar = 1f;

                // Apply cross-part throttle modulation via fast Registry (used by ModuleEngines.UpdateThrottle Postfix)
                entry.LastAppliedScale = uBar;
                DifferentialThrustRegistry.SetScale(entry.EngineInstanceId, uBar);

                // Apply intra-cluster force distribution via thrustTransformMultipliers (in-place, 0 allocations)
                if (entry.NozzleCount > 1 && eng.thrustTransformMultipliers != null)
                {
                    var mults = eng.thrustTransformMultipliers;
                    int mCount = mults.Count;
                    float invWeighted = 1f / weightedSum;

                    // Zero out any shut-down ring transforms first
                    for (int k = 0; k < mCount; k++)
                        mults[k] = 0f;

                    for (int n = start; n < end; n++)
                    {
                        int tIdx = _nozzles[n].TransformIdx;
                        if (tIdx >= 0 && tIdx < mCount)
                            mults[tIdx] = (_nozzles[n].BaseShare * _nozzles[n].FactorU) * invWeighted;
                    }

                    // Zero-GC per-slot visual feedback (Waterfall plume scale/extinguish + EngineCore glow dim/off)
                    if (uec.diffThrustPlumeVisual && uec.TotalEngineCount > 1)
                    {
                        int slotCount = uec.TotalEngineCount;
                        if (_slotRatioScratch.Length < slotCount)
                            _slotRatioScratch = new float[slotCount];
                        for (int s = 0; s < slotCount; s++) _slotRatioScratch[s] = 1f;

                        for (int n = start; n < end; n++)
                        {
                            int sIdx = _nozzles[n].SlotIndex;
                            if (sIdx >= 0 && sIdx < slotCount)
                                _slotRatioScratch[sIdx] = _nozzles[n].FactorU;
                        }

                        uec.ApplyDiffVisualFeedback(_slotRatioScratch, slotCount);
                        entry.PlumesDirty = true;
                    }
                }

                entry.WasModulated = true;
            }
        }

        private void ZeroAllCachedTorques()
        {
            for (int p = 0; p < _partCount; p++)
            {
                if (_parts[p] != null)
                    _parts[p].SetCachedTorque(Vector3.zero, Vector3.zero);
            }
        }

        private void UpdatePotentialTorques(float globalInvLx, float globalInvLz)
        {
            for (int e = 0; e < _engineCount; e++)
            {
                ref EngineEntry entry = ref _engines[e];
                ModuleEngines eng = entry.Engine;
                ModuleBPNPEngineCluster uec = entry.Cluster;

                if (eng == null || !eng.EngineIgnited || !eng.isOperational || eng.flameout || eng.finalThrust <= 0.001f)
                    continue;

                // Recover nominal un-throttled thrust so SAS potential torque stays stable mid-turn
                float scale = entry.LastAppliedScale > 0.05f ? entry.LastAppliedScale : 1f;
                float nominalThrust = eng.finalThrust / scale;
                if (nominalThrust > eng.maxThrust) nominalThrust = eng.maxThrust;

                float floor = Mathf.Clamp(uec.diffThrustMinFloorPct * 0.01f, 0f, 0.95f);
                float depth = 1f - floor;
                if (depth <= 0.001f) continue;

                float invLx = globalInvLx;
                float invLz = globalInvLz;

                if (!uec.diffThrustVesselWide)
                {
                    float localLx = 0f, localLz = 0f;
                    int s0 = entry.FirstNozzle;
                    int s1 = s0 + entry.NozzleCount;
                    for (int n = s0; n < s1; n++)
                    {
                        float ax = _nozzles[n].TauX < 0f ? -_nozzles[n].TauX : _nozzles[n].TauX;
                        float az = _nozzles[n].TauZ < 0f ? -_nozzles[n].TauZ : _nozzles[n].TauZ;
                        if (ax > localLx) localLx = ax;
                        if (az > localLz) localLz = az;
                    }
                    invLx = localLx > DifferentialThrustMath.MinLeverArmMeters ? (1f / localLx) : 0f;
                    invLz = localLz > DifferentialThrustMath.MinLeverArmMeters ? (1f / localLz) : 0f;
                }

                int start = entry.FirstNozzle;
                int end = start + entry.NozzleCount;
                float baseSum = 0f;
                for (int n = start; n < end; n++)
                    baseSum += _nozzles[n].BaseShare;
                if (baseSum <= 1e-6f) continue;

                float thrustPerShare = nominalThrust / baseSum;
                float posX = 0f, negX = 0f, posZ = 0f, negZ = 0f;
                bool doPitch = uec.diffThrustPitch && uec.PitchCoveredByDiffThrust && invLx > 0f;
                bool doYaw = uec.diffThrustYaw && uec.YawCoveredByDiffThrust && invLz > 0f;

                for (int n = start; n < end; n++)
                {
                    float fk = thrustPerShare * _nozzles[n].BaseShare;
                    if (doPitch)
                    {
                        float tx = _nozzles[n].TauX;
                        // +Pitch desires -X torque -> nozzles with tx > 0 throttle down by depth * (tx * invLx)
                        if (tx > 0f) posX += fk * depth * (tx * tx * invLx);
                        else if (tx < 0f) negX += fk * depth * (tx * tx * invLx);
                    }
                    if (doYaw)
                    {
                        float tz = _nozzles[n].TauZ;
                        // +Yaw desires -Z torque -> nozzles with tz > 0 throttle down by depth * (tz * invLz)
                        if (tz > 0f) posZ += fk * depth * (tz * tz * invLz);
                        else if (tz < 0f) negZ += fk * depth * (tz * tz * invLz);
                    }
                }

                uec.AddCachedTorque(new Vector3(posX, 0f, posZ), new Vector3(negX, 0f, negZ));
            }
        }

        private void ResetAllActiveModulations()
        {
            for (int e = 0; e < _engineCount; e++)
            {
                if (_engines[e].WasModulated || _engines[e].PlumesDirty)
                    ResetSingleEngine(ref _engines[e]);
            }
            _wasModulatingAny = false;
        }

        private void ResetSingleEngine(ref EngineEntry entry)
        {
            entry.LastAppliedScale = 1f;
            entry.WasModulated = false;
            DifferentialThrustRegistry.Remove(entry.EngineInstanceId);

            if (entry.Cluster != null)
            {
                // Restore balanced equal-share multipliers for active slots
                if (entry.Engine != null && entry.Engine.thrustTransformMultipliers != null && entry.NozzleCount > 1)
                {
                    var mults = entry.Engine.thrustTransformMultipliers;
                    int mCount = mults.Count;
                    for (int k = 0; k < mCount; k++) mults[k] = 0f;

                    float baseSum = 0f;
                    int start = entry.FirstNozzle;
                    int end = start + entry.NozzleCount;
                    for (int n = start; n < end; n++)
                        baseSum += _nozzles[n].BaseShare;

                    if (baseSum > 1e-6f)
                    {
                        float inv = 1f / baseSum;
                        for (int n = start; n < end; n++)
                        {
                            int tIdx = _nozzles[n].TransformIdx;
                            if (tIdx >= 0 && tIdx < mCount)
                                mults[tIdx] = _nozzles[n].BaseShare * inv;
                        }
                    }
                }

                if (entry.PlumesDirty)
                {
                    entry.Cluster.ResetDiffVisualFeedback();
                    entry.PlumesDirty = false;
                }
            }
        }
    }
}
