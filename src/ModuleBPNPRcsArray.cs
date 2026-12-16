using System;
using UnityEngine;

namespace BestPartIsNoPart
{
    /// <summary>
    /// Universal RCS Array PartModule for BestPartIsNoPart.
    /// Turns 1 standalone RCS block into an auto-fitted Radial Ring (2x-8x), optional Dual-Ring (Top + Bottom),
    /// and/or stacked Nozzle Pack (up to 32 blocks in 1 Part) with auto-centered CoM, TweakScale offset
    /// compensation, native ModuleRCS/ModuleRCSFX, Waterfall.RCSController, and z_BetterRCS support.
    /// Zero per-frame CPU cost in Flight (enabled = false, 0.000 ms, 0 B GC).
    /// </summary>
    public sealed class ModuleBPNPRcsArray : PartModule, IPartMassModifier, IPartCostModifier, IModuleInfo, IBPNPInteropTarget
    {
        private const string GroupId = "BPNP_RcsArray";
        private const string GroupTitle = "RCS Array";
        private const string SlotPrefix = "BPNP_RCS_";
        private const int MaxTotalBlocks = 32;

        private static readonly string[] RingOptions = { "1", "2", "3", "4", "6", "8" };
        private static readonly string[] RingDisplays = { "1x (Single)", "2x Ring", "3x Ring", "4x Ring", "6x Ring", "8x Ring" };
        private static readonly string[] AxisOptions = { "Auto", "ParentY", "ParentX", "ParentZ" };
        private static readonly string[] AxisDisplays = { "Auto (Tank Axis)", "Parent Y", "Parent X", "Parent Z" };

