using System;
using System.Collections.Generic;
using UnityEngine;

namespace BestPartIsNoPart
{
    /// <summary>
    /// Runtime Dynamic Multi-Select Part Weld PartModule for BestPartIsNoPart.
    /// Consolidates arbitrary connected structural parts, fuel tanks, and batteries into 1 Anchor Part
    /// without restarting KSP or generating static .cfg files:
    ///   - Exact dry mass, wet/dry cost, mass-weighted CoMOffset, and merged PartResources
    ///   - Preserves external child parts (stack + surface) and open external AttachNodes across .craft & Flight
    ///   - Preserves TweakScale, ModulePartVariants, and B9PartSwitch visual state on absorbed parts
    ///   - 100% reversible VAB Unweld restoring every original part, resource, and attachment
    ///   - Zero per-frame CPU cost in Flight (enabled = false, 0.000 ms, 0 B GC)
    /// </summary>
    public sealed class ModuleBPNPWeld : PartModule, IPartMassModifier, IPartCostModifier, IModuleInfo, IBPNPInteropTarget
    {
        public const string SyntheticNodePrefix = "bpnp_weld_";
        private const string GroupId = "BPNP_Weld";
        private const string GroupTitle = "Part Weld";
        private const string SlotPrefix = "BPNP_WELD_";
        private const string WeldDataNodeName = "BPNP_WELD_DATA";

        internal sealed class WeldedPartRecord
        {
            public string PartName;
            public Vector3 LocalPos;
            public Quaternion LocalRot;
            public Vector3 ModelScale = Vector3.one;
            public float DryMass;
            public float FullCost;
            public float TotalMassAtWeld;
            public Vector3 CoMLocal;
            public int ParentWeldIndex = -1; // -1 = Anchor Part, >= 0 = index in _weldedParts
            public string ParentNodeId = string.Empty;
            public string SelfNodeId = string.Empty;
            public ConfigNode VisualDiff;
            public ConfigNode OrigPartSnapshot;
        }

        internal sealed class SyntheticNodeRecord
        {
            public string Id;
            public Vector3 Position;
            public Vector3 Orientation;
            public int Size;
            public float Radius;
            public AttachNodeMethod AttachMethod;
            public bool ResourceXFeed;
            public int OwnerWeldIndex;
            public string OrigNodeId;
        }

        internal sealed class BaseResourceRecord
        {
            public string Name;
            public double Amount;
            public double MaxAmount;
            public bool FlowState;
            public bool IsTweakable;
            public bool HideFlow;
            public bool IsVisible;
            public PartResource.FlowMode FlowMode;
        }

        internal sealed class SurfaceChildBindRecord
        {
            public uint ChildPersistentId;
            public int OwnerWeldIndex;
        }

        #region Persistent Fields

        [KSPField(isPersistant = true)]
        public bool isWelded = false;

        [KSPField(isPersistant = true)]
        public int weldedPartCount = 1;

        [KSPField(isPersistant = true)]
        public float addedDryMass = 0f;

        [KSPField(isPersistant = true)]
        public float addedFullCost = 0f;

