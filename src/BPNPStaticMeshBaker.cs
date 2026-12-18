using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BestPartIsNoPart
{
    /// <summary>
    /// Flight-only static mesh baker for ModuleBPNPWeld assemblies.
    /// Combines static, readable, triangle-topology MeshRenderers sharing the exact same
    /// (Material, ShadowCastingMode, receiveShadows, layer) into chunked meshes (<= 60,000 verts)
    /// once during Flight OnStartFinished, then calls UploadMeshData(true) to free CPU-side RAM.
    /// Leaves VAB/SPH untouched so Unweld Assembly stays 100% instant and lossless.
    /// 100% compatible with Blackrack's Deferred rendering (cuts both G-Buffer and Shadow Map passes)
    /// and guarantees zero VRAM leaks via explicit Destroy() in BakeHandle.Dispose().
    /// </summary>
    internal static class BPNPStaticMeshBaker
    {
        public const string BakedObjectPrefix = "BPNP_BAKED_";
        private const int MaxVerticesPerChunk = 60000;

        private struct BucketKey : IEquatable<BucketKey>
        {
            public readonly int MaterialId;
            public readonly ShadowCastingMode CastShadows;
            public readonly bool ReceiveShadows;
            public readonly int Layer;
            public readonly Material Material;

            public BucketKey(Material material, ShadowCastingMode castShadows, bool receiveShadows, int layer)
            {
                Material = material;
                MaterialId = material.GetInstanceID();
                CastShadows = castShadows;
                ReceiveShadows = receiveShadows;
                Layer = layer;
            }

            public bool Equals(BucketKey other) =>
                MaterialId == other.MaterialId &&
                CastShadows == other.CastShadows &&
                ReceiveShadows == other.ReceiveShadows &&
                Layer == other.Layer;

            public override bool Equals(object obj) => obj is BucketKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = MaterialId;
                    h = (h * 397) ^ (int)CastShadows;
                    h = (h * 397) ^ (ReceiveShadows ? 1 : 0);
                    h = (h * 397) ^ Layer;
                    return h;
                }
            }
        }

        private struct PendingEntry
        {
            public MeshRenderer SourceRenderer;
            public Mesh Mesh;
            public int SubMeshIndex;
            public Matrix4x4 Matrix;
        }

        internal sealed class BakeHandle
        {
            public readonly List<GameObject> BakedObjects = new List<GameObject>(4);
            public readonly List<Mesh> BakedMeshes = new List<Mesh>(4);
            public readonly List<MeshRenderer> DisabledSources = new List<MeshRenderer>(16);
            public int SourceRendererCount;
            public int BakedDrawCallCount;

            public bool IsBaked => BakedMeshes.Count > 0;

            public void RestoreAndDispose(bool destroyGameObjects)
            {
                for (int i = 0; i < DisabledSources.Count; i++)
                {
                    MeshRenderer mr = DisabledSources[i];
                    if (mr != null) mr.enabled = true;
                }
                DisabledSources.Clear();

                for (int i = 0; i < BakedMeshes.Count; i++)
                {
                    Mesh m = BakedMeshes[i];
                    if (m != null) UnityEngine.Object.Destroy(m);
                }
                BakedMeshes.Clear();

                if (destroyGameObjects)
                {
                    for (int i = 0; i < BakedObjects.Count; i++)
                    {
                        GameObject go = BakedObjects[i];
                        if (go != null) UnityEngine.Object.Destroy(go);
                    }
                }
                BakedObjects.Clear();

                SourceRendererCount = 0;
                BakedDrawCallCount = 0;
            }
        }

        public static BakeHandle BakeWeldedMeshes(Part part, Transform modelRoot)
        {
            if (part == null || modelRoot == null) return null;

            // Collect any renderer names/instances controlled by ModuleColorChanger so dynamic glow/tints are never baked
            HashSet<Renderer> excludedRenderers = null;
            HashSet<string> excludedNames = null;
            bool skipAllForColorChanger = false;
            CollectColorChangerExclusions(part, ref excludedRenderers, ref excludedNames, ref skipAllForColorChanger);
            if (skipAllForColorChanger) return null;

            MeshRenderer[] renderers = modelRoot.GetComponentsInChildren<MeshRenderer>(includeInactive: false);
            if (renderers == null || renderers.Length < 2) return null;

            Matrix4x4 rootWorldToLocal = modelRoot.worldToLocalMatrix;
            var buckets = new Dictionary<BucketKey, List<PendingEntry>>(8);

            for (int i = 0; i < renderers.Length; i++)
            {
                MeshRenderer mr = renderers[i];
                if (mr == null || !mr.enabled) continue;
                GameObject go = mr.gameObject;
                if (!go.activeInHierarchy) continue;
                if (go.name.StartsWith(BakedObjectPrefix, StringComparison.Ordinal)) continue;
                if (excludedRenderers != null && excludedRenderers.Contains(mr)) continue;
                if (excludedNames != null && excludedNames.Contains(go.name)) continue;

                Transform tf = mr.transform;
                if (HasExcludedAncestorOrAnimation(tf, modelRoot)) continue;

                MeshFilter mf = go.GetComponent<MeshFilter>();
                if (mf == null) continue;
                Mesh mesh = mf.sharedMesh;
                if (mesh == null || !mesh.isReadable) continue;
                int vCount = mesh.vertexCount;
                if (vCount <= 0 || vCount > MaxVerticesPerChunk) continue;

                Material[] mats = mr.sharedMaterials;
                int subCount = mesh.subMeshCount;
                if (mats == null || mats.Length == 0 || subCount <= 0) continue;
                // Require clean 1:1 submesh-to-material mapping for multi-submesh renderers
                if (mats.Length != subCount) continue;

                Matrix4x4 relMatrix = rootWorldToLocal * tf.localToWorldMatrix;
                // Skip mirrored (negative-determinant) meshes so triangle winding never flips inside-out
                if (relMatrix.determinant <= 1e-6f) continue;

                bool allSubmeshesValid = true;
                for (int s = 0; s < subCount; s++)
                {
                    if (mats[s] == null || mesh.GetTopology(s) != MeshTopology.Triangles)
                    {
                        allSubmeshesValid = false;
                        break;
                    }
                }
                if (!allSubmeshesValid) continue;

                ShadowCastingMode cast = mr.shadowCastingMode;
                bool receive = mr.receiveShadows;
                int layer = go.layer;

                for (int s = 0; s < subCount; s++)
                {
                    var key = new BucketKey(mats[s], cast, receive, layer);
                    if (!buckets.TryGetValue(key, out List<PendingEntry> list))
                    {
                        list = new List<PendingEntry>(8);
                        buckets[key] = list;
                    }
                    list.Add(new PendingEntry
                    {
                        SourceRenderer = mr,
                        Mesh = mesh,
                        SubMeshIndex = s,
                        Matrix = relMatrix
                    });
                }
            }

            if (buckets.Count == 0) return null;

            // Prune single-instance buckets (baking 1 renderer into 1 mesh saves 0 draw calls).
            // For multi-submesh renderers, if ANY of their submeshes is in an unbaked bucket, drop all of its submeshes
            // so we never disable a renderer that still has an unbaked submesh or duplicate a baked one.
            var unbakedRendererIds = new HashSet<int>();
            bool changed;
            do
            {
                changed = false;
                var toRemoveKeys = new List<BucketKey>();
                foreach (var kv in buckets)
                {
                    if (kv.Value.Count < 2)
                    {
                        toRemoveKeys.Add(kv.Key);
                        for (int i = 0; i < kv.Value.Count; i++)
                            unbakedRendererIds.Add(kv.Value[i].SourceRenderer.GetInstanceID());
                    }
                }
                for (int i = 0; i < toRemoveKeys.Count; i++)
                {
                    buckets.Remove(toRemoveKeys[i]);
                    changed = true;
                }

                if (unbakedRendererIds.Count > 0)
                {
                    foreach (var kv in buckets)
                    {
                        List<PendingEntry> list = kv.Value;
                        for (int i = list.Count - 1; i >= 0; i--)
                        {
                            if (unbakedRendererIds.Contains(list[i].SourceRenderer.GetInstanceID()))
                            {
                                list.RemoveAt(i);
                                changed = true;
                            }
                        }
                    }
                }
            } while (changed);

            if (buckets.Count == 0) return null;

            var handle = new BakeHandle();
            var disabledSet = new HashSet<int>();
            var chunk = new List<CombineInstance>(32);
            var chunkRenderers = new List<MeshRenderer>(32);
            int bakedIndex = 0;

            foreach (var kv in buckets)
            {
                BucketKey key = kv.Key;
                List<PendingEntry> entries = kv.Value;
                if (entries.Count < 2) continue;

                chunk.Clear();
                chunkRenderers.Clear();
                int chunkVerts = 0;

                for (int i = 0; i < entries.Count; i++)
                {
                    PendingEntry entry = entries[i];
                    int vCount = entry.Mesh.vertexCount;
                    if (chunk.Count > 0 && chunkVerts + vCount > MaxVerticesPerChunk)
                    {
                        if (!EmitBakedChunk(modelRoot, key, chunk, bakedIndex, handle))
                        {
                            handle.RestoreAndDispose(destroyGameObjects: true);
                            return null;
                        }
                        bakedIndex++;
                        chunk.Clear();
                        chunkVerts = 0;
                    }

                    chunk.Add(new CombineInstance
                    {
                        mesh = entry.Mesh,
                        subMeshIndex = entry.SubMeshIndex,
                        transform = entry.Matrix
                    });
                    chunkRenderers.Add(entry.SourceRenderer);
                    chunkVerts += vCount;
                }

                if (chunk.Count > 0)
                {
                    if (!EmitBakedChunk(modelRoot, key, chunk, bakedIndex, handle))
                    {
                        handle.RestoreAndDispose(destroyGameObjects: true);
                        return null;
                    }
                    bakedIndex++;
                }

                for (int i = 0; i < chunkRenderers.Count; i++)
                {
                    MeshRenderer sr = chunkRenderers[i];
                    if (sr != null && disabledSet.Add(sr.GetInstanceID()))
                        handle.DisabledSources.Add(sr);
                }
            }

            if (handle.BakedMeshes.Count == 0 || handle.DisabledSources.Count <= handle.BakedMeshes.Count)
            {
                // Safety: only keep bake if it strictly reduces draw-call count
                handle.RestoreAndDispose(destroyGameObjects: true);
                return null;
            }

            for (int i = 0; i < handle.DisabledSources.Count; i++)
                handle.DisabledSources[i].enabled = false;

            handle.SourceRendererCount = handle.DisabledSources.Count;
            handle.BakedDrawCallCount = handle.BakedMeshes.Count;
            return handle;
        }

        private static bool EmitBakedChunk(Transform modelRoot, BucketKey key, List<CombineInstance> chunk, int bakedIndex, BakeHandle handle)
        {
            Mesh combined = null;
            GameObject go = null;
            try
            {
                combined = new Mesh
                {
                    name = BakedObjectPrefix + "Mesh_" + bakedIndex,
                    indexFormat = IndexFormat.UInt16
                };
                combined.CombineMeshes(chunk.ToArray(), mergeSubMeshes: true, useMatrices: true, hasLightmapData: false);
                combined.RecalculateBounds();
                // Free CPU-side mesh memory immediately after uploading to GPU VRAM
                combined.UploadMeshData(markNoLongerReadable: true);

                go = new GameObject(BakedObjectPrefix + bakedIndex)
                {
                    layer = key.Layer
                };
                Transform tf = go.transform;
                tf.SetParent(modelRoot, false);
                tf.localPosition = Vector3.zero;
                tf.localRotation = Quaternion.identity;
                tf.localScale = Vector3.one;

                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = combined;

                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = key.Material;
                mr.shadowCastingMode = key.CastShadows;
                mr.receiveShadows = key.ReceiveShadows;

                handle.BakedMeshes.Add(combined);
                handle.BakedObjects.Add(go);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[BestPartIsNoPart] Static mesh bake chunk failed (falling back to standalone renderers): " + ex.Message);
                if (combined != null) UnityEngine.Object.Destroy(combined);
                if (go != null) UnityEngine.Object.Destroy(go);
                return false;
            }
        }

        private static bool HasExcludedAncestorOrAnimation(Transform tf, Transform modelRoot)
        {
            Transform cur = tf;
            while (cur != null && cur != modelRoot)
            {
                string n = cur.name;
                if (n.StartsWith("Waterfall_FX_", StringComparison.Ordinal)) return true;
                if (cur.GetComponent<Animation>() != null || cur.GetComponent<Animator>() != null) return true;
                cur = cur.parent;
            }
            return false;
        }

        private static void CollectColorChangerExclusions(
            Part part,
            ref HashSet<Renderer> excludedRenderers,
            ref HashSet<string> excludedNames,
            ref bool skipAll)
        {
            var changers = part.GetComponents<ModuleColorChanger>();
            if (changers == null || changers.Length == 0) return;

            SoftInterop.EnsureInitialized();
            for (int i = 0; i < changers.Length; i++)
            {
                ModuleColorChanger cc = changers[i];
                if (cc == null) continue;

                // ModuleColorChanger.Start() runs AFTER PartModule.OnStartFinished(), so `renderers` may be empty yet.
                // Check includedRenderers first; if none specified, skip baking the part to avoid freezing dynamic emissives.
                if (cc.includedRenderers != null && cc.includedRenderers.Count > 0)
                {
                    if (excludedNames == null) excludedNames = new HashSet<string>(StringComparer.Ordinal);
                    for (int k = 0; k < cc.includedRenderers.Count; k++)
                    {
                        if (!string.IsNullOrEmpty(cc.includedRenderers[k]))
                            excludedNames.Add(cc.includedRenderers[k]);
                    }
                }
                else
                {
                    skipAll = true;
                    return;
                }

                if (SoftInterop.ColorChangerRenderers != null &&
                    SoftInterop.ColorChangerRenderers.GetValue(cc) is List<Renderer> rends)
                {
                    if (excludedRenderers == null) excludedRenderers = new HashSet<Renderer>();
                    for (int k = 0; k < rends.Count; k++)
                    {
                        if (rends[k] != null) excludedRenderers.Add(rends[k]);
                    }
                }
            }
        }
    }
}