        #region Persistent Fields

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = true, guiName = "Radial Ring",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_ChooseOption(options = new[] { "1", "2", "3", "4", "6", "8" },
            display = new[] { "1x (Single)", "2x Ring", "3x Ring", "4x Ring", "6x Ring", "8x Ring" },
            scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public string ringCountOpt = "1";

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = true, guiName = "Dual Ring",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_Toggle(disabledText = "Single Ring", enabledText = "Top + Bottom", scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public bool dualRing = false;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Vertical Span",
            guiUnits = "m", guiFormat = "F2",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_FloatRange(minValue = -25f, maxValue = 25f, stepIncrement = 0.1f, scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public float verticalSpan = 3.0f;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "2nd Ring Orientation",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_Toggle(disabledText = "Same", enabledText = "Mirrored", scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public bool flipSecondRing = false;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = true, guiName = "Nozzle Pack",
            guiFormat = "F0",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_FloatRange(minValue = 1f, maxValue = 4f, stepIncrement = 1f, scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public float packCount = 1f;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Pack Spread",
            guiUnits = "m", guiFormat = "F2",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_FloatRange(minValue = 0.05f, maxValue = 1.0f, stepIncrement = 0.02f, scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public float packSpread = 0.22f;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Ring Axis",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_ChooseOption(options = new[] { "Auto", "ParentY", "ParentX", "ParentZ" },
            display = new[] { "Auto (Tank Axis)", "Parent Y", "Parent X", "Parent Z" },
            scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public string ringAxisMode = "Auto";

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Radius Offset",
            guiUnits = "m", guiFormat = "F2",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_FloatRange(minValue = -2.0f, maxValue = 2.0f, stepIncrement = 0.02f, scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public float radiusOffset = 0f;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Angle Offset",
            guiUnits = "°", guiFormat = "F0",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_FloatRange(minValue = -180f, maxValue = 180f, stepIncrement = 1f, scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public float angleOffsetDeg = 0f;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Optimize Colliders",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_Toggle(disabledText = "Off", enabledText = "On", scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public bool optimizeColliders = true;

        [KSPField(isPersistant = false, guiActive = false, guiActiveEditor = false, guiName = "RCS Array",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        public string arrayStatusDisplay = "Single (1)";

        // Persisted part-local ring geometry so Flight & craft reload are 100% deterministic
        [KSPField(isPersistant = true)]
        public bool hasCachedAxis = false;

        [KSPField(isPersistant = true)]
        public Vector3 cachedAxisOriginLocal = new Vector3(0f, 0f, -0.625f);

        [KSPField(isPersistant = true)]
        public Vector3 cachedAxisDirLocal = Vector3.up;

        // Tracks resource multiplier already persisted on PartResources (prevents double-multiply on Flight reload!)
        [KSPField(isPersistant = true)]
        public int appliedResourceFactor = 1;

        #endregion

        #region Runtime State

        private readonly BPNPPassiveScaler _scaler = new BPNPPassiveScaler();
        private Transform[] _slotRoots;
        private Vector3 _baseCoMOffset;
        private bool _baseCoMCaptured;
        private bool _started;
        private bool _suppressCallbacks;
        private bool _editorEventHooked;

        public int ParsedRingCount
        {
            get
            {
                if (int.TryParse(ringCountOpt, out int r))
                    return Mathf.Clamp(r, 1, 8);
                return 1;
            }
        }

        public int EffectivePackCount
        {
            get
            {
                int r = ParsedRingCount;
                int rings = dualRing ? 2 : 1;
                int p = Mathf.Clamp(Mathf.RoundToInt(packCount), 1, 4);
                while (r * rings * p > MaxTotalBlocks && p > 1) p--;
                return p;
            }
        }

        public int TotalBlockCount => ParsedRingCount * (dualRing ? 2 : 1) * EffectivePackCount;

        #endregion

        #region KSP Lifecycle

        public override void OnStart(StartState state)
        {
            base.OnStart(state);
            // Zero per-frame CPU cost in ALL scenes!
            enabled = false;

            if (!HighLogic.LoadedSceneIsEditor && !HighLogic.LoadedSceneIsFlight) return;

            SoftInterop.EnsureInitialized();
            CaptureBaseCoM();
            _scaler.CaptureBaselines(part, appliedResourceFactor);
            ConfigureUIControls();

            if (HighLogic.LoadedSceneIsEditor)
            {
                if (part.parent != null && (!hasCachedAxis || TotalBlockCount <= 1))
                    CaptureParentAxisFromEditor();

                if (!_editorEventHooked)
                {
                    GameEvents.onEditorPartEvent.Add(OnEditorPartEvent);
                    _editorEventHooked = true;
                }
            }

            Transform modelRoot = ClusterGeometryBuilder.FindModelRoot(part);
            bool hasExistingWrapper = modelRoot != null && modelRoot.Find(SlotPrefix + "0") != null;

            if (TotalBlockCount > 1 || hasExistingWrapper)
            {
                RebuildArray(recalculateDragCubes: false, reinitWaterfall: false, refreshPAW: false);
            }
            else
            {
                UpdateStatusString();
                UpdatePawVisibility(refreshWindow: false);
            }

            _started = true;
        }

        public override void OnStartFinished(StartState state)
        {
            base.OnStartFinished(state);
            enabled = false;
            if (!HighLogic.LoadedSceneIsEditor && !HighLogic.LoadedSceneIsFlight) return;

            if (TotalBlockCount > 1 && _slotRoots != null && _slotRoots.Length > 1)
            {
                ClusterGeometryBuilder.SyncAllClonesFromSlotZero(_slotRoots);
                PositionSlotsAndCoM();
                // Ensure RCS & Waterfall bound all cloned thrusterTransforms cleanly
                BPNPTransformUtils.RefreshRcsModules(part, reinitWaterfallIfFlight: HighLogic.LoadedSceneIsFlight);
                _scaler.ApplyScaling(part, TotalBlockCount, ref appliedResourceFactor);
                BPNPTransformUtils.RefreshPartHighlighters(part);
                if (HighLogic.LoadedSceneIsEditor)
                    ClusterAdapterState.NotifyTweakScaleMassCost(part);
            }

            UpdatePawVisibility(refreshWindow: false);
        }

        private void OnDestroy()
        {
            if (_editorEventHooked)
            {
                GameEvents.onEditorPartEvent.Remove(OnEditorPartEvent);
                _editorEventHooked = false;
            }
        }

        public override void OnWasCopied(PartModule copyPartModule, bool asSymCounterpart)
        {
            base.OnWasCopied(copyPartModule, asSymCounterpart);
            if (copyPartModule is ModuleBPNPRcsArray copy)
            {
                copy._baseCoMOffset = _baseCoMOffset;
                copy._baseCoMCaptured = _baseCoMCaptured;
                copy.appliedResourceFactor = appliedResourceFactor;
            }
        }

        #endregion

        #region IPartMassModifier, IPartCostModifier, IModuleInfo

        public float GetModuleMass(float defaultMass, ModifierStagingSituation sit)
        {
            int n = TotalBlockCount;
            return n > 1 ? (n - 1) * defaultMass : 0f;
        }

        public ModifierChangeWhen GetModuleMassChangeWhen() => ModifierChangeWhen.CONSTANTLY;

        public float GetModuleCost(float defaultCost, ModifierStagingSituation sit)
        {
            int n = TotalBlockCount;
            return n > 1 ? (n - 1) * defaultCost : 0f;
        }

        public ModifierChangeWhen GetModuleCostChangeWhen() => ModifierChangeWhen.CONSTANTLY;

        public string GetModuleTitle() => "RCS Array";

        public override string GetInfo()
        {
            return "Configurable auto-fitted Radial Ring (1–8x), Dual-Ring (Top + Bottom), and Nozzle Pack (1–4x) RCS array in a single part. Native Waterfall & BetterRCS support with 0 ms Flight overhead.";
        }

        public Callback<Rect> GetDrawModulePanelCallback() => null;

        public string GetPrimaryField() => "<b>RCS Array:</b> Radial / Dual Ring / Pack";

        #endregion

        #region IBPNPInteropTarget (TweakScale / B9 / Variants / Waterfall)

        public void OnBeforeExternalModuleChange()
        {
            if (!_started || !_scaler.Captured) return;
            _scaler.BeginExternalChange(part, ref appliedResourceFactor);
        }

        public void OnAfterTweakScaleChanged()
        {
            if (!_started) return;
            if (_scaler.Captured && _scaler.EndExternalChangeAndRecapture(part))
                _scaler.ApplyScaling(part, TotalBlockCount, ref appliedResourceFactor);

            // Re-compensate slot offsets for new modelRoot.localScale so blocks stay glued to tank wall!
            if (TotalBlockCount > 1 && _slotRoots != null)
                PositionSlotsAndCoM();
        }

        public void OnAfterB9SubtypeChanged()
        {
            if (!_started) return;
            if (_scaler.Captured && _scaler.EndExternalChangeAndRecapture(part))
                _scaler.ApplyScaling(part, TotalBlockCount, ref appliedResourceFactor);

            if (TotalBlockCount > 1 && _slotRoots != null && _slotRoots.Length > 1)
            {
                ClusterGeometryBuilder.SyncAllClonesFromSlotZero(_slotRoots);
                PositionSlotsAndCoM();
                BPNPTransformUtils.RefreshRcsModules(part, reinitWaterfallIfFlight: HighLogic.LoadedSceneIsFlight);
            }
            if (HighLogic.LoadedSceneIsEditor)
                ClusterAdapterState.NotifyTweakScaleMassCost(part);
        }

        public void OnAfterPartVariantRefreshed()
        {
            if (!_started || TotalBlockCount <= 1 || _slotRoots == null || _slotRoots.Length <= 1) return;
            ClusterGeometryBuilder.SyncAllClonesFromSlotZero(_slotRoots);
        }

        public void OnAfterWaterfallInitialized()
        {
            // Waterfall.RCSController binds all active thrusterTransforms natively — nothing needed per-frame!
        }

        #endregion

        #region Geometry, Auto-Axis & Rebuild

        private void CaptureBaseCoM()
        {
            if (_baseCoMCaptured || part == null) return;
            Part prefab = part.partInfo != null ? part.partInfo.partPrefab : null;
            _baseCoMOffset = prefab != null ? prefab.CoMOffset : part.CoMOffset;
            _baseCoMCaptured = true;
        }

        private void CaptureParentAxisFromEditor()
        {
            if (part == null || part.parent == null || part.parent.transform == null) return;

            Transform parentTf = part.parent.transform;
            Vector3 axisWorld;
            switch (ringAxisMode)
            {
                case "ParentX": axisWorld = parentTf.right; break;
                case "ParentZ": axisWorld = parentTf.forward; break;
                default: axisWorld = parentTf.up; break;
            }
            if (axisWorld.sqrMagnitude < 1e-6f) axisWorld = Vector3.up;
            axisWorld.Normalize();

            Vector3 deltaWorld = part.transform.position - parentTf.position;
            float proj = Vector3.Dot(deltaWorld, axisWorld);
            Vector3 axisOriginWorld = parentTf.position + proj * axisWorld;

            cachedAxisOriginLocal = part.transform.InverseTransformPoint(axisOriginWorld);
            cachedAxisDirLocal = part.transform.InverseTransformDirection(axisWorld).normalized;
            hasCachedAxis = true;
        }

        private void RebuildArray(bool recalculateDragCubes, bool reinitWaterfall, bool refreshPAW)
        {
            Transform modelRoot = ClusterGeometryBuilder.FindModelRoot(part);
            if (modelRoot == null) return;

            int total = TotalBlockCount;
            if (total <= 1)
            {
                BPNPTransformUtils.UnwrapSlots(modelRoot, SlotPrefix);
                _slotRoots = null;
                part.CoMOffset = _baseCoMOffset;
                _scaler.ApplyScaling(part, 1, ref appliedResourceFactor);
                BPNPTransformUtils.RefreshRcsModules(part, reinitWaterfallIfFlight: reinitWaterfall);
            }
            else
            {
                if (HighLogic.LoadedSceneIsEditor && part.parent != null)
                    CaptureParentAxisFromEditor();

                _slotRoots = BPNPTransformUtils.RebuildIdenticalSlots(part, modelRoot, SlotPrefix, total);
                PositionSlotsAndCoM();
                BPNPTransformUtils.ApplyUniformColliderLod(_slotRoots, optimizeColliders, 5);
                _scaler.ApplyScaling(part, total, ref appliedResourceFactor);
                BPNPTransformUtils.RefreshRcsModules(part, reinitWaterfallIfFlight: reinitWaterfall);
                ClusterAdapterState.RefreshVisualModules(part, notifyB9: true);
            }

            if (recalculateDragCubes && part.DragCubes != null)
                part.DragCubes.ForceUpdate(true, true, false);

            BPNPTransformUtils.RefreshPartHighlighters(part);

            if (HighLogic.LoadedSceneIsEditor)
                ClusterAdapterState.NotifyTweakScaleMassCost(part);

            UpdateStatusString();
            UpdatePawVisibility(refreshWindow: refreshPAW);

            // Sync visibility with sibling SymmetryMerge module if present
            var sm = part.FindModuleImplementing<ModuleBPNPSymmetryMerge>();
            if (sm != null) sm.RefreshPawState(refreshWindow: false);
        }

        private void PositionSlotsAndCoM()
        {
            if (_slotRoots == null || _slotRoots.Length <= 1 || part == null) return;
            Transform modelRoot = ClusterGeometryBuilder.FindModelRoot(part);
            if (modelRoot == null) return;

            int rCount = ParsedRingCount;
            int rings = dualRing ? 2 : 1;
            int pCount = EffectivePackCount;

            Vector3 axisDir = cachedAxisDirLocal.sqrMagnitude > 1e-6f ? cachedAxisDirLocal.normalized : Vector3.up;
            Vector3 origin = cachedAxisOriginLocal;
            Vector3 baseRadial = -origin;
            Vector3 radialUnit = baseRadial.sqrMagnitude > 1e-6f ? baseRadial.normalized : Vector3.right;
            Vector3 tangentUnit = Vector3.Cross(axisDir, radialUnit);
            if (tangentUnit.sqrMagnitude < 1e-6f)
                tangentUnit = Vector3.Cross(axisDir, Vector3.forward);
            if (tangentUnit.sqrMagnitude < 1e-6f)
                tangentUnit = Vector3.right;
            tangentUnit.Normalize();

            Vector3 comSum = Vector3.zero;
            int slotIdx = 0;

            for (int ringIdx = 0; ringIdx < rings; ringIdx++)
            {
                float axialOff = ringIdx == 0 ? 0f : verticalSpan;
                for (int st = 0; st < rCount; st++)
                {
                    float deg = rCount > 1
                        ? (st * (360f / rCount) + angleOffsetDeg)
                        : 0f;
                    Quaternion ringRot = Quaternion.AngleAxis(deg, axisDir);
                    Vector3 radialVec = baseRadial + (rCount > 1 ? radialUnit * radiusOffset : Vector3.zero);
                    Vector3 stationPos = origin + ringRot * radialVec + axisDir * axialOff;

                    Quaternion stationRot = ringRot;
                    if (ringIdx == 1 && flipSecondRing)
                    {
                        Vector3 outwardNormal = ringRot * radialUnit;
                        if (outwardNormal.sqrMagnitude > 1e-6f)
                            stationRot = Quaternion.AngleAxis(180f, outwardNormal.normalized) * stationRot;
                    }

                    Vector3 stationTangent = ringRot * tangentUnit;

                    for (int pk = 0; pk < pCount; pk++)
                    {
                        if (slotIdx >= _slotRoots.Length) break;
                        float tOff = pCount > 1 ? (pk - (pCount - 1) * 0.5f) * packSpread : 0f;
                        Vector3 posPartLocal = stationPos + stationTangent * tOff;

                        Transform tf = _slotRoots[slotIdx];
                        if (tf != null)
                        {
                            tf.localPosition = BPNPTransformUtils.PartLocalToModelLocalPos(part.transform, modelRoot, posPartLocal);
                            tf.localRotation = BPNPTransformUtils.PartLocalToModelLocalRot(modelRoot, stationRot);
                            tf.localScale = Vector3.one;
                        }

                        comSum += posPartLocal + stationRot * _baseCoMOffset;
                        slotIdx++;
                    }
                }
            }

            if (slotIdx > 0)
                part.CoMOffset = comSum / slotIdx;
        }

        private void OnEditorPartEvent(ConstructionEventType evt, Part affectedPart)
        {
            if (!_started || part == null || affectedPart == null) return;
            if (evt != ConstructionEventType.PartAttached &&
                evt != ConstructionEventType.PartOffset &&
                evt != ConstructionEventType.PartRotated)
                return;

            if (affectedPart == part || affectedPart == part.parent)
            {
                if (part.parent != null)
                {
                    CaptureParentAxisFromEditor();
                    if (TotalBlockCount > 1 && _slotRoots != null)
                    {
                        PositionSlotsAndCoM();
                        if (EditorLogic.fetch != null && EditorLogic.fetch.ship != null)
                            GameEvents.onEditorShipModified.Fire(EditorLogic.fetch.ship);
                    }
                }
            }
        }

        #endregion

        #region PAW Controls & Symmetry

        private void ConfigureUIControls()
        {
            if (Fields[nameof(ringCountOpt)].uiControlEditor is UI_ChooseOption ringOpt)
            {
                ringOpt.options = RingOptions;
                ringOpt.display = RingDisplays;
            }
            if (Fields[nameof(ringAxisMode)].uiControlEditor is UI_ChooseOption axisOpt)
            {
                axisOpt.options = AxisOptions;
                axisOpt.display = AxisDisplays;
            }

            HookEditorField(nameof(ringCountOpt), OnRebuildParamChanged);
            HookEditorField(nameof(dualRing), OnRebuildParamChanged);
            HookEditorField(nameof(packCount), OnRebuildParamChanged);
            HookEditorField(nameof(ringAxisMode), OnAxisOrPoseChanged);
            HookEditorField(nameof(verticalSpan), OnAxisOrPoseChanged);
            HookEditorField(nameof(flipSecondRing), OnAxisOrPoseChanged);
            HookEditorField(nameof(packSpread), OnAxisOrPoseChanged);
            HookEditorField(nameof(radiusOffset), OnAxisOrPoseChanged);
            HookEditorField(nameof(angleOffsetDeg), OnAxisOrPoseChanged);
            HookEditorField(nameof(optimizeColliders), OnOptimizeCollidersChanged);
        }

        private void HookEditorField(string fieldName, Callback<BaseField, object> cb)
        {
            BaseField fld = Fields[fieldName];
            if (fld != null && fld.uiControlEditor != null)
                fld.uiControlEditor.onFieldChanged = cb;
        }

        internal void UpdatePawVisibility(bool refreshWindow)
        {
            var sm = part != null ? part.FindModuleImplementing<ModuleBPNPSymmetryMerge>() : null;
            bool hiddenByMerge = sm != null && sm.IsMerged;

            int total = TotalBlockCount;
            int r = ParsedRingCount;
            int p = EffectivePackCount;
            bool isArray = total > 1;

            SetVis(nameof(ringCountOpt), !hiddenByMerge, false);
            SetVis(nameof(dualRing), !hiddenByMerge, false);
            SetVis(nameof(verticalSpan), !hiddenByMerge && dualRing, false);
            SetVis(nameof(flipSecondRing), !hiddenByMerge && dualRing, false);
            SetVis(nameof(packCount), !hiddenByMerge, false);
            SetVis(nameof(packSpread), !hiddenByMerge && p > 1, false);
            SetVis(nameof(ringAxisMode), !hiddenByMerge && (r > 1 || dualRing), false);
            SetVis(nameof(radiusOffset), !hiddenByMerge && r > 1, false);
            SetVis(nameof(angleOffsetDeg), !hiddenByMerge && r > 1, false);
            SetVis(nameof(optimizeColliders), !hiddenByMerge && total > 4, false);
            SetVis(nameof(arrayStatusDisplay), !hiddenByMerge && isArray, !hiddenByMerge && isArray);

            if (refreshWindow && part != null)
                MonoUtilities.RefreshPartContextWindow(part);
        }

        private void SetVis(string fieldName, bool editor, bool flight)
        {
            BaseField f = Fields[fieldName];
            if (f == null) return;
            f.guiActiveEditor = editor;
            f.guiActive = flight;
        }

        private void UpdateStatusString()
        {
            int total = TotalBlockCount;
            if (total <= 1)
            {
                arrayStatusDisplay = "Single (1)";
                return;
            }
            int r = ParsedRingCount;
            int p = EffectivePackCount;
            string desc = r > 1 ? $"{r}x Ring" : "Single";
            if (dualRing) desc += " + Dual";
            if (p > 1) desc += $" x{p} Pack";
            arrayStatusDisplay = $"{desc} ({total} blocks)";
        }

        private void OnRebuildParamChanged(BaseField f, object oldVal)
        {
            if (_suppressCallbacks) return;
            string rc = ringCountOpt;
            bool dr = dualRing;
            float pk = packCount;
            ApplyToSelfAndSymmetry(m =>
            {
                m.ringCountOpt = rc;
                m.dualRing = dr;
                m.packCount = pk;
                m.RebuildArray(recalculateDragCubes: true, reinitWaterfall: false, refreshPAW: true);
            });
            NotifyEditorModified();
        }

        private void OnAxisOrPoseChanged(BaseField f, object oldVal)
        {
            if (_suppressCallbacks) return;
            string ax = ringAxisMode;
            float vs = verticalSpan;
            bool fl = flipSecondRing;
            float ps = packSpread;
            float ro = radiusOffset;
            float ao = angleOffsetDeg;

            ApplyToSelfAndSymmetry(m =>
            {
                m.ringAxisMode = ax;
                m.verticalSpan = vs;
                m.flipSecondRing = fl;
                m.packSpread = ps;
                m.radiusOffset = ro;
                m.angleOffsetDeg = ao;
                if (m.part.parent != null) m.CaptureParentAxisFromEditor();
                m.PositionSlotsAndCoM();
            });
            NotifyEditorModified();
        }

        private void OnOptimizeCollidersChanged(BaseField f, object oldVal)
        {
            if (_suppressCallbacks) return;
            bool opt = optimizeColliders;
            ApplyToSelfAndSymmetry(m =>
            {
                m.optimizeColliders = opt;
                if (m._slotRoots != null)
                    BPNPTransformUtils.ApplyUniformColliderLod(m._slotRoots, opt, 5);
            });
        }

        private void ApplyToSelfAndSymmetry(Action<ModuleBPNPRcsArray> action)
        {
            _suppressCallbacks = true;
            try
            {
                action(this);
                if (HighLogic.LoadedSceneIsEditor && part != null && part.symmetryCounterparts != null)
                {
                    for (int i = 0; i < part.symmetryCounterparts.Count; i++)
                    {
                        Part sym = part.symmetryCounterparts[i];
                        if (sym == null || sym == part) continue;
                        var other = sym.FindModuleImplementing<ModuleBPNPRcsArray>();
                        if (other == null) continue;
                        other._suppressCallbacks = true;
                        try { action(other); }
                        finally { other._suppressCallbacks = false; }
                    }
                }
            }
            finally
            {
                _suppressCallbacks = false;
            }
        }

        private static void NotifyEditorModified()
        {
            if (HighLogic.LoadedSceneIsEditor && EditorLogic.fetch != null && EditorLogic.fetch.ship != null)
                GameEvents.onEditorShipModified.Fire(EditorLogic.fetch.ship);
        }

        #endregion
    }
}
