using System;
using System.Collections.Generic;
using UnityEngine;

namespace BestPartIsNoPart
{
    /// <summary>
    /// Handles zero-leak prefab cloning, local-space auto-diameter measurement,
    /// slot transform positioning, shroud suppression, material/visibility sync,
    /// and PhysX collider LOD optimization for large clusters.
    /// </summary>
    internal static class ClusterGeometryBuilder
    {
        public const string SlotPrefix = "BPNP_Slot_";
        public const string SlotZeroName = "BPNP_Slot_0";

        private static readonly Vector3[] BoundsCorners = new Vector3[8];

        public static Transform FindModelRoot(Part part)
        {
            if (part == null || part.transform == null) return null;
            return part.transform.Find("model");
        }

        public static Transform FindPrefabModelRoot(Part part)
        {
            if (part == null || part.partInfo == null || part.partInfo.partPrefab == null) return null;
            return part.partInfo.partPrefab.transform.Find("model");
        }

        public static HashSet<string> CollectShroudTransformNames(Part part)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (part == null) return names;

            var jettisons = part.GetComponents<ModuleJettison>();
            for (int i = 0; i < jettisons.Length; i++)
            {
                ModuleJettison j = jettisons[i];
                if (j == null) continue;
                if (!string.IsNullOrEmpty(j.jettisonName)) names.Add(j.jettisonName);
                if (!string.IsNullOrEmpty(j.activejettisonName)) names.Add(j.activejettisonName);
                if (j.jettisonTransform != null && !string.IsNullOrEmpty(j.jettisonTransform.name))
                    names.Add(j.jettisonTransform.name);
            }
            return names;
        }

        /// <summary>
        /// Measures the unscaled X/Z nozzle footprint diameter in <paramref name="measureRoot"/> local space,
        /// excluding stock fairing shrouds, inactive variants, and FX renderers.
        /// Independent of TweakScale (model.localScale) and world rotation.
        /// </summary>
        public static float MeasureAutoDiameter(Part part, Transform measureRoot, HashSet<string> shroudNames)
        {
            if (measureRoot == null) return 1.25f;

            Matrix4x4 rootWorldToLocal = measureRoot.worldToLocalMatrix;
            float minX = float.MaxValue, maxX = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;
            bool found = false;

            var meshFilters = measureRoot.GetComponentsInChildren<MeshFilter>(false);
            for (int i = 0; i < meshFilters.Length; i++)
            {
                MeshFilter mf = meshFilters[i];
                if (mf == null || mf.sharedMesh == null) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled) continue;
                if (IsExcludedFromBounds(mf.transform, measureRoot, shroudNames)) continue;

                AccumulateBounds(mf.sharedMesh.bounds, mf.transform.localToWorldMatrix, rootWorldToLocal,
                    ref minX, ref maxX, ref minZ, ref maxZ, ref found);
            }

            var skinned = measureRoot.GetComponentsInChildren<SkinnedMeshRenderer>(false);
            for (int i = 0; i < skinned.Length; i++)
            {
                SkinnedMeshRenderer smr = skinned[i];
                if (smr == null || !smr.enabled || smr.sharedMesh == null) continue;
                if (IsExcludedFromBounds(smr.transform, measureRoot, shroudNames)) continue;

                AccumulateBounds(smr.sharedMesh.bounds, smr.transform.localToWorldMatrix, rootWorldToLocal,
                    ref minX, ref maxX, ref minZ, ref maxZ, ref found);
            }

            if (!found) return 1.25f;

            float spanX = maxX - minX;
            float spanZ = maxZ - minZ;
            float diameter = Mathf.Max(spanX, spanZ);
            if (float.IsNaN(diameter) || float.IsInfinity(diameter) || diameter < 0.15f)
                return 1.25f;

