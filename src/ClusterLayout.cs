using System;
using System.Collections.Generic;
using UnityEngine;

namespace BestPartIsNoPart
{
    /// <summary>
    /// Logical ring group for independent ring shutdown and future differential throttle TVC.
    /// </summary>
    public enum EngineRingGroup : byte
    {
        Center = 0,
        Inner = 1,
        Outer = 2
    }

    /// <summary>
    /// Normalized local-space definition for one engine instance in a cluster.
    /// X and Z are expressed in multiples of the engine's auto-measured diameter.
    /// </summary>
    public struct ClusterSlot
    {
        public float X;
        public float Z;
        public float BaseRotationDeg;
        public float RotationDir;
        public EngineRingGroup Group;

        public ClusterSlot(float x, float z, float baseRotationDeg, EngineRingGroup group, float rotationDir = 1f)
        {
            X = x;
            Z = z;
            BaseRotationDeg = baseRotationDeg;
            RotationDir = rotationDir;
            Group = group;
        }
    }

    /// <summary>
    /// Named preset layout definition (built-in or loaded from BPNP_CLUSTER_LAYOUT ConfigNodes).
    /// </summary>
    public sealed class ClusterLayoutPreset
    {
        public readonly string Id;
        public readonly string DisplayName;
        public readonly ClusterSlot[] Slots;
        public readonly int CenterCount;
        public readonly int InnerCount;
        public readonly int OuterCount;

        public int TotalCount => Slots.Length;

        public ClusterLayoutPreset(string id, string displayName, ClusterSlot[] slots)
        {
            Id = id;
            DisplayName = displayName;
            Slots = slots ?? new[] { new ClusterSlot(0f, 0f, 0f, EngineRingGroup.Center) };

            int c = 0, i = 0, o = 0;
            for (int k = 0; k < Slots.Length; k++)
            {
                switch (Slots[k].Group)
                {
                    case EngineRingGroup.Center: c++; break;
                    case EngineRingGroup.Inner: i++; break;
                    case EngineRingGroup.Outer: o++; break;
                }
            }
            CenterCount = c;
            InnerCount = i;
            OuterCount = o;
        }
    }

    /// <summary>
    /// Registry of curated rocket cluster presets plus parametric multi-ring layout generation
    /// (up to 50 engines, e.g. SpaceX Super Heavy 3+10+20, N1 6+24, Falcon 9 1+8, Saturn V 1+4).
    /// </summary>
    public static class ClusterLayoutCatalog
    {
        public const int MaxCustomCenter = 6;
        public const int MaxCustomInner = 16;
        public const int MaxCustomOuter = 28;
        public const int MaxTotalEngines = 50;

        /// <summary>
        /// Standard minimum center-to-center spacing factor (1.05x nozzle diameter = 5% clearance).
        /// </summary>
        public const float BaseClearance = 1.05f;

        private static bool _initialized;
        private static ClusterLayoutPreset[] _presets;
        private static string[] _presetIds;
        private static string[] _presetDisplayNames;
        private static Dictionary<string, int> _idToIndex;

        public static ClusterLayoutPreset[] Presets
        {
            get { EnsureInitialized(); return _presets; }
        }

        public static string[] PresetIds
        {
            get { EnsureInitialized(); return _presetIds; }
        }

        public static string[] PresetDisplayNames
        {
            get { EnsureInitialized(); return _presetDisplayNames; }
        }

        public static int FindPresetIndex(string id)
        {
            EnsureInitialized();
            if (!string.IsNullOrEmpty(id) && _idToIndex.TryGetValue(id, out int idx))
                return idx;
            return 0;
        }

        public static ClusterLayoutPreset GetPreset(string id)
        {
            EnsureInitialized();
            return _presets[FindPresetIndex(id)];
        }

        public static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            var list = new List<ClusterLayoutPreset>(32);

            // --- Classic small & medium clusters ---
            list.Add(new ClusterLayoutPreset("Single", "Single (1)",
                new[] { new ClusterSlot(0f, 0f, 0f, EngineRingGroup.Center) }));

            list.Add(new ClusterLayoutPreset("Twin", "Twin (2)",
                BuildCustomMultiRing(0, 0, 2, 1f, 1f)));

