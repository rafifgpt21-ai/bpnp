using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace BestPartIsNoPart
{
    /// <summary>
    /// Ultra-lightweight static lookup table bridging BPNPDifferentialThrustVesselModule
    /// to the Harmony Postfix on ModuleEngines.UpdateThrottle.
    /// Fast path when idle or disabled: single static bool check (~0.5 ns, 0 bytes GC).
    /// </summary>
    internal static class DifferentialThrustRegistry
    {
        private static readonly Dictionary<int, float> _scalesByEngineId = new Dictionary<int, float>(32);

        public static bool HasActiveModulation;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryGetScale(int engineInstanceId, out float scale)
        {
            return _scalesByEngineId.TryGetValue(engineInstanceId, out scale);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void SetScale(int engineInstanceId, float scale)
        {
            if (scale >= 0.9995f)
            {
                if (_scalesByEngineId.Remove(engineInstanceId))
                    HasActiveModulation = _scalesByEngineId.Count > 0;
            }
            else
            {
                _scalesByEngineId[engineInstanceId] = scale;
                HasActiveModulation = true;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Remove(int engineInstanceId)
        {
            if (_scalesByEngineId.Remove(engineInstanceId))
                HasActiveModulation = _scalesByEngineId.Count > 0;
        }

        public static void ClearAll()
        {
            _scalesByEngineId.Clear();
            HasActiveModulation = false;
        }
    }

    /// <summary>
    /// Pure, allocation-free physics math for N1-style Differential Thrust Steering
    /// (Pitch = X, Yaw = Z in KSP vessel.ReferenceTransform space; Roll = Y = 0).
    /// </summary>
    internal static class DifferentialThrustMath
    {
        public const float MinLeverArmMeters = 0.05f;
        public const float MinAxisCoverageMeters = 0.15f;
        public const float AxisCoverageDominantRatio = 0.15f;
        public const float InputDeadzone = 0.0005f;

        /// <summary>
        /// Determines whether Pitch and/or Yaw are genuinely covered by Differential Thrust
        /// given maximum lever arms (lx, lz). A tiny asymmetric CoM offset on a 1-row cluster
        /// stays below the threshold so Gimbal automatically keeps handling the uncovered axis!
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void EvaluateAxisCoverage(
            float lx,
            float lz,
            bool wantPitch,
            bool wantYaw,
            out bool pitchCovered,
            out bool yawCovered)
        {
            float dom = lx > lz ? lx : lz;
            float threshold = dom * AxisCoverageDominantRatio;
            if (threshold < MinAxisCoverageMeters) threshold = MinAxisCoverageMeters;
            pitchCovered = wantPitch && lx >= threshold;
            yawCovered = wantYaw && lz >= threshold;
        }

        /// <summary>
        /// Computes unit pitch (X) and yaw (Z) torque per kN of thrust for a single nozzle
        /// in vessel.ReferenceTransform space.
        /// Matches KSP's Unity left-handed Cross(r, F) and ModuleReactionWheel sign convention:
        ///   ctrlState.pitch > 0 desires -X torque;
        ///   ctrlState.yaw   > 0 desires -Z torque.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ComputeUnitPitchYawTorque(
            Transform refTransform,
            Vector3 localCoM,
            Transform thrustTransform,
            out float tauX,
            out float tauZ)
        {
            Vector3 r = refTransform.InverseTransformPoint(thrustTransform.position) - localCoM;
            Vector3 d = refTransform.InverseTransformDirection(-thrustTransform.forward);
            // Cross(r, d) components X and Z (skip Y since differential thrust does not produce roll)
            tauX = r.y * d.z - r.z * d.y;
            tauZ = r.x * d.y - r.y * d.x;
        }

        /// <summary>
        /// Evaluates a single nozzle's throttle factor u in [floor, 1.0] under the N1 throttle-down law.
        /// Hard invariant: u is ALWAYS clamped to [floor, 1.0], preventing 0% throttle while steering.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeNozzleFactor(
            float cmdPitch,
            float cmdYaw,
            float tauX,
            float tauZ,
            float invLx,
            float invLz,
            float floor)
        {
            // Desired torque direction is (-cmdPitch, 0, -cmdYaw).
            // Positive alignment means nozzle HELPS the turn (keep at 1.0).
            // Negative alignment means nozzle OPPOSES the turn (throttle down toward floor).
            float align = (-cmdPitch * tauX * invLx) + (-cmdYaw * tauZ * invLz);
            if (align >= 0f) return 1f;

            float reduce = -align;
            if (reduce > 1f) reduce = 1f;
            float u = 1f - (1f - floor) * reduce;
            return u < floor ? floor : u;
        }
    }
}
