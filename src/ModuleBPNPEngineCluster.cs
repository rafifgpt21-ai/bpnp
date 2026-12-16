using System;
using System.Collections.Generic;
using UnityEngine;

namespace BestPartIsNoPart
{
    /// <summary>
    /// Universal high-performance engine clustering PartModule.
    /// Clones any stack liquid/ion/nuclear/fusion engine's prefab hierarchy into curated presets
    /// or custom multi-ring Starship-style clusters (up to 50 engines) in a single Part.
    /// Compatible with Waterfall, TweakScale, B9PartSwitch, ModulePartVariants, SystemHeat,
    /// DeployableEngines, Restock constraints, Stock dV, KER, and MechJeb2.
    /// </summary>
    public sealed class ModuleBPNPEngineCluster : PartModule, IPartMassModifier, IPartCostModifier, IModuleInfo, ITorqueProvider, IBPNPInteropTarget
    {
        private const string GroupId = "BPNP_EngineCluster";
        private const string GroupTitle = "Engine Cluster";

        #region Persistent Config & Editor Fields

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = true, guiName = "Cluster Mode",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_Toggle(disabledText = "Preset", enabledText = "Custom Rings", scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public bool customRingMode = false;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = true, guiName = "Layout",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_ChooseOption(options = new[] { "Single" }, display = new[] { "Single (1)" }, scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public string layoutPresetId = "Single";

        [KSPField(isPersistant = false, guiActive = false, guiActiveEditor = false, guiName = "Cluster",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        public string clusterStatusDisplay = "Single (1)";

        // --- Custom Multi-Ring Builder (up to 50 engines, e.g. Starship 3+10+20) ---

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Center Engines",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_FloatRange(minValue = 0f, maxValue = 6f, stepIncrement = 1f, scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public float centerRingCount = 1f;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Inner Ring",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_FloatRange(minValue = 0f, maxValue = 16f, stepIncrement = 1f, scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public float innerRingCount = 0f;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Outer Ring",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_FloatRange(minValue = 0f, maxValue = 28f, stepIncrement = 1f, scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public float outerRingCount = 0f;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Inner Ring Radius",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_FloatRange(minValue = 0.60f, maxValue = 2.20f, stepIncrement = 0.05f, scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public float innerRadiusMult = 1.0f;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Outer Ring Radius",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_FloatRange(minValue = 0.60f, maxValue = 2.20f, stepIncrement = 0.05f, scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public float outerRadiusMult = 1.0f;

        // --- Geometry Fine-Tuning (zero-rebuild transform updates) ---

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Spacing Mult",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_FloatRange(minValue = 0.65f, maxValue = 2.50f, stepIncrement = 0.02f, scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public float spacingMult = 1.0f;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Rotation",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_FloatRange(minValue = -180f, maxValue = 180f, stepIncrement = 1f, scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public float rotationDeg = 0f;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Vertical Offset",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_FloatRange(minValue = -1.50f, maxValue = 1.50f, stepIncrement = 0.02f, scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public float verticalOffset = 0f;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Nozzle Orientation",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_Toggle(disabledText = "Uniform", enabledText = "Radial", scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public bool radialYaw = true;

        // --- Performance Optimizations ---

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Optimize Plume Lights",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_Toggle(disabledText = "Off", enabledText = "On", scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public bool optimizeLights = true;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Optimize Colliders",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_Toggle(disabledText = "Off", enabledText = "On", scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public bool optimizeColliders = true;

        // --- Independent Ring Group Control (Editor dV/TWR preview + Flight + Action Groups) ---

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Center Group",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_Toggle(disabledText = "Shutdown", enabledText = "Active", scene = UI_Scene.All, affectSymCounterparts = UI_Scene.None)]
        public bool centerRingActive = true;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Inner Ring",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_Toggle(disabledText = "Shutdown", enabledText = "Active", scene = UI_Scene.All, affectSymCounterparts = UI_Scene.None)]
        public bool innerRingActive = true;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Outer Ring",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_Toggle(disabledText = "Shutdown", enabledText = "Active", scene = UI_Scene.All, affectSymCounterparts = UI_Scene.None)]
        public bool outerRingActive = true;

        // --- Differential Thrust Steering (N1 KORD-Style Pitch & Yaw + Smart Gimbal Roll/Uncovered Axes) ---

        [KSPField(isPersistant = true, guiActive = true, guiActiveEditor = true, guiName = "Diff. Thrust Steering",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_Toggle(disabledText = "Off", enabledText = "On", scene = UI_Scene.All, affectSymCounterparts = UI_Scene.None)]
        public bool diffThrustEnabled = false;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Min Throttle Floor",
            guiUnits = "%", guiFormat = "F0",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_FloatRange(minValue = 0f, maxValue = 95f, stepIncrement = 5f, scene = UI_Scene.All, affectSymCounterparts = UI_Scene.None)]
        public float diffThrustMinFloorPct = 50f;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Diff. Thrust Scope",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_Toggle(disabledText = "Cluster Only", enabledText = "Vessel-Wide", scene = UI_Scene.All, affectSymCounterparts = UI_Scene.None)]
        public bool diffThrustVesselWide = true;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Gimbal While Active",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_Toggle(disabledText = "Full Assist", enabledText = "Uncovered + Roll", scene = UI_Scene.All, affectSymCounterparts = UI_Scene.None)]
        public bool diffThrustGimbalRollOnly = true;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Diff. Thrust Pitch",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_Toggle(disabledText = "Off", enabledText = "On", scene = UI_Scene.All, affectSymCounterparts = UI_Scene.None)]
        public bool diffThrustPitch = true;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Diff. Thrust Yaw",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_Toggle(disabledText = "Off", enabledText = "On", scene = UI_Scene.All, affectSymCounterparts = UI_Scene.None)]
        public bool diffThrustYaw = true;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Diff. Response Speed",
            advancedTweakable = true, guiFormat = "F0",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_FloatRange(minValue = 0f, maxValue = 25f, stepIncrement = 1f, scene = UI_Scene.All, affectSymCounterparts = UI_Scene.None)]
        public float diffThrustResponseSpeed = 12f;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Diff. Plume Length FX",
            advancedTweakable = true,
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_Toggle(disabledText = "Off", enabledText = "On", scene = UI_Scene.All, affectSymCounterparts = UI_Scene.None)]
        public bool diffThrustPlumeVisual = true;

        /// <summary>
        /// Persistent bitmask storing original ModuleGimbal enablePitch/Yaw/Roll before Differential Thrust took over
        /// (-1 = no override active). Ensures lossless gimbal restoration across quicksave/quickload.
        /// </summary>
        [KSPField(isPersistant = true)]
        public int savedGimbalMask = -1;

        /// <summary>
        /// Optional config-level diameter override (meters). When <= 0, auto-measured from prefab bounds.
        /// </summary>
        [KSPField]
        public float diameterOverride = -1f;

        #endregion

        #region Runtime State & Future TVC Surface

        private readonly ClusterAdapterState _adapters = new ClusterAdapterState();
        private ClusterSlot[] _layoutSlots = new[] { new ClusterSlot(0f, 0f, 0f, EngineRingGroup.Center) };
        private Transform[] _slotRoots;
        private Vector2[] _slotLocalXZ = Array.Empty<Vector2>();
        private bool[] _slotActive = new[] { true };
        private HashSet<string> _shroudNames;

        private float _autoDiameter = 1.25f;
        private bool _autoDiameterMeasured;
        private bool _started;
        private bool _suppressCallbacks;

        private int _groupCenterCount = 1;
        private int _groupInnerCount = 0;
        private int _groupOuterCount = 0;
        private int _activeEngineCount = 1;

        private bool _hasGimbal;
        private bool _pitchCoveredByDiff;
        private bool _yawCoveredByDiff;
        private Vector3 _cachedPosTorque;
        private Vector3 _cachedNegTorque;

        public int TotalEngineCount => _layoutSlots != null ? _layoutSlots.Length : 1;
        public int ActiveEngineCount => _activeEngineCount;
        public ClusterSlot[] LayoutSlots => _layoutSlots;
        public Vector2[] SlotLocalXZ => _slotLocalXZ;
        public bool[] SlotActive => _slotActive;
        internal bool PitchCoveredByDiffThrust => _pitchCoveredByDiff;
        internal bool YawCoveredByDiffThrust => _yawCoveredByDiff;

        #endregion

        #region KSP Events & Action Groups

        [KSPEvent(guiActive = false, guiActiveEditor = false, guiName = "Step Down Active Rings",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        public void StepDownRingsEvent()
        {
            ApplyToSelfAndSymmetry(m => m.StepDownRingsInternal());
            NotifyShipOrVesselChanged();
        }

        [KSPEvent(guiActive = false, guiActiveEditor = false, guiName = "Enable All Rings",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        public void EnableAllRingsEvent()
        {
            ApplyToSelfAndSymmetry(m =>
            {
                m.centerRingActive = true;
                m.innerRingActive = true;
                m.outerRingActive = true;
                m.ApplyRingStates(updateUI: true);
            });
            NotifyShipOrVesselChanged();
        }

        [KSPAction("Cluster: Toggle Center Group")]
        public void ToggleCenterRingAction(KSPActionParam param)
        {
            if (_groupCenterCount <= 0 || CountPopulatedGroups() < 2) return;
            centerRingActive = ResolveActionState(param, centerRingActive);
            ApplyRingStates(updateUI: true);
            NotifyShipOrVesselChanged();
        }

        [KSPAction("Cluster: Toggle Inner Ring")]
        public void ToggleInnerRingAction(KSPActionParam param)
        {
            if (_groupInnerCount <= 0 || CountPopulatedGroups() < 2) return;
            innerRingActive = ResolveActionState(param, innerRingActive);
            ApplyRingStates(updateUI: true);
            NotifyShipOrVesselChanged();
        }

        [KSPAction("Cluster: Toggle Outer Ring")]
        public void ToggleOuterRingAction(KSPActionParam param)
        {
            if (_groupOuterCount <= 0 || CountPopulatedGroups() < 2) return;
            outerRingActive = ResolveActionState(param, outerRingActive);
            ApplyRingStates(updateUI: true);
            NotifyShipOrVesselChanged();
        }

        [KSPAction("Cluster: Step Down Active Rings")]
        public void StepDownRingsAction(KSPActionParam param)
        {
            if (CountPopulatedGroups() < 2) return;
            StepDownRingsInternal();
            NotifyShipOrVesselChanged();
        }

        [KSPAction("Cluster: Enable All Rings")]
        public void EnableAllRingsAction(KSPActionParam param)
        {
            if (CountPopulatedGroups() < 2) return;
            centerRingActive = true;
            innerRingActive = true;
            outerRingActive = true;
            ApplyRingStates(updateUI: true);
            NotifyShipOrVesselChanged();
        }

        [KSPAction("Cluster: Toggle Diff. Thrust")]
        public void ToggleDiffThrustAction(KSPActionParam param)
        {
            diffThrustEnabled = ResolveActionState(param, diffThrustEnabled);
            OnDiffThrustSettingsUpdated(refreshPAW: true);
        }

        [KSPAction("Cluster: Toggle Diff. Pitch")]
        public void ToggleDiffPitchAction(KSPActionParam param)
        {
            diffThrustPitch = ResolveActionState(param, diffThrustPitch);
            OnDiffThrustSettingsUpdated(refreshPAW: false);
        }

        [KSPAction("Cluster: Toggle Diff. Yaw")]
        public void ToggleDiffYawAction(KSPActionParam param)
        {
            diffThrustYaw = ResolveActionState(param, diffThrustYaw);
            OnDiffThrustSettingsUpdated(refreshPAW: false);
        }

        private static bool ResolveActionState(KSPActionParam param, bool current)
        {
            if (param.type == KSPActionType.Activate) return true;
            if (param.type == KSPActionType.Deactivate) return false;
            return !current;
        }

        private void StepDownRingsInternal()
        {
            if (CountPopulatedGroups() < 2) return;

            bool hasC = _groupCenterCount > 0;
            bool hasI = _groupInnerCount > 0;
            bool hasO = _groupOuterCount > 0;

            if (hasC && hasI && hasO)
            {
                // Starship sequence: All (C+I+O) -> C+I -> C -> All
                if (outerRingActive)
                {
                    outerRingActive = false;
                    innerRingActive = true;
                    centerRingActive = true;
                }
                else if (innerRingActive)
                {
                    outerRingActive = false;
                    innerRingActive = false;
                    centerRingActive = true;
                }
                else
                {
                    centerRingActive = true;
                    innerRingActive = true;
                    outerRingActive = true;
                }
            }
            else if (hasC && hasO)
            {
                // Saturn V / Falcon 9 sequence: All (C+O) -> C -> All
                if (outerRingActive)
                {
                    outerRingActive = false;
                    centerRingActive = true;
                }
                else
                {
                    centerRingActive = true;
                    outerRingActive = true;
                }
            }
            else if (hasI && hasO)
            {
                if (outerRingActive)
                {
                    outerRingActive = false;
                    innerRingActive = true;
                }
                else
                {
                    innerRingActive = true;
                    outerRingActive = true;
                }
            }
            else if (hasC && hasI)
            {
                if (innerRingActive)
                {
                    innerRingActive = false;
                    centerRingActive = true;
                }
                else
                {
                    centerRingActive = true;
                    innerRingActive = true;
                }
            }

            ApplyRingStates(updateUI: true);
        }

        #endregion

        #region KSP Lifecycle Overrides

        public override void OnLoad(ConfigNode node)
        {
            base.OnLoad(node);
            // Resolve layout counts in memory immediately so IPartMassModifier/IPartCostModifier
            // return exact clustered mass & cost even before OnStart (critical for TweakScale.OnStart!).
            ResolveLayoutSlotsInMemory();
        }

        public override void OnStart(StartState state)
        {
            base.OnStart(state);
            if (!HighLogic.LoadedSceneIsEditor && !HighLogic.LoadedSceneIsFlight)
            {
                enabled = false;
                return;
            }

            ClusterLayoutCatalog.EnsureInitialized();
            SoftInterop.EnsureInitialized();

            _shroudNames = ClusterGeometryBuilder.CollectShroudTransformNames(part);
            _hasGimbal = part.GetComponent<ModuleGimbal>() != null;
            Transform modelRoot = ClusterGeometryBuilder.FindModelRoot(part);
            bool hasExistingWrapper = modelRoot != null && modelRoot.Find(ClusterGeometryBuilder.SlotZeroName) != null;

            _adapters.CaptureBaselines(part, alreadyWrappedFromClone: hasExistingWrapper);

            ResolveLayoutSlotsInMemory();
            ConfigureUIControls();

            if (TotalEngineCount > 1 || hasExistingWrapper)
            {
                RebuildCluster(state, recalculateDragCubes: false, notifyB9: true, refreshPAW: false);
            }
            else
            {
                RecomputeSlotActiveArray();
                UpdateStatusString();
                UpdatePawVisibility(refreshWindow: false);
                enabled = false;
            }

            _started = true;
        }

        public override void OnStartFinished(StartState state)
        {
            base.OnStartFinished(state);
            if (!HighLogic.LoadedSceneIsEditor && !HighLogic.LoadedSceneIsFlight) return;

            if (TotalEngineCount > 1)
            {
                // Final reconciliation after all modules' Start() (ModuleWaterfallFX, B9PartSwitch, ModuleColorChanger, etc.)
                Transform modelRoot = ClusterGeometryBuilder.FindModelRoot(part);
                if (_slotRoots != null && _slotRoots.Length > 1)
                {
                    ClusterGeometryBuilder.SyncAllClonesFromSlotZero(_slotRoots);
                    _adapters.ApplyShroudState(part, modelRoot, _shroudNames, suppress: true);
                    _adapters.RebuildPerCloneAnimatorsAndConstraints(part, _slotRoots);
                    _adapters.BindColorChangers(part, _slotRoots, _layoutSlots, _slotActive);
                    _adapters.BindWaterfallEffects(part, _slotRoots, _slotActive, optimizeLights);
                    _adapters.ApplyStockParticleRingVisibility(_slotRoots, _slotActive);
                    BPNPTransformUtils.RefreshPartHighlighters(part);
                }

                _adapters.ApplyActiveScaling(_slotActive, TotalEngineCount, _activeEngineCount);

                if (HighLogic.LoadedSceneIsEditor)
                    ClusterAdapterState.NotifyTweakScaleMassCost(part);

                // Zero-CPU optimization: disable MonoBehaviour in Flight if this engine has no per-clone constraints or throttle anims!
                UpdateMonoBehaviourEnabledState();
            }
            else
            {
                // Ensure single-engine transform mappings exist so Vessel-Wide Differential Thrust can include Single (1) parts
                _adapters.RebuildEngineTransformMappings(part, null);
                enabled = false;
            }

            // Reconcile Differential Thrust & Gimbal axis coordination after all parts/modules finished OnStart
            if (HighLogic.LoadedSceneIsFlight)
            {
                if (diffThrustEnabled || savedGimbalMask >= 0)
                    NotifyVesselDiffThrustChanged();
                if (!diffThrustEnabled && savedGimbalMask >= 0)
                    ApplyDetectedAxisCoverage(false, false);
            }
            else if (HighLogic.LoadedSceneIsEditor)
            {
                if (diffThrustEnabled || savedGimbalMask >= 0)
                    EvaluateEditorAxisCoverageAndGimbal();
            }
        }

        private void LateUpdate()
        {
            // Only active when TotalEngineCount > 1 AND engine has per-clone constraints, throttle anims, or active ring glow cooldown/warmup.
            if (!_started || TotalEngineCount <= 1)
            {
                enabled = false;
                return;
            }

            _adapters.TickConstraintsAndMirrors(part.transform, _slotActive);

            if (_adapters.HasActiveRingGlowFade)
            {
                _adapters.TickRingGlowFades(part, _layoutSlots, _slotActive, Time.deltaTime);
                if (!_adapters.NeedsPerFrameUpdate)
                    enabled = false;
            }
        }

        public override void OnWasCopied(PartModule copyPartModule, bool asSymCounterpart)
        {
            base.OnWasCopied(copyPartModule, asSymCounterpart);
            if (copyPartModule is ModuleBPNPEngineCluster copy && copy.part != null)
            {
                copy._adapters.CopyBaselinesFrom(_adapters, copy.part);
                copy._autoDiameter = _autoDiameter;
                copy._autoDiameterMeasured = _autoDiameterMeasured;
            }
        }

        private void OnDestroy()
        {
            if (part != null)
                ClusterColorChangerGuard.SetIsolated(part, false);
            _adapters.RestoreSuppressedConstraintModules();
            var engines = _adapters.Engines;
            if (engines != null)
            {
                for (int i = 0; i < engines.Length; i++)
                {
                    if (engines[i]?.Engine != null)
                        DifferentialThrustRegistry.Remove(engines[i].Engine.GetInstanceID());
                }
            }
        }

        #endregion

        #region IPartMassModifier, IPartCostModifier, IModuleInfo

        public float GetModuleMass(float defaultMass, ModifierStagingSituation sit)
        {
            int n = TotalEngineCount;
            return n > 1 ? (n - 1) * defaultMass : 0f;
        }

        public ModifierChangeWhen GetModuleMassChangeWhen() => ModifierChangeWhen.CONSTANTLY;

        public float GetModuleCost(float defaultCost, ModifierStagingSituation sit)
        {
            int n = TotalEngineCount;
            return n > 1 ? (n - 1) * defaultCost : 0f;
        }

        public ModifierChangeWhen GetModuleCostChangeWhen() => ModifierChangeWhen.CONSTANTLY;

        public string GetModuleTitle() => "Universal Engine Cluster";

        public override string GetInfo()
        {
            return "Configurable multi-engine cluster (1 to 50 engines) with preset and custom multi-ring layouts, independent ring shutdown, and full Waterfall / TweakScale compatibility.";
        }

        public Callback<Rect> GetDrawModulePanelCallback() => null;

        public string GetPrimaryField() => "<b>Engine Cluster:</b> 1–50x (Multi-Ring + Diff. Thrust)";

        /// <summary>
        /// ITorqueProvider implementation for Stock SAS & MechJeb2 (O(1), zero allocations).
        /// Reports real physical Pitch (X) and Yaw (Z) torque from Differential Thrust; Roll (Y) is always 0
        /// so ModuleGimbal handles Roll cleanly without double-counting.
        /// </summary>
        public void GetPotentialTorque(out Vector3 pos, out Vector3 neg)
        {
            if (!diffThrustEnabled || !HighLogic.LoadedSceneIsFlight)
            {
                pos = Vector3.zero;
                neg = Vector3.zero;
                return;
            }
            pos = _cachedPosTorque;
            neg = _cachedNegTorque;
        }

        internal EngineBaseline[] GetEngineBaselines() => _adapters.Engines;

        internal void SetCachedTorque(Vector3 pos, Vector3 neg)
        {
            _cachedPosTorque = pos;
            _cachedNegTorque = neg;
        }

        internal void AddCachedTorque(Vector3 pos, Vector3 neg)
        {
            _cachedPosTorque += pos;
            _cachedNegTorque += neg;
        }

        internal void ApplyDetectedAxisCoverage(bool pitchCovered, bool yawCovered)
        {
            _pitchCoveredByDiff = pitchCovered;
            _yawCoveredByDiff = yawCovered;
            if (_hasGimbal)
            {
                ClusterAdapterState.ApplyGimbalAxisCoordination(
                    part,
                    diffThrustEnabled,
                    diffThrustGimbalRollOnly,
                    pitchCovered,
                    yawCovered,
                    ref savedGimbalMask);
            }
        }

        internal void ApplyDiffVisualFeedback(float[] slotFactors, int slotCount)
        {
            _adapters.ApplyWaterfallPlumeModulation(slotFactors, _slotActive, slotCount);
            _adapters.ApplyColorChangerDiffModulation(part, slotFactors, _slotActive, slotCount);
        }

        internal void ResetDiffVisualFeedback()
        {
            _adapters.ResetWaterfallPlumeModulation(_slotActive);
            _adapters.ResetColorChangerDiffModulation(part, _layoutSlots, _slotActive);
            UpdateMonoBehaviourEnabledState();
        }

        internal void ReapplyColorChangerStatesAfterPartMpb()
        {
            _adapters.ReapplyColorChangerStatesAfterPartMpb(part);
        }

        private void NotifyVesselDiffThrustChanged()
        {
            if (vessel == null || vessel.vesselModules == null) return;
            var vms = vessel.vesselModules;
            for (int i = 0; i < vms.Count; i++)
            {
                if (vms[i] is BPNPDifferentialThrustVesselModule diffVm)
                {
                    diffVm.NotifyConfigChanged();
                    return;
                }
            }
        }

        private void EvaluateEditorAxisCoverageAndGimbal()
        {
            if (!diffThrustEnabled)
            {
                ApplyDetectedAxisCoverage(false, false);
                return;
            }

            Transform refTf = (EditorLogic.RootPart != null && EditorLogic.RootPart.transform != null)
                ? EditorLogic.RootPart.transform
                : part.transform;

            // Compute rough editor centroid of participating thrust transforms as CoM proxy
            Vector3 sumPos = Vector3.zero;
            int totalPts = 0;
            float lx = 0f, lz = 0f;

            var shipParts = (diffThrustVesselWide && EditorLogic.fetch != null && EditorLogic.fetch.ship != null)
                ? EditorLogic.fetch.ship.Parts
                : null;

            if (shipParts != null && shipParts.Count > 0)
            {
                for (int p = 0; p < shipParts.Count; p++)
                {
                    Part sp = shipParts[p];
                    if (sp == null) continue;
                    var uec = sp.FindModuleImplementing<ModuleBPNPEngineCluster>();
                    if (uec == null || !uec.diffThrustEnabled || !uec.diffThrustVesselWide) continue;
                    AccumulateThrustTransformCentroid(uec, refTf, ref sumPos, ref totalPts);
                }

                Vector3 center = totalPts > 0 ? (sumPos / totalPts) : Vector3.zero;
                for (int p = 0; p < shipParts.Count; p++)
                {
                    Part sp = shipParts[p];
                    if (sp == null) continue;
                    var uec = sp.FindModuleImplementing<ModuleBPNPEngineCluster>();
                    if (uec == null || !uec.diffThrustEnabled || !uec.diffThrustVesselWide) continue;
                    AccumulateThrustTransformLeverArms(uec, refTf, center, ref lx, ref lz);
                }
            }
            else
            {
                AccumulateThrustTransformCentroid(this, refTf, ref sumPos, ref totalPts);
                Vector3 center = totalPts > 0 ? (sumPos / totalPts) : Vector3.zero;
                AccumulateThrustTransformLeverArms(this, refTf, center, ref lx, ref lz);
            }

            DifferentialThrustMath.EvaluateAxisCoverage(
                lx, lz, diffThrustPitch, diffThrustYaw,
                out bool pitchCov, out bool yawCov);
            ApplyDetectedAxisCoverage(pitchCov, yawCov);
        }

        private static void AccumulateThrustTransformCentroid(
            ModuleBPNPEngineCluster uec, Transform refTf, ref Vector3 sumPos, ref int count)
        {
            var baselines = uec._adapters.Engines;
            if (baselines == null) return;
            for (int e = 0; e < baselines.Length; e++)
            {
                ModuleEngines eng = baselines[e]?.Engine;
                if (eng == null || eng.thrustTransforms == null) continue;
                for (int k = 0; k < eng.thrustTransforms.Count; k++)
                {
                    Transform tt = eng.thrustTransforms[k];
                    if (tt == null) continue;
                    sumPos += refTf.InverseTransformPoint(tt.position);
                    count++;
                }
            }
        }

        private static void AccumulateThrustTransformLeverArms(
            ModuleBPNPEngineCluster uec, Transform refTf, Vector3 localCenter, ref float lx, ref float lz)
        {
            var baselines = uec._adapters.Engines;
            if (baselines == null) return;
            for (int e = 0; e < baselines.Length; e++)
            {
                ModuleEngines eng = baselines[e]?.Engine;
                if (eng == null || eng.thrustTransforms == null) continue;
                for (int k = 0; k < eng.thrustTransforms.Count; k++)
                {
                    Transform tt = eng.thrustTransforms[k];
                    if (tt == null) continue;
                    DifferentialThrustMath.ComputeUnitPitchYawTorque(refTf, localCenter, tt, out float tx, out float tz);
                    float ax = tx < 0f ? -tx : tx;
                    float az = tz < 0f ? -tz : tz;
                    if (ax > lx) lx = ax;
                    if (az > lz) lz = az;
                }
            }
        }

        #endregion

        #region Harmony Interop Callbacks

        public void OnBeforeExternalModuleChange()
        {
            if (!_started || !_adapters.BaselinesCaptured) return;
            _adapters.BeginExternalChange();
        }

        public void OnAfterTweakScaleChanged()
        {
            if (!_started || !_adapters.BaselinesCaptured) return;
            if (_adapters.EndExternalChangeAndCapture())
                _adapters.ApplyActiveScaling(_slotActive, TotalEngineCount, _activeEngineCount);
        }

        public void OnAfterB9SubtypeChanged()
        {
            if (!_started || !_adapters.BaselinesCaptured) return;
            if (!_adapters.EndExternalChangeAndCapture()) return;

            if (TotalEngineCount > 1 && _slotRoots != null && _slotRoots.Length > 1)
            {
                ClusterGeometryBuilder.SyncAllClonesFromSlotZero(_slotRoots);
                Transform modelRoot = ClusterGeometryBuilder.FindModelRoot(part);
                _adapters.ApplyShroudState(part, modelRoot, _shroudNames, suppress: true);

                // Re-measure diameter in case user switched compact vs boattail mount
                _autoDiameterMeasured = false;
                EnsureAutoDiameterMeasured();
                RepositionSlotsOnly();
            }

            _adapters.ApplyActiveScaling(_slotActive, TotalEngineCount, _activeEngineCount);
            if (HighLogic.LoadedSceneIsEditor)
                ClusterAdapterState.NotifyTweakScaleMassCost(part);
        }

        public void OnAfterPartVariantRefreshed()
        {
            if (!_started || TotalEngineCount <= 1 || _slotRoots == null || _slotRoots.Length <= 1) return;

            ClusterGeometryBuilder.SyncAllClonesFromSlotZero(_slotRoots);
            Transform modelRoot = ClusterGeometryBuilder.FindModelRoot(part);
            _adapters.ApplyShroudState(part, modelRoot, _shroudNames, suppress: true);

            _autoDiameterMeasured = false;
            EnsureAutoDiameterMeasured();
            RepositionSlotsOnly();
        }

        public void OnAfterWaterfallInitialized()
        {
            if (!_started || TotalEngineCount <= 1 || _slotRoots == null || _slotRoots.Length <= 1) return;
            _adapters.BindWaterfallEffects(part, _slotRoots, _slotActive, optimizeLights);
        }

        internal void OnAfterColorChangerStarted()
        {
            if (!_started || TotalEngineCount <= 1 || _slotRoots == null || _slotRoots.Length <= 1) return;
            _adapters.BindColorChangers(part, _slotRoots, _layoutSlots, _slotActive);
            UpdateMonoBehaviourEnabledState();
        }

        internal bool CanActivateEngine()
        {
            return TotalEngineCount <= 1 || _activeEngineCount > 0;
        }

        #endregion

        #region Core Rebuild, Reposition & Ring Logic

        private void ResolveLayoutSlotsInMemory()
        {
            ClusterLayoutCatalog.EnsureInitialized();

            if (customRingMode)
            {
                int c = Mathf.RoundToInt(centerRingCount);
                int i = Mathf.RoundToInt(innerRingCount);
                int o = Mathf.RoundToInt(outerRingCount);
                if (c + i + o <= 0)
                {
                    c = 1;
                    centerRingCount = 1f;
                }
                _layoutSlots = ClusterLayoutCatalog.BuildCustomMultiRing(c, i, o, innerRadiusMult, outerRadiusMult);
            }
            else
            {
                ClusterLayoutPreset preset = ClusterLayoutCatalog.GetPreset(layoutPresetId);
                layoutPresetId = preset.Id;
                _layoutSlots = preset.Slots;
            }

            int gc = 0, gi = 0, go = 0;
            for (int k = 0; k < _layoutSlots.Length; k++)
            {
                switch (_layoutSlots[k].Group)
                {
                    case EngineRingGroup.Center: gc++; break;
                    case EngineRingGroup.Inner: gi++; break;
                    case EngineRingGroup.Outer: go++; break;
                }
            }
            _groupCenterCount = gc;
            _groupInnerCount = gi;
            _groupOuterCount = go;

            // If layout has only 1 populated group, ensure that group is always active
            if (CountPopulatedGroups() <= 1)
            {
                centerRingActive = true;
                innerRingActive = true;
                outerRingActive = true;
            }

            RecomputeSlotActiveArray();
        }

        private int CountPopulatedGroups()
        {
            int groups = 0;
            if (_groupCenterCount > 0) groups++;
            if (_groupInnerCount > 0) groups++;
            if (_groupOuterCount > 0) groups++;
            return groups;
        }

        private void RecomputeSlotActiveArray()
        {
            int n = TotalEngineCount;
            if (_slotActive == null || _slotActive.Length != n)
                _slotActive = new bool[n];

            int active = 0;
            for (int i = 0; i < n; i++)
            {
                bool on;
                switch (_layoutSlots[i].Group)
                {
                    case EngineRingGroup.Center: on = centerRingActive; break;
                    case EngineRingGroup.Inner: on = innerRingActive; break;
                    default: on = outerRingActive; break;
                }
                _slotActive[i] = on;
                if (on) active++;
            }
            _activeEngineCount = active;
        }

        private void EnsureAutoDiameterMeasured()
        {
            if (diameterOverride > 0.05f)
            {
                _autoDiameter = diameterOverride;
                _autoDiameterMeasured = true;
                return;
            }

            if (_autoDiameterMeasured) return;

            Transform modelRoot = ClusterGeometryBuilder.FindModelRoot(part);
            Transform measureRoot = (modelRoot != null ? modelRoot.Find(ClusterGeometryBuilder.SlotZeroName) : null) ?? modelRoot;
            _autoDiameter = ClusterGeometryBuilder.MeasureAutoDiameter(part, measureRoot, _shroudNames);
            _autoDiameterMeasured = true;
        }

        private void RebuildCluster(StartState state, bool recalculateDragCubes, bool notifyB9, bool refreshPAW)
        {
            ResolveLayoutSlotsInMemory();
            Transform modelRoot = ClusterGeometryBuilder.FindModelRoot(part);
            if (modelRoot == null) return;

            int n = TotalEngineCount;
            if (_slotLocalXZ.Length != n)
                _slotLocalXZ = new Vector2[n];

            if (n <= 1)
            {
                ClusterGeometryBuilder.UnwrapToSingle(modelRoot);
                _slotRoots = null;
                _slotLocalXZ[0] = Vector2.zero;

                _adapters.RestoreSuppressedConstraintModules();
                _adapters.Constraints = Array.Empty<FlatConstraint>();
                _adapters.ThrottleMirrors = Array.Empty<ThrottleAnimMirror>();
                _adapters.WaterfallBindings = Array.Empty<WaterfallSlotBinding>();
                _adapters.ColorChangers = Array.Empty<ColorChangerBinding>();

                _adapters.ApplyShroudState(part, modelRoot, _shroudNames, suppress: false);
                _adapters.RebuildEngineTransformMappings(part, null);
                _adapters.ApplyActiveScaling(_slotActive, 1, 1);
                ClusterAdapterState.ReinitGimbals(part, state);
                ClusterAdapterState.RefreshVisualModules(part, notifyB9);
            }
            else
            {
                EnsureAutoDiameterMeasured();
                _slotRoots = ClusterGeometryBuilder.RebuildSlots(part, modelRoot, n);
                ClusterGeometryBuilder.PositionSlots(
                    _slotRoots, _layoutSlots, _autoDiameter, spacingMult, rotationDeg, verticalOffset, radialYaw, _slotLocalXZ);

                ClusterGeometryBuilder.ApplyColliderOptimization(_slotRoots, _layoutSlots, optimizeColliders);
                _adapters.ApplyShroudState(part, modelRoot, _shroudNames, suppress: true);

                _adapters.RebuildEngineTransformMappings(part, _slotRoots);
                _adapters.ApplyActiveScaling(_slotActive, n, _activeEngineCount);
                ClusterAdapterState.ReinitGimbals(part, state);
                ClusterAdapterState.RefreshVisualModules(part, notifyB9);
                _adapters.RebuildPerCloneAnimatorsAndConstraints(part, _slotRoots);
            }

            if (recalculateDragCubes && part.DragCubes != null)
                part.DragCubes.ForceUpdate(true, true, false);

            BPNPTransformUtils.RefreshPartHighlighters(part);

            if (HighLogic.LoadedSceneIsEditor)
            {
                ClusterAdapterState.NotifyTweakScaleMassCost(part);
                if (diffThrustEnabled || savedGimbalMask >= 0)
                    EvaluateEditorAxisCoverageAndGimbal();
            }
            else if (HighLogic.LoadedSceneIsFlight && (diffThrustEnabled || savedGimbalMask >= 0))
            {
                NotifyVesselDiffThrustChanged();
            }

            UpdateStatusString();
            UpdatePawVisibility(refreshWindow: refreshPAW);
            UpdateMonoBehaviourEnabledState();
        }

        private void RepositionSlotsOnly()
        {
            if (TotalEngineCount <= 1 || _slotRoots == null) return;
            EnsureAutoDiameterMeasured();
            ClusterGeometryBuilder.PositionSlots(
                _slotRoots, _layoutSlots, _autoDiameter, spacingMult, rotationDeg, verticalOffset, radialYaw, _slotLocalXZ);
        }

        private void ApplyRingStates(bool updateUI)
        {
            RecomputeSlotActiveArray();
            _adapters.ApplyActiveScaling(_slotActive, TotalEngineCount, _activeEngineCount);

            if (HighLogic.LoadedSceneIsFlight)
            {
                _adapters.ApplyWaterfallRingVisibilityAndLights(TotalEngineCount, _slotActive, optimizeLights);
                _adapters.ApplyColorChangerRingStates(part, _layoutSlots, _slotActive, immediate: false);
                _adapters.ApplyStockParticleRingVisibility(_slotRoots, _slotActive);
                UpdateMonoBehaviourEnabledState();

                // If user disabled every single ring while burning, shut down engines cleanly
                if (_activeEngineCount == 0)
                {
                    for (int i = 0; i < _adapters.Engines.Length; i++)
                    {
                        ModuleEngines eng = _adapters.Engines[i].Engine;
                        if (eng != null && eng.EngineIgnited)
                            eng.Shutdown();
                    }
                }

                if (diffThrustEnabled)
                    NotifyVesselDiffThrustChanged();
            }

            UpdateStatusString();
            if (updateUI)
                UpdatePawVisibility(refreshWindow: false);
        }

        private void UpdateMonoBehaviourEnabledState()
        {
            enabled = (TotalEngineCount > 1) && _adapters.NeedsPerFrameUpdate;
        }

        private void UpdateStatusString()
        {
            int total = TotalEngineCount;
            if (total <= 1)
            {
                clusterStatusDisplay = "Single (1)";
                return;
            }

            string breakdown;
            if (_groupCenterCount > 0 && _groupInnerCount > 0 && _groupOuterCount > 0)
                breakdown = $"{_groupCenterCount}C+{_groupInnerCount}I+{_groupOuterCount}O";
            else if (_groupCenterCount > 0 && _groupOuterCount > 0)
                breakdown = $"{_groupCenterCount}C+{_groupOuterCount}O";
            else if (_groupCenterCount > 0 && _groupInnerCount > 0)
                breakdown = $"{_groupCenterCount}C+{_groupInnerCount}I";
            else if (_groupInnerCount > 0 && _groupOuterCount > 0)
                breakdown = $"{_groupInnerCount}I+{_groupOuterCount}O";
            else
                breakdown = $"{total}";

            clusterStatusDisplay = _activeEngineCount == total
                ? $"{total}x ({breakdown})"
                : $"{total}x ({breakdown}) | On: {_activeEngineCount}";
        }

        #endregion

        #region PAW Setup & Symmetry Callbacks

        private void ConfigureUIControls()
        {
            // Populate preset options from ClusterLayoutCatalog
            if (Fields[nameof(layoutPresetId)].uiControlEditor is UI_ChooseOption opt)
            {
                opt.options = ClusterLayoutCatalog.PresetIds;
                opt.display = ClusterLayoutCatalog.PresetDisplayNames;
            }

            HookEditorField(nameof(customRingMode), OnModeChanged);
            HookEditorField(nameof(layoutPresetId), OnLayoutChanged);
            HookEditorField(nameof(centerRingCount), OnCustomCountChanged);
            HookEditorField(nameof(innerRingCount), OnCustomCountChanged);
            HookEditorField(nameof(outerRingCount), OnCustomCountChanged);
            HookEditorField(nameof(innerRadiusMult), OnCustomRadiusChanged);
            HookEditorField(nameof(outerRadiusMult), OnCustomRadiusChanged);
            HookEditorField(nameof(spacingMult), OnTransformSliderChanged);
            HookEditorField(nameof(rotationDeg), OnTransformSliderChanged);
            HookEditorField(nameof(verticalOffset), OnTransformSliderChanged);
            HookEditorField(nameof(radialYaw), OnTransformSliderChanged);
            HookEditorField(nameof(optimizeLights), OnOptimizeLightsChanged);
            HookEditorField(nameof(optimizeColliders), OnOptimizeCollidersChanged);

            HookAllSceneField(nameof(centerRingActive), OnRingToggleChanged);
            HookAllSceneField(nameof(innerRingActive), OnRingToggleChanged);
            HookAllSceneField(nameof(outerRingActive), OnRingToggleChanged);

            HookAllSceneField(nameof(diffThrustEnabled), OnDiffThrustToggleChanged);
            HookAllSceneField(nameof(diffThrustMinFloorPct), OnDiffThrustParamChanged);
            HookAllSceneField(nameof(diffThrustVesselWide), OnDiffThrustParamChanged);
            HookAllSceneField(nameof(diffThrustGimbalRollOnly), OnDiffThrustParamChanged);
            HookAllSceneField(nameof(diffThrustPitch), OnDiffThrustParamChanged);
            HookAllSceneField(nameof(diffThrustYaw), OnDiffThrustParamChanged);
            HookAllSceneField(nameof(diffThrustResponseSpeed), OnDiffThrustParamChanged);
            HookAllSceneField(nameof(diffThrustPlumeVisual), OnDiffThrustParamChanged);
        }

        private void HookEditorField(string fieldName, Callback<BaseField, object> callback)
        {
            BaseField fld = Fields[fieldName];
            if (fld != null && fld.uiControlEditor != null)
                fld.uiControlEditor.onFieldChanged = callback;
        }

        private void HookAllSceneField(string fieldName, Callback<BaseField, object> callback)
        {
            BaseField fld = Fields[fieldName];
            if (fld == null) return;
            if (fld.uiControlEditor != null) fld.uiControlEditor.onFieldChanged = callback;
            if (fld.uiControlFlight != null) fld.uiControlFlight.onFieldChanged = callback;
        }

        private void UpdatePawVisibility(bool refreshWindow)
        {
            int n = TotalEngineCount;
            bool isCluster = n > 1;
            int popGroups = CountPopulatedGroups();
            bool hasMultiRing = isCluster && popGroups >= 2;

            SetFieldVisibility(nameof(layoutPresetId), !customRingMode, false);
            SetFieldVisibility(nameof(clusterStatusDisplay), isCluster, isCluster);

            // Custom ring controls (Editor only)
            SetFieldVisibility(nameof(centerRingCount), customRingMode, false);
            SetFieldVisibility(nameof(innerRingCount), customRingMode, false);
            SetFieldVisibility(nameof(outerRingCount), customRingMode, false);
            SetFieldVisibility(nameof(innerRadiusMult), customRingMode && Mathf.RoundToInt(innerRingCount) > 0, false);
            SetFieldVisibility(nameof(outerRadiusMult), customRingMode && Mathf.RoundToInt(outerRingCount) > 0, false);

            // Geometry & optimization controls (Editor only, hidden when Single)
            SetFieldVisibility(nameof(spacingMult), isCluster, false);
            SetFieldVisibility(nameof(rotationDeg), isCluster, false);
            SetFieldVisibility(nameof(verticalOffset), isCluster, false);
            SetFieldVisibility(nameof(radialYaw), isCluster, false);
            SetFieldVisibility(nameof(optimizeLights), n > 4, false);
            SetFieldVisibility(nameof(optimizeColliders), n > 8, false);

            // Ring toggles (Editor & Flight when >= 2 populated ring groups)
            SetFieldVisibility(nameof(centerRingActive), hasMultiRing && _groupCenterCount > 0, hasMultiRing && _groupCenterCount > 0);
            SetFieldVisibility(nameof(innerRingActive), hasMultiRing && _groupInnerCount > 0, hasMultiRing && _groupInnerCount > 0);
            SetFieldVisibility(nameof(outerRingActive), hasMultiRing && _groupOuterCount > 0, hasMultiRing && _groupOuterCount > 0);

            if (Fields[nameof(centerRingActive)] != null)
                Fields[nameof(centerRingActive)].guiName = $"Center Group ({_groupCenterCount})";
            if (Fields[nameof(innerRingActive)] != null)
                Fields[nameof(innerRingActive)].guiName = $"Inner Ring ({_groupInnerCount})";
            if (Fields[nameof(outerRingActive)] != null)
                Fields[nameof(outerRingActive)].guiName = $"Outer Ring ({_groupOuterCount})";

            BaseEvent stepEvt = Events[nameof(StepDownRingsEvent)];
            if (stepEvt != null)
            {
                stepEvt.guiActiveEditor = hasMultiRing;
                stepEvt.guiActive = hasMultiRing;
            }

            BaseEvent allEvt = Events[nameof(EnableAllRingsEvent)];
            if (allEvt != null)
            {
                bool anyOff = hasMultiRing && _activeEngineCount < n;
                allEvt.guiActiveEditor = anyOff;
                allEvt.guiActive = anyOff;
            }

            // Differential Thrust controls (only expanded when Diff. Thrust is ON so PAW stays ultra-clean)
            bool dtOn = diffThrustEnabled;
            SetFieldVisibility(nameof(diffThrustEnabled), true, true);
            SetFieldVisibility(nameof(diffThrustMinFloorPct), dtOn, dtOn);
            SetFieldVisibility(nameof(diffThrustVesselWide), dtOn, dtOn);
            SetFieldVisibility(nameof(diffThrustGimbalRollOnly), dtOn && _hasGimbal, dtOn && _hasGimbal);
            SetFieldVisibility(nameof(diffThrustPitch), dtOn, dtOn);
            SetFieldVisibility(nameof(diffThrustYaw), dtOn, dtOn);
            SetFieldVisibility(nameof(diffThrustResponseSpeed), dtOn, dtOn);
            SetFieldVisibility(nameof(diffThrustPlumeVisual), dtOn && isCluster, dtOn && isCluster);

            if (refreshWindow)
                MonoUtilities.RefreshPartContextWindow(part);
        }

        private void SetFieldVisibility(string fieldName, bool editor, bool flight)
        {
            BaseField fld = Fields[fieldName];
            if (fld == null) return;
            fld.guiActiveEditor = editor;
            fld.guiActive = flight;
        }

        private void OnModeChanged(BaseField field, object oldValue)
        {
            if (_suppressCallbacks) return;
            bool mode = customRingMode;
            ApplyToSelfAndSymmetry(m =>
            {
                m.customRingMode = mode;
                if (mode && m.TotalEngineCount > 1)
                {
                    // Pre-seed custom ring counts from current preset for effortless tweaking!
                    m.centerRingCount = Mathf.Clamp(m._groupCenterCount, 0, ClusterLayoutCatalog.MaxCustomCenter);
                    m.innerRingCount = Mathf.Clamp(m._groupInnerCount, 0, ClusterLayoutCatalog.MaxCustomInner);
                    m.outerRingCount = Mathf.Clamp(m._groupOuterCount, 0, ClusterLayoutCatalog.MaxCustomOuter);
                }
                m.RebuildCluster(StartState.Editor, recalculateDragCubes: true, notifyB9: true, refreshPAW: true);
            });
            NotifyShipOrVesselChanged();
        }

        private void OnLayoutChanged(BaseField field, object oldValue)
        {
            if (_suppressCallbacks) return;
            string preset = layoutPresetId;
            ApplyToSelfAndSymmetry(m =>
            {
                m.layoutPresetId = preset;
                m.centerRingActive = true;
                m.innerRingActive = true;
                m.outerRingActive = true;
                m.RebuildCluster(StartState.Editor, recalculateDragCubes: true, notifyB9: true, refreshPAW: true);
            });
            NotifyShipOrVesselChanged();
        }

        private void OnCustomCountChanged(BaseField field, object oldValue)
        {
            if (_suppressCallbacks) return;
            float c = centerRingCount;
            float i = innerRingCount;
            float o = outerRingCount;
            ApplyToSelfAndSymmetry(m =>
            {
                m.centerRingCount = c;
                m.innerRingCount = i;
                m.outerRingCount = o;
                m.RebuildCluster(StartState.Editor, recalculateDragCubes: true, notifyB9: true, refreshPAW: true);
            });
            NotifyShipOrVesselChanged();
        }

        private void OnCustomRadiusChanged(BaseField field, object oldValue)
        {
            if (_suppressCallbacks) return;
            float ir = innerRadiusMult;
            float orr = outerRadiusMult;
            ApplyToSelfAndSymmetry(m =>
            {
                m.innerRadiusMult = ir;
                m.outerRadiusMult = orr;
                m.ResolveLayoutSlotsInMemory();
                m.RepositionSlotsOnly();
            });
            NotifyShipOrVesselChanged();
        }

        private void OnTransformSliderChanged(BaseField field, object oldValue)
        {
            if (_suppressCallbacks) return;
            float sp = spacingMult;
            float rot = rotationDeg;
            float vo = verticalOffset;
            bool ry = radialYaw;
            ApplyToSelfAndSymmetry(m =>
            {
                m.spacingMult = sp;
                m.rotationDeg = rot;
                m.verticalOffset = vo;
                m.radialYaw = ry;
                m.RepositionSlotsOnly();
                if (m.diffThrustEnabled)
                    m.EvaluateEditorAxisCoverageAndGimbal();
            });
            NotifyShipOrVesselChanged();
        }

        private void OnOptimizeLightsChanged(BaseField field, object oldValue)
        {
            if (_suppressCallbacks) return;
            bool opt = optimizeLights;
            ApplyToSelfAndSymmetry(m =>
            {
                m.optimizeLights = opt;
                if (HighLogic.LoadedSceneIsFlight)
                    m._adapters.ApplyWaterfallRingVisibilityAndLights(m.TotalEngineCount, m._slotActive, opt);
            });
        }

        private void OnOptimizeCollidersChanged(BaseField field, object oldValue)
        {
            if (_suppressCallbacks) return;
            bool opt = optimizeColliders;
            ApplyToSelfAndSymmetry(m =>
            {
                m.optimizeColliders = opt;
                if (m._slotRoots != null)
                    ClusterGeometryBuilder.ApplyColliderOptimization(m._slotRoots, m._layoutSlots, opt);
            });
        }

        private void OnRingToggleChanged(BaseField field, object oldValue)
        {
            if (_suppressCallbacks) return;
            bool c = centerRingActive;
            bool i = innerRingActive;
            bool o = outerRingActive;

            if (HighLogic.LoadedSceneIsEditor)
            {
                ApplyToSelfAndSymmetry(m =>
                {
                    m.centerRingActive = c;
                    m.innerRingActive = i;
                    m.outerRingActive = o;
                    m.ApplyRingStates(updateUI: true);
                });
            }
            else
            {
                ApplyRingStates(updateUI: true);
            }
            NotifyShipOrVesselChanged();
        }

        private void OnDiffThrustToggleChanged(BaseField field, object oldValue)
        {
            if (_suppressCallbacks) return;
            OnDiffThrustSettingsUpdated(refreshPAW: true);
        }

        private void OnDiffThrustParamChanged(BaseField field, object oldValue)
        {
            if (_suppressCallbacks) return;
            OnDiffThrustSettingsUpdated(refreshPAW: false);
        }

        private void OnDiffThrustSettingsUpdated(bool refreshPAW)
        {
            bool en = diffThrustEnabled;
            float fl = diffThrustMinFloorPct;
            bool vw = diffThrustVesselWide;
            bool gr = diffThrustGimbalRollOnly;
            bool dp = diffThrustPitch;
            bool dy = diffThrustYaw;
            float rs = diffThrustResponseSpeed;
            bool pv = diffThrustPlumeVisual;

            if (HighLogic.LoadedSceneIsEditor)
            {
                ApplyToSelfAndSymmetry(m =>
                {
                    m.diffThrustEnabled = en;
                    m.diffThrustMinFloorPct = fl;
                    m.diffThrustVesselWide = vw;
                    m.diffThrustGimbalRollOnly = gr;
                    m.diffThrustPitch = dp;
                    m.diffThrustYaw = dy;
                    m.diffThrustResponseSpeed = rs;
                    m.diffThrustPlumeVisual = pv;
                    m.UpdatePawVisibility(refreshWindow: refreshPAW);
                });

                // Re-evaluate editor axis coverage across all Vessel-Wide parts in the craft
                if (EditorLogic.fetch != null && EditorLogic.fetch.ship != null)
                {
                    var shipParts = EditorLogic.fetch.ship.Parts;
                    for (int i = 0; i < shipParts.Count; i++)
                    {
                        var uec = shipParts[i]?.FindModuleImplementing<ModuleBPNPEngineCluster>();
                        if (uec != null && (uec.diffThrustEnabled || uec.savedGimbalMask >= 0))
                            uec.EvaluateEditorAxisCoverageAndGimbal();
                    }
                }
                else
                {
                    EvaluateEditorAxisCoverageAndGimbal();
                }
            }
            else if (HighLogic.LoadedSceneIsFlight)
            {
                if (!en)
                {
                    _cachedPosTorque = Vector3.zero;
                    _cachedNegTorque = Vector3.zero;
                    ApplyDetectedAxisCoverage(false, false);
                    ResetDiffVisualFeedback();
                }
                else if (!pv)
                {
                    ResetDiffVisualFeedback();
                }
                UpdatePawVisibility(refreshWindow: refreshPAW);
                NotifyVesselDiffThrustChanged();
            }

            NotifyShipOrVesselChanged();
        }

        private void ApplyToSelfAndSymmetry(Action<ModuleBPNPEngineCluster> action)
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
                        ModuleBPNPEngineCluster other = sym.FindModuleImplementing<ModuleBPNPEngineCluster>();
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

        private void NotifyShipOrVesselChanged()
        {
            if (HighLogic.LoadedSceneIsEditor && EditorLogic.fetch != null && EditorLogic.fetch.ship != null)
            {
                GameEvents.onEditorShipModified.Fire(EditorLogic.fetch.ship);
            }
            else if (HighLogic.LoadedSceneIsFlight && vessel != null)
            {
                GameEvents.onVesselWasModified.Fire(vessel);
            }
        }

        #endregion
    }
}