            list.Add(new ClusterLayoutPreset("Triple", "Triple (3)",
                BuildCustomMultiRing(0, 0, 3, 1f, 1f)));

            list.Add(new ClusterLayoutPreset("Quad", "Quad (4)",
                BuildCustomMultiRing(0, 0, 4, 1f, 1f)));

            list.Add(new ClusterLayoutPreset("Five_1_4", "Five 1+4 (Saturn V)",
                BuildCustomMultiRing(1, 0, 4, 1f, 1f)));

            list.Add(new ClusterLayoutPreset("Six_Ring", "Six Ring (6)",
                BuildCustomMultiRing(0, 0, 6, 1f, 1f)));

            list.Add(new ClusterLayoutPreset("Seven_1_6", "Seven 1+6 (Hex)",
                BuildCustomMultiRing(1, 0, 6, 1f, 1f)));

            list.Add(new ClusterLayoutPreset("Eight_Ring", "Eight Ring (8)",
                BuildCustomMultiRing(0, 0, 8, 1f, 1f)));

            list.Add(new ClusterLayoutPreset("Nine_1_8", "Nine 1+8 (Falcon 9)",
                BuildCustomMultiRing(1, 0, 8, 1f, 1f)));

            list.Add(new ClusterLayoutPreset("Nine_1_2_6", "Nine 1+2+6",
                BuildCustomMultiRing(1, 2, 6, 1f, 1f)));

            list.Add(new ClusterLayoutPreset("Grid_3x3", "Grid 3x3 (9)",
                BuildGrid(3, 3)));

            list.Add(new ClusterLayoutPreset("Ten_3_7", "Ten 3+7",
                BuildCustomMultiRing(3, 0, 7, 1f, 1f)));

            list.Add(new ClusterLayoutPreset("Twelve_3_9", "Twelve 3+9",
                BuildCustomMultiRing(3, 0, 9, 1f, 1f)));

            list.Add(new ClusterLayoutPreset("Thirteen_1_4_8", "Thirteen 1+4+8",
                BuildCustomMultiRing(1, 4, 8, 1f, 1f)));

            list.Add(new ClusterLayoutPreset("Grid_4x4", "Grid 4x4 (16)",
                BuildGrid(4, 4)));

            // --- Heavy & Super Heavy multi-ring clusters (Starship / N1 / Hex) ---
            list.Add(new ClusterLayoutPreset("Nineteen_1_6_12", "Nineteen 1+6+12 (Hex-2)",
                BuildCustomMultiRing(1, 6, 12, 1f, 1f)));

            list.Add(new ClusterLayoutPreset("TwentyOne_3_6_12", "Twenty-One 3+6+12",
                BuildCustomMultiRing(3, 6, 12, 1f, 1f)));

            list.Add(new ClusterLayoutPreset("TwentyFive_1_8_16", "Twenty-Five 1+8+16",
                BuildCustomMultiRing(1, 8, 16, 1f, 1f)));

            list.Add(new ClusterLayoutPreset("SuperHeavy_29", "Super Heavy 29 (3+8+18)",
                BuildCustomMultiRing(3, 8, 18, 1f, 1f)));

            list.Add(new ClusterLayoutPreset("N1_30", "N1 Block-A 30 (6+24)",
                BuildCustomMultiRing(6, 0, 24, 1f, 1f)));

            list.Add(new ClusterLayoutPreset("SuperHeavy_33", "Super Heavy 33 (3+10+20)",
                BuildCustomMultiRing(3, 10, 20, 1f, 1f)));

            list.Add(new ClusterLayoutPreset("ThirtySeven_Hex3", "Thirty-Seven 1+6+12+18",
                BuildHex3()));