            return Mathf.Clamp(diameter, 0.15f, 15f);
        }

        private static bool IsExcludedFromBounds(Transform t, Transform stopAt, HashSet<string> shroudNames)
        {
            Transform cur = t;
            while (cur != null && cur != stopAt)
            {
                string n = cur.name;
                if (shroudNames != null && shroudNames.Contains(n)) return true;
                if (n.StartsWith("Waterfall_FX_", StringComparison.Ordinal)) return true;
                if (n.IndexOf("fairing", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (n.IndexOf("shroud", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                cur = cur.parent;
            }
            return false;
        }

        private static void AccumulateBounds(
            Bounds localBounds,
            Matrix4x4 objToWorld,
            Matrix4x4 rootWorldToLocal,
            ref float minX, ref float maxX,
            ref float minZ, ref float maxZ,
            ref bool found)
        {
            Matrix4x4 toRoot = rootWorldToLocal * objToWorld;
            Vector3 c = localBounds.center;
            Vector3 e = localBounds.extents;

            BoundsCorners[0] = new Vector3(c.x - e.x, c.y - e.y, c.z - e.z);
            BoundsCorners[1] = new Vector3(c.x - e.x, c.y - e.y, c.z + e.z);
            BoundsCorners[2] = new Vector3(c.x - e.x, c.y + e.y, c.z - e.z);
            BoundsCorners[3] = new Vector3(c.x - e.x, c.y + e.y, c.z + e.z);
            BoundsCorners[4] = new Vector3(c.x + e.x, c.y - e.y, c.z - e.z);
            BoundsCorners[5] = new Vector3(c.x + e.x, c.y - e.y, c.z + e.z);
            BoundsCorners[6] = new Vector3(c.x + e.x, c.y + e.y, c.z - e.z);
            BoundsCorners[7] = new Vector3(c.x + e.x, c.y + e.y, c.z + e.z);

            for (int i = 0; i < 8; i++)
            {
                Vector3 p = toRoot.MultiplyPoint3x4(BoundsCorners[i]);
                if (p.x < minX) minX = p.x;
                if (p.x > maxX) maxX = p.x;
                if (p.z < minZ) minZ = p.z;
                if (p.z > maxZ) maxZ = p.z;
            }
            found = true;
        }

        /// <summary>
        /// Wraps original direct children of modelRoot into UEC_Slot_0 (idempotent for Alt-Click / symmetry clones).
        /// </summary>
        public static Transform EnsureSlotZeroWrapped(Transform modelRoot)
        {
            if (modelRoot == null) return null;

            Transform existing = modelRoot.Find(SlotZeroName);
            if (existing != null)
            {
                existing.localScale = Vector3.one;
                return existing;
            }

            // Collect current direct children before creating wrapper
            int childCount = modelRoot.childCount;
            var originals = new Transform[childCount];
            for (int i = 0; i < childCount; i++)
                originals[i] = modelRoot.GetChild(i);

            var slotZeroGo = new GameObject(SlotZeroName);
            Transform slotZero = slotZeroGo.transform;
            slotZero.SetParent(modelRoot, false);
            slotZero.localPosition = Vector3.zero;
            slotZero.localRotation = Quaternion.identity;
            slotZero.localScale = Vector3.one;

            for (int i = 0; i < childCount; i++)
            {
                Transform child = originals[i];
                if (child == null) continue;
                if (child.name.StartsWith(SlotPrefix, StringComparison.Ordinal)) continue;
                child.SetParent(slotZero, false);
            }

            return slotZero;
        }

        /// <summary>
        /// Restores the part back to a pristine single-engine hierarchy (no UEC_Slot_* wrappers left).
        /// </summary>
        public static void UnwrapToSingle(Transform modelRoot)
        {
            if (modelRoot == null) return;

            // Destroy all cloned slots (UEC_Slot_1..N) immediately
            var toDestroy = new List<GameObject>();
            Transform slotZero = null;
            for (int i = 0; i < modelRoot.childCount; i++)
            {
                Transform child = modelRoot.GetChild(i);
                if (child.name == SlotZeroName)
                {
                    slotZero = child;
                }
                else if (child.name.StartsWith(SlotPrefix, StringComparison.Ordinal))
                {
                    toDestroy.Add(child.gameObject);
                }
            }

            for (int i = 0; i < toDestroy.Count; i++)
                UnityEngine.Object.DestroyImmediate(toDestroy[i]);

            if (slotZero != null)
            {
                // Re-enable any colliders that might have been disabled
                var cols = slotZero.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++)
                    cols[i].enabled = true;

                int childCount = slotZero.childCount;
                var children = new Transform[childCount];
                for (int i = 0; i < childCount; i++)
                    children[i] = slotZero.GetChild(i);

                for (int i = 0; i < childCount; i++)
                    children[i].SetParent(modelRoot, false);

                UnityEngine.Object.DestroyImmediate(slotZero.gameObject);
            }
        }

        /// <summary>
        /// Rebuilds the slot hierarchy for N > 1 engines by preserving UEC_Slot_0 and reconciling
        /// UEC_Slot_1..N-1 from the clean partPrefab model hierarchy.
        /// </summary>
        public static Transform[] RebuildSlots(
            Part part,
            Transform modelRoot,
            int targetCount)
        {
            if (modelRoot == null || targetCount <= 1)
                return null;

            Transform slotZero = EnsureSlotZeroWrapped(modelRoot);
            if (slotZero == null) return null;

            // Collect existing cloned slots (UEC_Slot_1..K)
            var existingClones = new Dictionary<int, Transform>();
            var staleClones = new List<GameObject>();

            for (int i = 0; i < modelRoot.childCount; i++)
            {
                Transform child = modelRoot.GetChild(i);
                if (!child.name.StartsWith(SlotPrefix, StringComparison.Ordinal)) continue;
                if (child == slotZero) continue;

                if (int.TryParse(child.name.Substring(SlotPrefix.Length), out int idx)
                    && idx >= 1 && idx < targetCount
                    && !existingClones.ContainsKey(idx))
                {
                    existingClones[idx] = child;
                }
                else
                {
                    staleClones.Add(child.gameObject);
                }
            }

            // DestroyImmediate so KSP FindModelTransforms never captures ghost transforms
            for (int i = 0; i < staleClones.Count; i++)
                UnityEngine.Object.DestroyImmediate(staleClones[i]);

            Transform prefabModel = FindPrefabModelRoot(part);

            var slots = new Transform[targetCount];
            slots[0] = slotZero;

            for (int i = 1; i < targetCount; i++)
            {
                if (existingClones.TryGetValue(i, out Transform reused) && reused != null)
                {
                    reused.localScale = Vector3.one;
                    slots[i] = reused;
                    continue;
                }

                var slotGo = new GameObject(SlotPrefix + i);
                Transform slotTf = slotGo.transform;
                slotTf.SetParent(modelRoot, false);
                slotTf.localPosition = Vector3.zero;
                slotTf.localRotation = Quaternion.identity;
                slotTf.localScale = Vector3.one;

                // Clone pristine geometry from partPrefab's model (never carries runtime FX/Waterfall children!)
                Transform sourceParent = (prefabModel != null && prefabModel.childCount > 0) ? prefabModel : slotZero;
                for (int c = 0; c < sourceParent.childCount; c++)
                {
                    Transform srcChild = sourceParent.GetChild(c);
                    if (srcChild == null) continue;
                    GameObject clone = UnityEngine.Object.Instantiate(srcChild.gameObject, slotTf, false);
                    clone.name = srcChild.name; // Strip "(Clone)" suffix so FindModelTransforms/B9/Waterfall match!
                    clone.transform.localPosition = srcChild.localPosition;
                    clone.transform.localRotation = srcChild.localRotation;
                    clone.transform.localScale = srcChild.localScale;
                }

                // Mirror active/inactive mesh toggles and variant material swaps from slotZero
                SyncSubtreeVisualState(slotZero, slotTf);
                slots[i] = slotTf;
            }

            return slots;
        }

        /// <summary>
        /// Ultra-fast transform-only positioning pass (zero allocations, zero Instantiate/Destroy).
        /// </summary>
        public static void PositionSlots(
            Transform[] slotRoots,
            ClusterSlot[] layoutSlots,
            float autoDiameter,
            float spacingMult,
            float rotationDeg,
            float verticalOffset,
            bool radialYaw,
            Vector2[] outLocalXZ)
        {
            if (slotRoots == null || layoutSlots == null) return;
            int count = Mathf.Min(slotRoots.Length, layoutSlots.Length);
            float scale = autoDiameter * spacingMult;
            float globalRad = rotationDeg * Mathf.Deg2Rad;
            float cosG = Mathf.Cos(globalRad);
            float sinG = Mathf.Sin(globalRad);

            for (int i = 0; i < count; i++)
            {
                Transform tf = slotRoots[i];
                if (tf == null) continue;

                ClusterSlot s = layoutSlots[i];
                float ux = s.X * scale;
                float uz = s.Z * scale;

                // Rotate cluster coordinate around Y axis by global rotationDeg
                float rx = ux * cosG + uz * sinG;
                float rz = -ux * sinG + uz * cosG;

                tf.localPosition = new Vector3(rx, verticalOffset, rz);

                float yaw = radialYaw
                    ? (s.BaseRotationDeg + rotationDeg * s.RotationDir)
                    : rotationDeg;
                tf.localRotation = Quaternion.AngleAxis(yaw, Vector3.up);
                tf.localScale = Vector3.one;

                if (outLocalXZ != null && i < outLocalXZ.Length)
                    outLocalXZ[i] = new Vector2(rx, rz);
            }
        }

        /// <summary>
        /// Mirrors gameObject.activeSelf and sharedMaterials from slotZero onto every clone
        /// (keeps ModulePartVariants and ModuleB9PartSwitch mesh changes synchronized across all clones).
        /// </summary>
        public static void SyncAllClonesFromSlotZero(Transform[] slotRoots)
        {
            if (slotRoots == null || slotRoots.Length <= 1 || slotRoots[0] == null) return;
            Transform src = slotRoots[0];
            for (int i = 1; i < slotRoots.Length; i++)
            {
                if (slotRoots[i] != null)
                    SyncSubtreeVisualState(src, slotRoots[i]);
            }
        }

        public static void SyncSubtreeVisualState(Transform src, Transform dst)
        {
            int count = Mathf.Min(src.childCount, dst.childCount);
            for (int i = 0; i < count; i++)
            {
                Transform sc = src.GetChild(i);
                Transform dc = dst.GetChild(i);
                if (sc == null || dc == null) continue;

                // Skip runtime Waterfall FX objects if present on src
                if (sc.name.StartsWith("Waterfall_FX_", StringComparison.Ordinal)) continue;
                if (sc.name != dc.name) continue;

                if (dc.gameObject.activeSelf != sc.gameObject.activeSelf)
                    dc.gameObject.SetActive(sc.gameObject.activeSelf);

                var sr = sc.GetComponent<Renderer>();
                var dr = dc.GetComponent<Renderer>();
                if (sr != null && dr != null)
                {
                    if (dr.enabled != sr.enabled)
                        dr.enabled = sr.enabled;

                    Material[] sm = sr.sharedMaterials;
                    Material[] dm = dr.sharedMaterials;
                    if (sm != null && dm != null && sm.Length == dm.Length)
                    {
                        bool diff = false;
                        for (int m = 0; m < sm.Length; m++)
                        {
                            if (dm[m] != sm[m]) { diff = true; break; }
                        }
                        if (diff)
                            dr.sharedMaterials = sm;
                    }
                }

                if (sc.childCount > 0 && dc.childCount > 0)
                    SyncSubtreeVisualState(sc, dc);
            }
        }

        /// <summary>
        /// Enables/disables redundant interior colliders for large clusters (N > 8) to eliminate PhysX overhead
        /// while keeping full physical coverage on Slot 0 plus up to 8 evenly spaced perimeter slots.
        /// </summary>
        public static void ApplyColliderOptimization(Transform[] slotRoots, ClusterSlot[] layoutSlots, bool optimizeColliders)
        {
            if (slotRoots == null || slotRoots.Length == 0) return;
            int n = slotRoots.Length;

            if (!optimizeColliders || n <= 8)
            {
                for (int i = 0; i < n; i++)
                    SetSlotCollidersEnabled(slotRoots[i], true);
                return;
            }

            // Pick slot 0 + up to 8 evenly distributed outermost slots
            var keep = new bool[n];
            keep[0] = true;

            // Find outermost group present
            EngineRingGroup outerGrp = EngineRingGroup.Center;
            for (int i = 0; i < n; i++)
            {
                if (layoutSlots[i].Group > outerGrp) outerGrp = layoutSlots[i].Group;
            }

            var outerIndices = new List<int>(n);
            for (int i = 1; i < n; i++)
            {
                if (layoutSlots[i].Group == outerGrp)
                    outerIndices.Add(i);
            }

            if (outerIndices.Count <= 8)
            {
                for (int i = 0; i < outerIndices.Count; i++)
                    keep[outerIndices[i]] = true;
            }
            else
            {
                float step = (float)outerIndices.Count / 8f;
                for (int k = 0; k < 8; k++)
                {
                    int pick = Mathf.Clamp(Mathf.FloorToInt(k * step), 0, outerIndices.Count - 1);
                    keep[outerIndices[pick]] = true;
                }
            }

            for (int i = 0; i < n; i++)
                SetSlotCollidersEnabled(slotRoots[i], keep[i]);
        }

        private static void SetSlotCollidersEnabled(Transform slotRoot, bool enabled)
        {
            if (slotRoot == null) return;
            var cols = slotRoot.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null)
                    cols[i].enabled = enabled;
            }
        }

        /// <summary>
        /// Suppresses or restores stock ModuleJettison shroud transforms across all slots.
        /// </summary>
        public static void SetShroudTransformsActive(Transform root, HashSet<string> shroudNames, bool active)
        {
            if (root == null || shroudNames == null || shroudNames.Count == 0) return;
            SetShroudRecursive(root, shroudNames, active);
        }

        private static void SetShroudRecursive(Transform t, HashSet<string> shroudNames, bool active)
        {
            if (shroudNames.Contains(t.name))
            {
                if (t.gameObject.activeSelf != active)
                    t.gameObject.SetActive(active);
                return;
            }
            for (int i = 0; i < t.childCount; i++)
                SetShroudRecursive(t.GetChild(i), shroudNames, active);
        }

        /// <summary>
        /// Fast recursive transform lookup strictly within one slot's subtree (never crosses into sibling clones).
        /// </summary>
        public static Transform FindChildRecursive(Transform root, string targetName)
        {
            if (root == null || string.IsNullOrEmpty(targetName)) return null;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform c = root.GetChild(i);
                if (c.name == targetName) return c;
                if (c.childCount > 0)
                {
                    Transform found = FindChildRecursive(c, targetName);
                    if (found != null) return found;
                }
            }
            return null;
        }

        public static void FindChildrenRecursive(Transform root, string targetName, List<Transform> results)
        {
            if (root == null || string.IsNullOrEmpty(targetName)) return;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform c = root.GetChild(i);
                if (c.name == targetName) results.Add(c);
                if (c.childCount > 0)
                    FindChildrenRecursive(c, targetName, results);
            }
        }
    }
}