        [KSPField(isPersistant = true)]
        public Vector3 weldedCoMOffset = Vector3.zero;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Optimize Colliders",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_Toggle(disabledText = "Off", enabledText = "On", scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public bool optimizeColliders = true;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Bake Meshes (Flight)",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_Toggle(disabledText = "Off", enabledText = "On", scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public bool bakeStaticMeshes = true;

        [KSPField(isPersistant = false, guiActive = false, guiActiveEditor = false, guiName = "Welded Assembly",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        public string weldStatusDisplay = string.Empty;

        [KSPField(isPersistant = false, guiActive = false, guiActiveEditor = false, guiName = "Variants / Scale",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        public string variantLockDisplay = "Locked (Unweld to edit)";

        #endregion

        #region Runtime State

        private struct LockedFieldState
        {
            public BaseField Field;
            public bool OrigEditor;
            public bool OrigFlight;
        }

        private struct LockedEventState
        {
            public BaseEvent Event;
            public bool OrigEditor;
            public bool OrigFlight;
        }

        private readonly List<WeldedPartRecord> _weldedParts = new List<WeldedPartRecord>(8);
        private readonly List<SyntheticNodeRecord> _syntheticNodes = new List<SyntheticNodeRecord>(8);
        private readonly List<BaseResourceRecord> _baseResources = new List<BaseResourceRecord>(4);
        private readonly List<SurfaceChildBindRecord> _extSurfaceBinds = new List<SurfaceChildBindRecord>(8);
        private readonly List<Transform> _slotRoots = new List<Transform>(8);

        private readonly List<LockedFieldState> _lockedFields = new List<LockedFieldState>(6);
        private readonly List<LockedEventState> _lockedEvents = new List<LockedEventState>(4);
        private List<BaseResourceRecord> _preExternalResources;
        private int _externalResourceGuardDepth;
        private bool _pawEventHooked;

        private Vector3 _baseCoMOffset;
        private bool _baseCoMCaptured;
        private bool _started;
        private BPNPStaticMeshBaker.BakeHandle _bakeHandle;

        public bool IsWelded => isWelded && _weldedParts.Count > 0;
        public int WeldedPartCount => weldedPartCount;

        #endregion

        #region Serialization (OnLoad / OnSave)

        public override void OnLoad(ConfigNode node)
        {
            base.OnLoad(node);
            _weldedParts.Clear();
            _syntheticNodes.Clear();
            _baseResources.Clear();
            _extSurfaceBinds.Clear();

            ConfigNode data = node.GetNode(WeldDataNodeName);
            if (data == null)
            {
                isWelded = false;
                weldedPartCount = 1;
                return;
            }

            ConfigNode[] wpNodes = data.GetNodes("WELD_PART");
            for (int i = 0; i < wpNodes.Length; i++)
            {
                ConfigNode wn = wpNodes[i];
                var rec = new WeldedPartRecord
                {
                    PartName = wn.GetValue("partName") ?? string.Empty,
                    LocalPos = wn.HasValue("pos") ? KSPUtil.ParseVector3(wn.GetValue("pos")) : Vector3.zero,
                    LocalRot = wn.HasValue("rot") ? KSPUtil.ParseQuaternion(wn.GetValue("rot")) : Quaternion.identity,
                    ModelScale = wn.HasValue("mScale") ? KSPUtil.ParseVector3(wn.GetValue("mScale")) : Vector3.one,
                    DryMass = ParseFloat(wn, "dryMass", 0f),
                    FullCost = ParseFloat(wn, "fullCost", 0f),
                    TotalMassAtWeld = ParseFloat(wn, "totMass", 0f),
                    CoMLocal = wn.HasValue("com") ? KSPUtil.ParseVector3(wn.GetValue("com")) : Vector3.zero,
                    ParentWeldIndex = ParseInt(wn, "pIdx", -1),
                    ParentNodeId = wn.GetValue("pNode") ?? string.Empty,
                    SelfNodeId = wn.GetValue("sNode") ?? string.Empty,
                    VisualDiff = wn.GetNode("VIS")?.CreateCopy(),
                    OrigPartSnapshot = wn.GetNode("ORIG_PART")?.CreateCopy()
                };
                _weldedParts.Add(rec);
            }

            ConfigNode[] snNodes = data.GetNodes("SYN_NODE");
            for (int i = 0; i < snNodes.Length; i++)
            {
                ConfigNode sn = snNodes[i];
                AttachNodeMethod method = AttachNodeMethod.FIXED_JOINT;
                if (sn.HasValue("method")) Enum.TryParse(sn.GetValue("method"), out method);
                bool xfeed = true;
                if (sn.HasValue("xfeed")) bool.TryParse(sn.GetValue("xfeed"), out xfeed);

                var rec = new SyntheticNodeRecord
                {
                    Id = sn.GetValue("id") ?? string.Empty,
                    Position = sn.HasValue("pos") ? KSPUtil.ParseVector3(sn.GetValue("pos")) : Vector3.zero,
                    Orientation = sn.HasValue("ori") ? KSPUtil.ParseVector3(sn.GetValue("ori")) : Vector3.up,
                    Size = ParseInt(sn, "size", 1),
                    Radius = ParseFloat(sn, "rad", 0.4f),
                    AttachMethod = method,
                    ResourceXFeed = xfeed,
                    OwnerWeldIndex = ParseInt(sn, "owner", 0),
                    OrigNodeId = sn.GetValue("origId") ?? string.Empty
                };
                if (!string.IsNullOrEmpty(rec.Id))
                    _syntheticNodes.Add(rec);
            }

            ConfigNode[] brNodes = data.GetNodes("BASE_RES");
            for (int i = 0; i < brNodes.Length; i++)
            {
                ConfigNode bn = brNodes[i];
                PartResource.FlowMode fm = PartResource.FlowMode.Both;
                if (bn.HasValue("fm")) Enum.TryParse(bn.GetValue("fm"), out fm);
                _baseResources.Add(new BaseResourceRecord
                {
                    Name = bn.GetValue("name") ?? string.Empty,
                    Amount = ParseDouble(bn, "amt", 0.0),
                    MaxAmount = ParseDouble(bn, "max", 0.0),
                    FlowState = ParseBool(bn, "fs", true),
                    IsTweakable = ParseBool(bn, "tw", true),
                    HideFlow = ParseBool(bn, "hf", false),
                    IsVisible = ParseBool(bn, "vis", true),
                    FlowMode = fm
                });
            }

            ConfigNode[] sbNodes = data.GetNodes("EXT_SRF");
            for (int i = 0; i < sbNodes.Length; i++)
            {
                ConfigNode sb = sbNodes[i];
                if (sb.HasValue("cid") && uint.TryParse(sb.GetValue("cid"), out uint cid))
                {
                    _extSurfaceBinds.Add(new SurfaceChildBindRecord
                    {
                        ChildPersistentId = cid,
                        OwnerWeldIndex = ParseInt(sb, "owner", 0)
                    });
                }
            }

            isWelded = _weldedParts.Count > 0;
            weldedPartCount = _weldedParts.Count + 1;

            // Restore synthetic AttachNodes immediately during OnLoad so ProtoPartSnapshot & ShipConstruct link them!
            if (isWelded && part != null)
                EnsureSyntheticAttachNodesPresent();
        }

        public override void OnSave(ConfigNode node)
        {
            base.OnSave(node);
            if (!IsWelded) return;

            ConfigNode data = node.AddNode(WeldDataNodeName);

            for (int i = 0; i < _weldedParts.Count; i++)
            {
                WeldedPartRecord r = _weldedParts[i];
                ConfigNode wn = data.AddNode("WELD_PART");
                wn.AddValue("partName", r.PartName);
                wn.AddValue("pos", KSPUtil.WriteVector(r.LocalPos));
                wn.AddValue("rot", KSPUtil.WriteQuaternion(r.LocalRot));
                wn.AddValue("mScale", KSPUtil.WriteVector(r.ModelScale));
                wn.AddValue("dryMass", r.DryMass);
                wn.AddValue("fullCost", r.FullCost);
                wn.AddValue("totMass", r.TotalMassAtWeld);
                wn.AddValue("com", KSPUtil.WriteVector(r.CoMLocal));
                wn.AddValue("pIdx", r.ParentWeldIndex);
                if (!string.IsNullOrEmpty(r.ParentNodeId)) wn.AddValue("pNode", r.ParentNodeId);
                if (!string.IsNullOrEmpty(r.SelfNodeId)) wn.AddValue("sNode", r.SelfNodeId);
                if (r.VisualDiff != null) wn.AddNode(r.VisualDiff.CreateCopy());
                if (r.OrigPartSnapshot != null) wn.AddNode(r.OrigPartSnapshot.CreateCopy());
            }

            for (int i = 0; i < _syntheticNodes.Count; i++)
            {
                SyntheticNodeRecord sn = _syntheticNodes[i];
                ConfigNode n = data.AddNode("SYN_NODE");
                n.AddValue("id", sn.Id);
                n.AddValue("pos", KSPUtil.WriteVector(sn.Position));
                n.AddValue("ori", KSPUtil.WriteVector(sn.Orientation));
                n.AddValue("size", sn.Size);
                n.AddValue("rad", sn.Radius);
                n.AddValue("method", sn.AttachMethod.ToString());
                n.AddValue("xfeed", sn.ResourceXFeed);
                n.AddValue("owner", sn.OwnerWeldIndex);
                n.AddValue("origId", sn.OrigNodeId);
            }

            for (int i = 0; i < _baseResources.Count; i++)
            {
                BaseResourceRecord br = _baseResources[i];
                ConfigNode bn = data.AddNode("BASE_RES");
                bn.AddValue("name", br.Name);
                bn.AddValue("amt", br.Amount);
                bn.AddValue("max", br.MaxAmount);
                bn.AddValue("fs", br.FlowState);
                bn.AddValue("tw", br.IsTweakable);
                bn.AddValue("hf", br.HideFlow);
                bn.AddValue("vis", br.IsVisible);
                bn.AddValue("fm", br.FlowMode.ToString());
            }

            for (int i = 0; i < _extSurfaceBinds.Count; i++)
            {
                ConfigNode sb = data.AddNode("EXT_SRF");
                sb.AddValue("cid", _extSurfaceBinds[i].ChildPersistentId);
                sb.AddValue("owner", _extSurfaceBinds[i].OwnerWeldIndex);
            }
        }

        #endregion

        #region KSP Lifecycle

        public override void OnStart(StartState state)
        {
            base.OnStart(state);
            // Zero per-frame CPU cost in Flight and Editor!
            enabled = false;

            if (!HighLogic.LoadedSceneIsEditor && !HighLogic.LoadedSceneIsFlight) return;

            SoftInterop.EnsureInitialized();
            CaptureBaseCoM();
            ConfigureUIControls();

            if (!_pawEventHooked)
            {
                GameEvents.onPartActionUIShown.Add(OnPawShown);
                _pawEventHooked = true;
            }

            if (IsWelded)
            {
                EnsureSyntheticAttachNodesPresent();
                RebuildWeldedGeometry(recalculateDragCubes: false);
                part.CoMOffset = weldedCoMOffset;
                ApplyWeldedVariantLock(true);
            }

            UpdatePawVisibility(refreshWindow: false);
            _started = true;
        }

        public override void OnStartFinished(StartState state)
        {
            base.OnStartFinished(state);
            enabled = false;
            if (!HighLogic.LoadedSceneIsEditor && !HighLogic.LoadedSceneIsFlight) return;

            if (IsWelded)
            {
                // Re-apply TweakScale compensation and variant lock after B9PartSwitch/TweakScale finish OnStart
                RepositionWeldedSlots();
                ReapplyAllWeldedVisualDiffs();
                part.CoMOffset = weldedCoMOffset;
                ApplyWeldedVariantLock(true);

                // Phase 1: Flight-only static mesh baking (1-shot, zero VAB complexity, 100% Deferred-compatible)
                if (HighLogic.LoadedSceneIsFlight && bakeStaticMeshes && weldedPartCount >= 3)
                    TryBakeStaticMeshesInFlight();

                BPNPTransformUtils.RefreshPartHighlighters(part);
                if (HighLogic.LoadedSceneIsEditor)
                    ClusterAdapterState.NotifyTweakScaleMassCost(part);
            }

            UpdatePawVisibility(refreshWindow: false);
        }

        private void OnDestroy()
        {
            if (_bakeHandle != null)
            {
                _bakeHandle.RestoreAndDispose(destroyGameObjects: false);
                _bakeHandle = null;
            }
            if (_pawEventHooked)
            {
                GameEvents.onPartActionUIShown.Remove(OnPawShown);
                _pawEventHooked = false;
            }
        }

        public override void OnWasCopied(PartModule copyPartModule, bool asSymCounterpart)
        {
            base.OnWasCopied(copyPartModule, asSymCounterpart);
            if (copyPartModule is ModuleBPNPWeld copy)
            {
                copy._baseCoMOffset = _baseCoMOffset;
                copy._baseCoMCaptured = _baseCoMCaptured;
                copy.bakeStaticMeshes = bakeStaticMeshes;
                copy._weldedParts.Clear();
                for (int i = 0; i < _weldedParts.Count; i++)
                {
                    WeldedPartRecord r = _weldedParts[i];
                    copy._weldedParts.Add(new WeldedPartRecord
                    {
                        PartName = r.PartName,
                        LocalPos = r.LocalPos,
                        LocalRot = r.LocalRot,
                        ModelScale = r.ModelScale,
                        DryMass = r.DryMass,
                        FullCost = r.FullCost,
                        TotalMassAtWeld = r.TotalMassAtWeld,
                        CoMLocal = r.CoMLocal,
                        ParentWeldIndex = r.ParentWeldIndex,
                        ParentNodeId = r.ParentNodeId,
                        SelfNodeId = r.SelfNodeId,
                        VisualDiff = r.VisualDiff?.CreateCopy(),
                        OrigPartSnapshot = r.OrigPartSnapshot?.CreateCopy()
                    });
                }
                copy._syntheticNodes.Clear();
                for (int i = 0; i < _syntheticNodes.Count; i++)
                {
                    SyntheticNodeRecord s = _syntheticNodes[i];
                    copy._syntheticNodes.Add(new SyntheticNodeRecord
                    {
                        Id = s.Id,
                        Position = s.Position,
                        Orientation = s.Orientation,
                        Size = s.Size,
                        Radius = s.Radius,
                        AttachMethod = s.AttachMethod,
                        ResourceXFeed = s.ResourceXFeed,
                        OwnerWeldIndex = s.OwnerWeldIndex,
                        OrigNodeId = s.OrigNodeId
                    });
                }
                copy._baseResources.Clear();
                copy._baseResources.AddRange(_baseResources);
                copy._extSurfaceBinds.Clear();
            }
        }

        #endregion

        #region IPartMassModifier, IPartCostModifier, IModuleInfo, IBPNPInteropTarget

        public float GetModuleMass(float defaultMass, ModifierStagingSituation sit) => isWelded ? addedDryMass : 0f;
        public ModifierChangeWhen GetModuleMassChangeWhen() => ModifierChangeWhen.CONSTANTLY;

        public float GetModuleCost(float defaultCost, ModifierStagingSituation sit) => isWelded ? addedFullCost : 0f;
        public ModifierChangeWhen GetModuleCostChangeWhen() => ModifierChangeWhen.CONSTANTLY;

        public string GetModuleTitle() => "Part Weld";
        public override string GetInfo() => string.Empty; // Hidden in part catalog tooltip to avoid clutter
        public Callback<Rect> GetDrawModulePanelCallback() => null;
        public string GetPrimaryField() => string.Empty;

        public void OnBeforeExternalModuleChange()
        {
            if (!IsWelded || part == null || part.Resources == null) return;
            // Snapshot exact merged PartResources BEFORE B9PartSwitch.UpdateOnStart or TweakScale
            // can reset Anchor tank capacity back to a single tank on .craft load / Flight launch!
            if (_externalResourceGuardDepth == 0)
            {
                _preExternalResources = new List<BaseResourceRecord>(part.Resources.Count);
                for (int i = 0; i < part.Resources.Count; i++)
                {
                    PartResource pr = part.Resources[i];
                    if (pr == null) continue;
                    _preExternalResources.Add(new BaseResourceRecord
                    {
                        Name = pr.resourceName,
                        Amount = pr.amount,
                        MaxAmount = pr.maxAmount,
                        FlowState = pr.flowState,
                        IsTweakable = pr.isTweakable,
                        HideFlow = pr.hideFlow,
                        IsVisible = pr.isVisible,
                        FlowMode = pr.flowMode
                    });
                }
            }
            _externalResourceGuardDepth++;
        }

        private void RestoreProtectedWeldedResources()
        {
            if (_externalResourceGuardDepth > 0) _externalResourceGuardDepth--;
            if (_externalResourceGuardDepth > 0) return;
            if (!IsWelded || _preExternalResources == null || part == null || part.Resources == null)
            {
                _preExternalResources = null;
                return;
            }

            for (int i = 0; i < _preExternalResources.Count; i++)
            {
                BaseResourceRecord saved = _preExternalResources[i];
                PartResource existing = part.Resources[saved.Name];
                if (existing != null)
                {
                    existing.maxAmount = saved.MaxAmount;
                    existing.amount = Math.Min(saved.MaxAmount, saved.Amount);
                }
                else
                {
                    part.Resources.Add(saved.Name, saved.Amount, saved.MaxAmount,
                        saved.FlowState, saved.IsTweakable, saved.HideFlow, saved.IsVisible, saved.FlowMode);
                }
            }
            _preExternalResources = null;
        }

        public void OnAfterTweakScaleChanged()
        {
            RestoreProtectedWeldedResources();
            if (!_started || !IsWelded) return;
            bool wasBaked = _bakeHandle != null && _bakeHandle.IsBaked;
            if (wasBaked) ClearBakedMeshes();
            RepositionWeldedSlots();
            if (wasBaked && HighLogic.LoadedSceneIsFlight && bakeStaticMeshes && weldedPartCount >= 3)
            {
                TryBakeStaticMeshesInFlight();
                BPNPTransformUtils.RefreshPartHighlighters(part);
            }
        }

        public void OnAfterB9SubtypeChanged()
        {
            RestoreProtectedWeldedResources();
            if (!IsWelded) return;
            bool wasBaked = _bakeHandle != null && _bakeHandle.IsBaked;
            if (wasBaked) ClearBakedMeshes();
            if (_started) ReapplyAllWeldedVisualDiffs();
            ApplyWeldedVariantLock(true);
            if (wasBaked && HighLogic.LoadedSceneIsFlight && bakeStaticMeshes && weldedPartCount >= 3)
            {
                TryBakeStaticMeshesInFlight();
                BPNPTransformUtils.RefreshPartHighlighters(part);
            }
        }

        public void OnAfterPartVariantRefreshed()
        {
            if (!_started || !IsWelded) return;
            bool wasBaked = _bakeHandle != null && _bakeHandle.IsBaked;
            if (wasBaked) ClearBakedMeshes();
            ReapplyAllWeldedVisualDiffs();
            if (wasBaked && HighLogic.LoadedSceneIsFlight && bakeStaticMeshes && weldedPartCount >= 3)
            {
                TryBakeStaticMeshesInFlight();
                BPNPTransformUtils.RefreshPartHighlighters(part);
            }
        }

        private void TryBakeStaticMeshesInFlight()
        {
            if (!HighLogic.LoadedSceneIsFlight || part == null || !IsWelded) return;
            ClearBakedMeshes();
            Transform modelRoot = ClusterGeometryBuilder.FindModelRoot(part);
            if (modelRoot == null) return;
            _bakeHandle = BPNPStaticMeshBaker.BakeWeldedMeshes(part, modelRoot);
        }

        private void ClearBakedMeshes()
        {
            if (_bakeHandle != null)
            {
                _bakeHandle.RestoreAndDispose(destroyGameObjects: true);
                _bakeHandle = null;
            }
        }

        public void OnAfterWaterfallInitialized() { }

        private void ReapplyAllWeldedVisualDiffs()
        {
            int count = Mathf.Min(_slotRoots.Count, _weldedParts.Count);
            for (int i = 0; i < count; i++)
            {
                Transform tf = _slotRoots[i];
                WeldedPartRecord rec = _weldedParts[i];
                if (tf == null || rec.VisualDiff == null) continue;
                AvailablePart ap = PartLoader.getPartInfoByName(rec.PartName);
                BPNPTransformUtils.ApplyVisualDiff(part, ap, tf, rec.VisualDiff);
            }
        }

        #endregion

        #region PAW Unweld Event

        [KSPEvent(guiActive = false, guiActiveEditor = false, guiName = "Unweld Assembly",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        public void UnweldEvent()
        {
            if (!HighLogic.LoadedSceneIsEditor || EditorLogic.fetch == null || EditorLogic.fetch.ship == null) return;
            if (!IsWelded) return;

            EditorLogic.fetch.SetBackup();

            // Unweld self + any symmetry counterparts that are also welded
            var targets = new List<ModuleBPNPWeld> { this };
            if (part.symmetryCounterparts != null)
            {
                for (int i = 0; i < part.symmetryCounterparts.Count; i++)
                {
                    Part cp = part.symmetryCounterparts[i];
                    if (cp == null || cp == part) continue;
                    var w = cp.FindModuleImplementing<ModuleBPNPWeld>();
                    if (w != null && w.IsWelded && !targets.Contains(w))
                        targets.Add(w);
                }
            }

            int restoredTotal = 0;
            for (int i = 0; i < targets.Count; i++)
                restoredTotal += targets[i].ExecuteUnweld(EditorLogic.fetch.ship);

            GameEvents.onEditorShipModified.Fire(EditorLogic.fetch.ship);
            ScreenMessages.PostScreenMessage($"[BPNP] Unwelded {restoredTotal} part{(restoredTotal == 1 ? "" : "s")}.", 3f, ScreenMessageStyle.UPPER_CENTER);
        }

        #endregion

        #region Core Weld & Unweld Execution (Called by BPNPWeldEditorAddon & UnweldEvent)

        /// <summary>
        /// Welds a validated BFS-ordered list of absorbed parts into this Anchor Part.
        /// Caller must ensure Anchor is NOT in absorbedParts, all parts are eligible, and they form
        /// a single connected subtree rooted at this.part.
        /// </summary>
        internal bool ExecuteWeld(List<Part> absorbedBfs, ShipConstruct ship, out string error)
        {
            error = null;
            if (part == null || absorbedBfs == null || absorbedBfs.Count == 0 || ship == null)
            {
                error = "No parts to weld.";
                return false;
            }
            if (IsWelded)
            {
                error = "Anchor is already welded (Unweld first).";
                return false;
            }

            CaptureBaseCoM();

            var absorbedSet = new HashSet<Part>(absorbedBfs);
            var indexMap = new Dictionary<Part, int>(absorbedBfs.Count);
            for (int i = 0; i < absorbedBfs.Count; i++)
                indexMap[absorbedBfs[i]] = i;

            // 1. Snapshot Anchor's base resources before merging
            _baseResources.Clear();
            if (part.Resources != null)
            {
                for (int r = 0; r < part.Resources.Count; r++)
                {
                    PartResource pr = part.Resources[r];
                    _baseResources.Add(new BaseResourceRecord
                    {
                        Name = pr.resourceName,
                        Amount = pr.amount,
                        MaxAmount = pr.maxAmount,
                        FlowState = pr.flowState,
                        IsTweakable = pr.isTweakable,
                        HideFlow = pr.hideFlow,
                        IsVisible = pr.isVisible,
                        FlowMode = pr.flowMode
                    });
                }
            }

            // 2. Capture all absorbed part specs, mass, cost, CoM, visual diffs, and ORIG_PART snapshots
            _weldedParts.Clear();
            _syntheticNodes.Clear();
            _extSurfaceBinds.Clear();

            Quaternion invAnchorRot = Quaternion.Inverse(part.transform.rotation);
            float anchorDryMass = GetPartDryMass(part);
            float anchorTotalMass = anchorDryMass + part.GetResourceMass();
            double totalMassSum = anchorTotalMass;
            Vector3 weightedCoMSum = _baseCoMOffset * anchorTotalMass;

            float sumAddedDry = 0f;
            float sumAddedCost = 0f;

            // Track external child reparenting work so we mutate hierarchy cleanly after snapshots!
            var externalStackReparents = new List<Tuple<Part, AttachNode, AttachNode>>(); // (child, newSynNodeOnAnchor, childOppNode)
            var externalSurfaceReparents = new List<Tuple<Part, int>>(); // (child, ownerWeldIdx)

            for (int i = 0; i < absorbedBfs.Count; i++)
            {
                Part p = absorbedBfs[i];
                Vector3 localPos = part.transform.InverseTransformPoint(p.transform.position);
                Quaternion localRot = invAnchorRot * p.transform.rotation;
                Transform pModel = ClusterGeometryBuilder.FindModelRoot(p);
                Vector3 pModelScale = BPNPTransformUtils.GetSafeModelScale(pModel);

                float pDry = GetPartDryMass(p);
                float pFullCost = GetPartFullCost(p);
                float pTotMass = pDry + p.GetResourceMass();
                Vector3 pCoMLocal = part.transform.InverseTransformPoint(p.transform.TransformPoint(p.CoMOffset));

                int parentWeldIdx = -1;
                if (p.parent != null && p.parent != part && indexMap.TryGetValue(p.parent, out int pIdx))
                    parentWeldIdx = pIdx;

                string pNodeId = string.Empty;
                string sNodeId = string.Empty;
                if (p.attachMode == AttachModes.STACK && p.parent != null)
                {
                    AttachNode pn = p.parent.FindAttachNodeByPart(p);
                    AttachNode sn = p.FindAttachNodeByPart(p.parent);
                    if (pn != null) pNodeId = pn.id;
                    if (sn != null) sNodeId = sn.id;
                }

                var visNode = new ConfigNode("VIS");
                BPNPTransformUtils.CaptureVisualDiff(p, visNode);

                ConfigNode origSnap = BPNPTransformUtils.CapturePartSnapshot(p, "ORIG_PART");

                _weldedParts.Add(new WeldedPartRecord
                {
                    PartName = p.partInfo.name,
                    LocalPos = localPos,
                    LocalRot = localRot,
                    ModelScale = pModelScale,
                    DryMass = pDry,
                    FullCost = pFullCost,
                    TotalMassAtWeld = pTotMass,
                    CoMLocal = pCoMLocal,
                    ParentWeldIndex = parentWeldIdx,
                    ParentNodeId = pNodeId,
                    SelfNodeId = sNodeId,
                    VisualDiff = visNode,
                    OrigPartSnapshot = origSnap
                });

                sumAddedDry += pDry;
                sumAddedCost += pFullCost;
                totalMassSum += pTotMass;
                weightedCoMSum += pCoMLocal * pTotMass;

                // 3. Collect external stack & open stack AttachNodes on p
                for (int n = 0; n < p.attachNodes.Count; n++)
                {
                    AttachNode an = p.attachNodes[n];
                    if (an == null || an.nodeType == AttachNode.NodeType.Surface) continue;

                    // Skip internal nodes connected to anchor or another absorbed part
                    if (an.attachedPart != null && (an.attachedPart == part || absorbedSet.Contains(an.attachedPart)))
                        continue;

                    string synId = SyntheticNodePrefix + i + "_" + an.id;
                    Vector3 synPos = part.transform.InverseTransformPoint(p.transform.TransformPoint(an.position));
                    Vector3 synOri = part.transform.InverseTransformDirection(p.transform.TransformDirection(an.orientation)).normalized;

                    var synRec = new SyntheticNodeRecord
                    {
                        Id = synId,
                        Position = synPos,
                        Orientation = synOri,
                        Size = an.size,
                        Radius = an.radius,
                        AttachMethod = an.attachMethod,
                        ResourceXFeed = an.ResourceXFeed,
                        OwnerWeldIndex = i,
                        OrigNodeId = an.id
                    };
                    _syntheticNodes.Add(synRec);

                    AttachNode synNode = CreateOrUpdateSyntheticAttachNode(synRec);

                    // If an external child is stack-attached to this node, queue reparenting to Anchor!
                    if (an.attachedPart != null && an.attachedPart.parent == p)
                    {
                        Part extChild = an.attachedPart;
                        AttachNode opp = an.FindOpposingNode();
                        externalStackReparents.Add(new Tuple<Part, AttachNode, AttachNode>(extChild, synNode, opp));
                    }
                }

                // 4. Collect external surface-attached children on p
                if (p.children != null)
                {
                    for (int c = 0; c < p.children.Count; c++)
                    {
                        Part child = p.children[c];
                        if (child == null || absorbedSet.Contains(child)) continue;
                        if (child.attachMode == AttachModes.SRF_ATTACH)
                            externalSurfaceReparents.Add(new Tuple<Part, int>(child, i));
                    }
                }

                // 5. Merge resources from p into Anchor
                if (p.Resources != null)
                {
                    for (int r = 0; r < p.Resources.Count; r++)
                    {
                        PartResource pr = p.Resources[r];
                        if (pr == null) continue;
                        PartResource existing = part.Resources[pr.resourceName];
                        if (existing != null)
                        {
                            existing.maxAmount += pr.maxAmount;
                            existing.amount += pr.amount;
                        }
                        else
                        {
                            part.Resources.Add(pr.resourceName, pr.amount, pr.maxAmount,
                                pr.flowState, pr.isTweakable, pr.hideFlow, pr.isVisible, pr.flowMode);
                        }
                    }
                }
            }

            // 6. Execute external child reparenting BEFORE destroying absorbed parts!
            for (int k = 0; k < externalStackReparents.Count; k++)
            {
                Part child = externalStackReparents[k].Item1;
                AttachNode synNode = externalStackReparents[k].Item2;
                AttachNode oppNode = externalStackReparents[k].Item3;
                if (child == null) continue;

                Part oldParent = child.parent;
                if (oldParent != null)
                {
                    AttachNode oldPn = oldParent.FindAttachNodeByPart(child);
                    if (oldPn != null) oldPn.attachedPart = null;
                    oldParent.removeChild(child);
                }

                child.transform.SetParent(part.transform, true);
                child.parent = part;
                part.addChild(child);
                synNode.attachedPart = child;
                if (oppNode != null) oppNode.attachedPart = part;
                child.attPos = Vector3.zero;
                child.attPos0 = child.transform.localPosition;
                child.attRotation = Quaternion.identity;
                child.attRotation0 = child.transform.localRotation;
                if (EditorLogic.RootPart != null) child.UpdateOrgPosAndRot(EditorLogic.RootPart);
            }

            for (int k = 0; k < externalSurfaceReparents.Count; k++)
            {
                Part child = externalSurfaceReparents[k].Item1;
                int ownerIdx = externalSurfaceReparents[k].Item2;
                if (child == null) continue;

                Part oldParent = child.parent;
                if (oldParent != null) oldParent.removeChild(child);

                child.transform.SetParent(part.transform, true);
                child.parent = part;
                part.addChild(child);
                if (child.srfAttachNode != null)
                    child.srfAttachNode.attachedPart = part;
                child.attPos = Vector3.zero;
                child.attPos0 = child.transform.localPosition;
                child.attRotation = Quaternion.identity;
                child.attRotation0 = child.transform.localRotation;
                if (EditorLogic.RootPart != null) child.UpdateOrgPosAndRot(EditorLogic.RootPart);

                _extSurfaceBinds.Add(new SurfaceChildBindRecord
                {
                    ChildPersistentId = child.persistentId,
                    OwnerWeldIndex = ownerIdx
                });
            }

            // 7. Destroy absorbed parts in reverse BFS order (leaves first so hierarchy stays spotless)
            for (int i = absorbedBfs.Count - 1; i >= 0; i--)
                BPNPTransformUtils.RemoveDetachedLeafPart(absorbedBfs[i], ship);

            // 8. Finalize Anchor state, mass, cost, mass-weighted CoM, geometry, colliders, and DragCubes
            isWelded = true;
            weldedPartCount = _weldedParts.Count + 1;
            addedDryMass = sumAddedDry;
            addedFullCost = sumAddedCost;
            weldedCoMOffset = totalMassSum > 1e-6 ? (weightedCoMSum / (float)totalMassSum) : _baseCoMOffset;
            part.CoMOffset = weldedCoMOffset;

            RebuildWeldedGeometry(recalculateDragCubes: true);
            ApplyWeldedVariantLock(true);

            if (HighLogic.LoadedSceneIsEditor)
                ClusterAdapterState.NotifyTweakScaleMassCost(part);

            UpdatePawVisibility(refreshWindow: true);
            return true;
        }

        internal int ExecuteUnweld(ShipConstruct ship)
        {
            if (!IsWelded || part == null || ship == null) return 0;

            // Snapshot any external children currently attached to our synthetic stack nodes OR tracked surface binds
            var stackRebinds = new List<Tuple<Part, int, string, AttachNode>>(); // (child, ownerIdx, origNodeId, childOppNode)
            for (int i = 0; i < _syntheticNodes.Count; i++)
            {
                SyntheticNodeRecord sn = _syntheticNodes[i];
                AttachNode an = part.FindAttachNode(sn.Id);
                if (an != null && an.attachedPart != null && an.attachedPart.parent == part)
                {
                    Part extChild = an.attachedPart;
                    AttachNode opp = an.FindOpposingNode();
                    stackRebinds.Add(new Tuple<Part, int, string, AttachNode>(extChild, sn.OwnerWeldIndex, sn.OrigNodeId, opp));
                }
            }

            var surfBindLookup = new Dictionary<uint, int>(_extSurfaceBinds.Count);
            for (int i = 0; i < _extSurfaceBinds.Count; i++)
                surfBindLookup[_extSurfaceBinds[i].ChildPersistentId] = _extSurfaceBinds[i].OwnerWeldIndex;

            var surfRebinds = new List<Tuple<Part, int>>();
            if (part.children != null)
            {
                for (int c = 0; c < part.children.Count; c++)
                {
                    Part child = part.children[c];
                    if (child == null || child.attachMode != AttachModes.SRF_ATTACH) continue;
                    if (surfBindLookup.TryGetValue(child.persistentId, out int ownerIdx))
                        surfRebinds.Add(new Tuple<Part, int>(child, ownerIdx));
                }
            }

            // Copy weld records before clearing
            var records = new List<WeldedPartRecord>(_weldedParts);
            var baseResCopy = new List<BaseResourceRecord>(_baseResources);
            var synNodeIds = new List<string>(_syntheticNodes.Count);
            for (int i = 0; i < _syntheticNodes.Count; i++) synNodeIds.Add(_syntheticNodes[i].Id);

            // Clear welded meshes & synthetic nodes on Anchor
            ClearWeldedGeometry();
            for (int i = 0; i < synNodeIds.Count; i++)
            {
                AttachNode an = part.FindAttachNode(synNodeIds[i]);
                if (an != null)
                {
                    if (an.icon != null) UnityEngine.Object.Destroy(an.icon);
                    part.attachNodes.Remove(an);
                }
            }

            // Restore Anchor's pre-weld resources cleanly
            RestoreAnchorBaseResources(baseResCopy);

            _weldedParts.Clear();
            _syntheticNodes.Clear();
            _baseResources.Clear();
            _extSurfaceBinds.Clear();
            isWelded = false;
            weldedPartCount = 1;
            addedDryMass = 0f;
            addedFullCost = 0f;
            weldedCoMOffset = _baseCoMOffset;
            part.CoMOffset = _baseCoMOffset;

            // Respawn absorbed parts in BFS order (parents always exist before children!)
            var spawned = new Part[records.Count];
            int restoredCount = 0;

            for (int i = 0; i < records.Count; i++)
            {
                WeldedPartRecord rec = records[i];
                if (rec.OrigPartSnapshot == null) continue;

                Part targetParent = (rec.ParentWeldIndex >= 0 && rec.ParentWeldIndex < i && spawned[rec.ParentWeldIndex] != null)
                    ? spawned[rec.ParentWeldIndex]
                    : part;

                Vector3 worldPos = part.transform.TransformPoint(rec.LocalPos);
                Quaternion worldRot = part.transform.rotation * rec.LocalRot;
                Part sp = BPNPTransformUtils.SpawnPartFromSnapshot(rec.OrigPartSnapshot, worldPos, worldRot, targetParent, ship);
                if (sp == null) continue;

                // Restore stack AttachNode link between targetParent and sp
                if (sp.attachMode == AttachModes.STACK && targetParent != null &&
                    !string.IsNullOrEmpty(rec.ParentNodeId) && !string.IsNullOrEmpty(rec.SelfNodeId))
                {
                    AttachNode pn = targetParent.FindAttachNode(rec.ParentNodeId);
                    AttachNode sn = sp.FindAttachNode(rec.SelfNodeId);
                    if (pn != null && sn != null)
                    {
                        pn.attachedPart = sp;
                        sn.attachedPart = targetParent;
                    }
                }

                spawned[i] = sp;
                restoredCount++;
            }

            // Re-attach external stack children back onto their original spawned parts!
            for (int k = 0; k < stackRebinds.Count; k++)
            {
                Part extChild = stackRebinds[k].Item1;
                int ownerIdx = stackRebinds[k].Item2;
                string origNodeId = stackRebinds[k].Item3;
                AttachNode oppNode = stackRebinds[k].Item4;
                if (extChild == null || ownerIdx < 0 || ownerIdx >= spawned.Length || spawned[ownerIdx] == null) continue;

                Part newOwner = spawned[ownerIdx];
                part.removeChild(extChild);
                extChild.transform.SetParent(newOwner.transform, true);
                extChild.parent = newOwner;
                newOwner.addChild(extChild);

                AttachNode origNode = newOwner.FindAttachNode(origNodeId);
                if (origNode != null) origNode.attachedPart = extChild;
                if (oppNode != null) oppNode.attachedPart = newOwner;

                extChild.attPos = Vector3.zero;
                extChild.attPos0 = extChild.transform.localPosition;
                extChild.attRotation = Quaternion.identity;
                extChild.attRotation0 = extChild.transform.localRotation;
                if (EditorLogic.RootPart != null) extChild.UpdateOrgPosAndRot(EditorLogic.RootPart);
            }

            // Re-attach external surface children back onto their original spawned parts!
            for (int k = 0; k < surfRebinds.Count; k++)
            {
                Part extChild = surfRebinds[k].Item1;
                int ownerIdx = surfRebinds[k].Item2;
                if (extChild == null || ownerIdx < 0 || ownerIdx >= spawned.Length || spawned[ownerIdx] == null) continue;

                Part newOwner = spawned[ownerIdx];
                part.removeChild(extChild);
                extChild.transform.SetParent(newOwner.transform, true);
                extChild.parent = newOwner;
                newOwner.addChild(extChild);
                if (extChild.srfAttachNode != null) extChild.srfAttachNode.attachedPart = newOwner;

                extChild.attPos = Vector3.zero;
                extChild.attPos0 = extChild.transform.localPosition;
                extChild.attRotation = Quaternion.identity;
                extChild.attRotation0 = extChild.transform.localRotation;
                if (EditorLogic.RootPart != null) extChild.UpdateOrgPosAndRot(EditorLogic.RootPart);
            }

            if (part.DragCubes != null)
                part.DragCubes.ForceUpdate(true, true, false);

            ApplyWeldedVariantLock(false);
            BPNPTransformUtils.RefreshPartHighlighters(part);

            if (HighLogic.LoadedSceneIsEditor)
                ClusterAdapterState.NotifyTweakScaleMassCost(part);

            UpdatePawVisibility(refreshWindow: true);
            return restoredCount;
        }

        #endregion

        #region Geometry, Synthetic Nodes & Resource Helpers

        private void CaptureBaseCoM()
        {
            if (_baseCoMCaptured || part == null) return;
            Part prefab = part.partInfo != null ? part.partInfo.partPrefab : null;
            _baseCoMOffset = prefab != null ? prefab.CoMOffset : part.CoMOffset;
            _baseCoMCaptured = true;
        }

        private void EnsureSyntheticAttachNodesPresent()
        {
            for (int i = 0; i < _syntheticNodes.Count; i++)
                CreateOrUpdateSyntheticAttachNode(_syntheticNodes[i]);
        }

        private AttachNode CreateOrUpdateSyntheticAttachNode(SyntheticNodeRecord rec)
        {
            AttachNode existing = part.FindAttachNode(rec.Id);
            if (existing == null)
            {
                existing = new AttachNode
                {
                    id = rec.Id,
                    owner = part,
                    nodeType = AttachNode.NodeType.Stack
                };
                part.attachNodes.Add(existing);
            }

            existing.position = rec.Position;
            existing.originalPosition = rec.Position;
            existing.orientation = rec.Orientation;
            existing.originalOrientation = rec.Orientation;
            existing.size = rec.Size;
            existing.radius = rec.Radius;
            existing.attachMethod = rec.AttachMethod;
            existing.ResourceXFeed = rec.ResourceXFeed;
            existing.owner = part;
            return existing;
        }

        private void RebuildWeldedGeometry(bool recalculateDragCubes)
        {
            ClearWeldedGeometry();
            if (!IsWelded) return;

            Transform modelRoot = ClusterGeometryBuilder.FindModelRoot(part);
            if (modelRoot == null) return;

            for (int i = 0; i < _weldedParts.Count; i++)
            {
                WeldedPartRecord rec = _weldedParts[i];
                AvailablePart ap = PartLoader.getPartInfoByName(rec.PartName);
                if (ap == null) continue;

                Transform slotTf = BPNPTransformUtils.CloneForeignPartPrefab(ap, modelRoot, SlotPrefix + i);
                if (slotTf == null) continue;

                if (rec.VisualDiff != null)
                    BPNPTransformUtils.ApplyVisualDiff(part, ap, slotTf, rec.VisualDiff);

                _slotRoots.Add(slotTf);
            }

            RepositionWeldedSlots();
            ApplyWeldColliderLod();

            if (recalculateDragCubes && part.DragCubes != null)
                part.DragCubes.ForceUpdate(true, true, false);

            BPNPTransformUtils.RefreshPartHighlighters(part);
        }

        private void RepositionWeldedSlots()
        {
            if (_slotRoots.Count == 0 || part == null) return;
            Transform modelRoot = ClusterGeometryBuilder.FindModelRoot(part);
            if (modelRoot == null) return;

            int count = Mathf.Min(_slotRoots.Count, _weldedParts.Count);
            for (int i = 0; i < count; i++)
            {
                Transform tf = _slotRoots[i];
                if (tf == null) continue;
                WeldedPartRecord rec = _weldedParts[i];

                tf.localPosition = BPNPTransformUtils.PartLocalToModelLocalPos(part.transform, modelRoot, rec.LocalPos);
                tf.localRotation = BPNPTransformUtils.PartLocalToModelLocalRot(modelRoot, rec.LocalRot);
                tf.localScale = BPNPTransformUtils.CompensateScale(rec.ModelScale, modelRoot);
            }
        }

        private void ClearWeldedGeometry()
        {
            _slotRoots.Clear();
            Transform modelRoot = ClusterGeometryBuilder.FindModelRoot(part);
            if (modelRoot == null) return;

            var toDestroy = new List<GameObject>();
            for (int i = 0; i < modelRoot.childCount; i++)
            {
                Transform c = modelRoot.GetChild(i);
                if (c != null && c.name.StartsWith(SlotPrefix, StringComparison.Ordinal))
                    toDestroy.Add(c.gameObject);
            }
            for (int i = 0; i < toDestroy.Count; i++)
                UnityEngine.Object.DestroyImmediate(toDestroy[i]);
        }

        private void ApplyWeldColliderLod()
        {
            if (_slotRoots.Count == 0) return;
            // Anchor's own colliders always remain active; optimize interior welded slot colliders when > 10 slots
            if (!optimizeColliders || _slotRoots.Count <= 10)
            {
                for (int i = 0; i < _slotRoots.Count; i++)
                    BPNPTransformUtils.SetSubtreeColliders(_slotRoots[i], true);
                return;
            }

            // Keep every slot that owns an open/attached external synthetic node, plus evenly spaced coverage up to 10 slots
            var keep = new bool[_slotRoots.Count];
            for (int i = 0; i < _syntheticNodes.Count; i++)
            {
                int idx = _syntheticNodes[i].OwnerWeldIndex;
                if (idx >= 0 && idx < keep.Length) keep[idx] = true;
            }
            int step = Mathf.Max(1, _slotRoots.Count / 8);
            for (int i = 0; i < _slotRoots.Count; i += step)
                keep[i] = true;

            for (int i = 0; i < _slotRoots.Count; i++)
                BPNPTransformUtils.SetSubtreeColliders(_slotRoots[i], keep[i]);
        }

        private void RestoreAnchorBaseResources(List<BaseResourceRecord> baseRes)
        {
            if (part == null || part.Resources == null) return;

            var keepMap = new Dictionary<string, BaseResourceRecord>(baseRes.Count, StringComparer.Ordinal);
            for (int i = 0; i < baseRes.Count; i++)
                keepMap[baseRes[i].Name] = baseRes[i];

            var toRemove = new List<string>();
            for (int i = 0; i < part.Resources.Count; i++)
            {
                PartResource pr = part.Resources[i];
                if (keepMap.TryGetValue(pr.resourceName, out BaseResourceRecord orig))
                {
                    pr.maxAmount = orig.MaxAmount;
                    pr.amount = Math.Min(orig.MaxAmount, orig.Amount);
                }
                else
                {
                    toRemove.Add(pr.resourceName);
                }
            }
            for (int i = 0; i < toRemove.Count; i++)
                part.Resources.Remove(toRemove[i]);
        }

        private static float GetPartDryMass(Part p)
        {
            if (p == null) return 0f;
            float baseM = p.partInfo != null && p.partInfo.partPrefab != null ? p.partInfo.partPrefab.mass : p.mass;
            return Mathf.Max(0f, baseM + p.GetModuleMass(baseM));
        }

        private static float GetPartFullCost(Part p)
        {
            if (p == null || p.partInfo == null) return 0f;
            float baseC = p.partInfo.cost;
            return baseC + p.GetModuleCosts(baseC);
        }

        #endregion

        #region PAW Visibility & Parsing

        private void ConfigureUIControls()
        {
            BaseField colFld = Fields[nameof(optimizeColliders)];
            if (colFld?.uiControlEditor != null)
            {
                colFld.uiControlEditor.onFieldChanged = (f, old) => ApplyWeldColliderLod();
            }

            BaseField bakeFld = Fields[nameof(bakeStaticMeshes)];
            if (bakeFld?.uiControlEditor != null)
            {
                bakeFld.uiControlEditor.onFieldChanged = (f, old) =>
                {
                    if (part?.symmetryCounterparts == null) return;
                    for (int i = 0; i < part.symmetryCounterparts.Count; i++)
                    {
                        var other = part.symmetryCounterparts[i]?.FindModuleImplementing<ModuleBPNPWeld>();
                        if (other != null) other.bakeStaticMeshes = bakeStaticMeshes;
                    }
                };
            }
        }

        private void OnPawShown(UIPartActionWindow window, Part targetPart)
        {
            if (targetPart != part || !IsWelded) return;
            ApplyWeldedVariantLock(true);
            UpdatePawVisibility(refreshWindow: false);
        }

        /// <summary>
        /// Option A Auto-Lock: cleanly hides ModuleB9PartSwitch, ModulePartVariants, and TweakScale PAW controls
        /// on the Anchor Part while welded so switching fuel types or scaling cannot corrupt merged tank volumes/mass,
        /// and restores every saved control losslessly upon Unweld. Zero per-frame CPU cost.
        /// </summary>
        private void ApplyWeldedVariantLock(bool locked)
        {
            if (part == null) return;
            SoftInterop.EnsureInitialized();

            if (locked)
            {
                for (int m = 0; m < part.Modules.Count; m++)
                {
                    PartModule pm = part.Modules[m];
                    if (pm == null) continue;
                    Type t = pm.GetType();

                    bool isLockedSwitcher =
                        pm is ModulePartVariants ||
                        (SoftInterop.B9PartSwitchType != null && SoftInterop.B9PartSwitchType.IsAssignableFrom(t)) ||
                        (SoftInterop.TweakScaleType != null && SoftInterop.TweakScaleType.IsAssignableFrom(t));

                    if (!isLockedSwitcher) continue;

                    if (pm.Fields != null)
                    {
                        for (int f = 0; f < pm.Fields.Count; f++)
                        {
                            BaseField bf = pm.Fields[f];
                            if (bf == null) continue;
                            if (!bf.guiActiveEditor && !bf.guiActive) continue;

                            if (!ContainsLockedField(bf))
                            {
                                _lockedFields.Add(new LockedFieldState
                                {
                                    Field = bf,
                                    OrigEditor = bf.guiActiveEditor,
                                    OrigFlight = bf.guiActive
                                });
                            }
                            bf.guiActiveEditor = false;
                            bf.guiActive = false;
                        }
                    }

                    if (pm.Events != null)
                    {
                        for (int e = 0; e < pm.Events.Count; e++)
                        {
                            BaseEvent be = pm.Events[e];
                            if (be == null) continue;
                            if (!be.guiActiveEditor && !be.guiActive) continue;

                            if (!ContainsLockedEvent(be))
                            {
                                _lockedEvents.Add(new LockedEventState
                                {
                                    Event = be,
                                    OrigEditor = be.guiActiveEditor,
                                    OrigFlight = be.guiActive
                                });
                            }
                            be.guiActiveEditor = false;
                            be.guiActive = false;
                        }
                    }
                }
            }
            else
            {
                for (int i = 0; i < _lockedFields.Count; i++)
                {
                    LockedFieldState s = _lockedFields[i];
                    if (s.Field != null)
                    {
                        s.Field.guiActiveEditor = s.OrigEditor;
                        s.Field.guiActive = s.OrigFlight;
                    }
                }
                _lockedFields.Clear();

                for (int i = 0; i < _lockedEvents.Count; i++)
                {
                    LockedEventState s = _lockedEvents[i];
                    if (s.Event != null)
                    {
                        s.Event.guiActiveEditor = s.OrigEditor;
                        s.Event.guiActive = s.OrigFlight;
                    }
                }
                _lockedEvents.Clear();
            }
        }

        private bool ContainsLockedField(BaseField bf)
        {
            for (int i = 0; i < _lockedFields.Count; i++)
                if (_lockedFields[i].Field == bf) return true;
            return false;
        }

        private bool ContainsLockedEvent(BaseEvent be)
        {
            for (int i = 0; i < _lockedEvents.Count; i++)
                if (_lockedEvents[i].Event == be) return true;
            return false;
        }

        private void UpdatePawVisibility(bool refreshWindow)
        {
            bool active = IsWelded;
            if (!active)
                weldStatusDisplay = string.Empty;
            else if (HighLogic.LoadedSceneIsFlight && _bakeHandle != null && _bakeHandle.IsBaked)
                weldStatusDisplay = $"{weldedPartCount} parts (-{weldedPartCount - 1}) | {_bakeHandle.SourceRendererCount}->{_bakeHandle.BakedDrawCallCount} draws";
            else
                weldStatusDisplay = $"{weldedPartCount} parts (-{weldedPartCount - 1})";

            BaseField stFld = Fields[nameof(weldStatusDisplay)];
            if (stFld != null) { stFld.guiActive = active; stFld.guiActiveEditor = active; }

            BaseField lockFld = Fields[nameof(variantLockDisplay)];
            if (lockFld != null)
            {
                bool hasLocked = active && (_lockedFields.Count > 0 || _lockedEvents.Count > 0);
                lockFld.guiActiveEditor = hasLocked;
                lockFld.guiActive = false;
            }

            BaseField colFld = Fields[nameof(optimizeColliders)];
            if (colFld != null) colFld.guiActiveEditor = active && _weldedParts.Count > 10;

            BaseField bakeFld = Fields[nameof(bakeStaticMeshes)];
            if (bakeFld != null) bakeFld.guiActiveEditor = active && weldedPartCount >= 3;

            BaseEvent unwEvt = Events[nameof(UnweldEvent)];
            if (unwEvt != null)
            {
                unwEvt.guiActiveEditor = active;
                if (active) unwEvt.guiName = $"Unweld Assembly ({weldedPartCount} parts)";
            }

            if (refreshWindow && part != null)
                MonoUtilities.RefreshPartContextWindow(part);
        }

        private static int ParseInt(ConfigNode n, string key, int def) =>
            n.HasValue(key) && int.TryParse(n.GetValue(key), out int v) ? v : def;

        private static float ParseFloat(ConfigNode n, string key, float def) =>
            n.HasValue(key) && float.TryParse(n.GetValue(key), out float v) ? v : def;

        private static double ParseDouble(ConfigNode n, string key, double def) =>
            n.HasValue(key) && double.TryParse(n.GetValue(key), out double v) ? v : def;

        private static bool ParseBool(ConfigNode n, string key, bool def) =>
            n.HasValue(key) && bool.TryParse(n.GetValue(key), out bool v) ? v : def;

        #endregion
    }
}