            // Load any user-defined BPNP_CLUSTER_LAYOUT nodes from GameData
            try
            {
                if (GameDatabase.Instance != null)
                {
                    ConfigNode[] customNodes = GameDatabase.Instance.GetConfigNodes("BPNP_CLUSTER_LAYOUT");
                    if (customNodes != null)
                    {
                        for (int i = 0; i < customNodes.Length; i++)
                        {
                            ClusterLayoutPreset parsed = ParseConfigLayout(customNodes[i]);
                            if (parsed != null)
                            {
                                bool replaced = false;
                                for (int j = 0; j < list.Count; j++)
                                {
                                    if (string.Equals(list[j].Id, parsed.Id, StringComparison.OrdinalIgnoreCase))
                                    {
                                        list[j] = parsed;
                                        replaced = true;
                                        break;
                                    }
                                }
                                if (!replaced)
                                    list.Add(parsed);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[BestPartIsNoPart] Error loading BPNP_CLUSTER_LAYOUT configs: " + ex.Message);
            }

            _presets = list.ToArray();
            _presetIds = new string[_presets.Length];
            _presetDisplayNames = new string[_presets.Length];
            _idToIndex = new Dictionary<string, int>(_presets.Length, StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < _presets.Length; i++)
            {
                _presetIds[i] = _presets[i].Id;
                _presetDisplayNames[i] = _presets[i].DisplayName;
                if (!_idToIndex.ContainsKey(_presets[i].Id))
                    _idToIndex.Add(_presets[i].Id, i);
            }
        }

        /// <summary>
        /// Minimum circumradius (in diameter units) so <paramref name="count"/> circles of diameter 1.0
        /// have at least <see cref="BaseClearance"/> center-to-center spacing.
        /// </summary>
        public static float MinPolygonRadius(int count)
        {
            if (count <= 1) return 0f;
            if (count == 2) return BaseClearance * 0.5f;
            return (BaseClearance * 0.5f) / Mathf.Sin(Mathf.PI / count);
        }

        /// <summary>
        /// Generates a non-overlapping multi-ring cluster (Center + Inner Ring + Outer Ring).
        /// </summary>
        public static ClusterSlot[] BuildCustomMultiRing(
            int centerCount,
            int innerCount,
            int outerCount,
            float innerRadiusMult,
            float outerRadiusMult)
        {
            centerCount = Mathf.Clamp(centerCount, 0, MaxCustomCenter);
            innerCount = Mathf.Clamp(innerCount, 0, MaxCustomInner);
            outerCount = Mathf.Clamp(outerCount, 0, MaxCustomOuter);

            int total = centerCount + innerCount + outerCount;
            if (total <= 0)
                return new[] { new ClusterSlot(0f, 0f, 0f, EngineRingGroup.Center) };

            if (total > MaxTotalEngines)
            {
                int excess = total - MaxTotalEngines;
                int trimOuter = Mathf.Min(outerCount, excess);
                outerCount -= trimOuter;
                excess -= trimOuter;
                int trimInner = Mathf.Min(innerCount, excess);
                innerCount -= trimInner;
                total = centerCount + innerCount + outerCount;
            }

            var slots = new ClusterSlot[total];
            int writeIdx = 0;

            float rCenter = 0f;
            if (centerCount > 0)
            {
                rCenter = MinPolygonRadius(centerCount);
                AddRing(slots, ref writeIdx, centerCount, rCenter, 0f, EngineRingGroup.Center);
            }

            float rInner = rCenter;
            if (innerCount > 0)
            {
                float rMinClear = centerCount > 0 ? (rCenter + BaseClearance) : 0f;
                rInner = Mathf.Max(rMinClear, MinPolygonRadius(innerCount)) * Mathf.Clamp(innerRadiusMult, 0.5f, 2.5f);
                float phaseDeg = centerCount > 0 ? (180f / innerCount) : 0f;
                AddRing(slots, ref writeIdx, innerCount, rInner, phaseDeg, EngineRingGroup.Inner);
            }

            if (outerCount > 0)
            {
                bool hasPrior = (centerCount > 0 || innerCount > 0);
                float rMinClear = hasPrior ? (rInner + BaseClearance) : 0f;
                float rOuter = Mathf.Max(rMinClear, MinPolygonRadius(outerCount)) * Mathf.Clamp(outerRadiusMult, 0.5f, 2.5f);
                float phaseDeg = (innerCount > 0 && outerCount == innerCount * 2) ? (90f / innerCount) : 0f;
                AddRing(slots, ref writeIdx, outerCount, rOuter, phaseDeg, EngineRingGroup.Outer);
            }

            return slots;
        }

        private static void AddRing(ClusterSlot[] dst, ref int writeIdx, int count, float radius, float startAngleDeg, EngineRingGroup group)
        {
            if (count == 1 && radius <= 0.0001f)
            {
                dst[writeIdx++] = new ClusterSlot(0f, 0f, 0f, group);
                return;
            }

            float stepDeg = 360f / count;
            for (int i = 0; i < count; i++)
            {
                float angleDeg = startAngleDeg + i * stepDeg;
                float rad = angleDeg * Mathf.Deg2Rad;
                float x = Mathf.Sin(rad) * radius;
                float z = Mathf.Cos(rad) * radius;
                dst[writeIdx++] = new ClusterSlot(x, z, angleDeg, group);
            }
        }

        private static ClusterSlot[] BuildGrid(int cols, int rows)
        {
            var slots = new ClusterSlot[cols * rows];
            float halfX = (cols - 1) * 0.5f;
            float halfZ = (rows - 1) * 0.5f;
            int idx = 0;
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    float gx = (c - halfX) * BaseClearance;
                    float gz = (r - halfZ) * BaseClearance;
                    bool isInterior = (r > 0 && r < rows - 1 && c > 0 && c < cols - 1);
                    EngineRingGroup grp = isInterior ? EngineRingGroup.Center : EngineRingGroup.Outer;
                    float yaw = (Mathf.Abs(gx) < 0.001f && Mathf.Abs(gz) < 0.001f)
                        ? 0f
                        : Mathf.Atan2(gx, gz) * Mathf.Rad2Deg;
                    slots[idx++] = new ClusterSlot(gx, gz, yaw, grp);
                }
            }
            return slots;
        }

        private static ClusterSlot[] BuildHex3()
        {
            // 1 center + 6 inner-1 + 12 inner-2 + 18 outer = 37
            var slots = new ClusterSlot[37];
            int idx = 0;
            slots[idx++] = new ClusterSlot(0f, 0f, 0f, EngineRingGroup.Center);
            AddRing(slots, ref idx, 6, BaseClearance, 0f, EngineRingGroup.Inner);
            AddRing(slots, ref idx, 12, BaseClearance * 2.0f, 15f, EngineRingGroup.Inner);
            AddRing(slots, ref idx, 18, BaseClearance * 3.0f, 10f, EngineRingGroup.Outer);
            return slots;
        }

        private static ClusterLayoutPreset ParseConfigLayout(ConfigNode node)
        {
            string id = node.GetValue("name");
            if (string.IsNullOrEmpty(id)) return null;
            string display = node.GetValue("displayName");
            if (string.IsNullOrEmpty(display)) display = id;

            ConfigNode[] posNodes = node.GetNodes("POSITION");
            if (posNodes == null || posNodes.Length == 0) return null;

            int count = Mathf.Min(posNodes.Length, MaxTotalEngines);
            var slots = new ClusterSlot[count];
            for (int i = 0; i < count; i++)
            {
                ConfigNode pn = posNodes[i];
                float x = 0f, z = 0f, rot = 0f, dir = 1f;
                float.TryParse(pn.GetValue("x"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x);
                float.TryParse(pn.GetValue("z"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out z);
                float.TryParse(pn.GetValue("rotation"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out rot);
                if (pn.HasValue("direction"))
                    float.TryParse(pn.GetValue("direction"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dir);

                EngineRingGroup group = EngineRingGroup.Outer;
                string grpStr = pn.GetValue("group");
                if (!string.IsNullOrEmpty(grpStr))
                {
                    if (string.Equals(grpStr, "Center", StringComparison.OrdinalIgnoreCase)) group = EngineRingGroup.Center;
                    else if (string.Equals(grpStr, "Inner", StringComparison.OrdinalIgnoreCase)) group = EngineRingGroup.Inner;
                }
                else if (x * x + z * z < 0.01f)
                {
                    group = EngineRingGroup.Center;
                }

                slots[i] = new ClusterSlot(x, z, rot, group, dir);
            }

            return new ClusterLayoutPreset(id, display, slots);
        }
    }
}
