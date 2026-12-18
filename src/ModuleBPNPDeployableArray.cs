using System;
using System.Collections.Generic;
using UnityEngine;

namespace BestPartIsNoPart
{
    /// <summary>
    /// Zero-GC O(1) registry linking active ModuleDeployablePart instances to their sibling
    /// ModuleBPNPDeployableArray so Harmony postfixes (Extend, Retract, breakPanels,
    /// CalculateTrackingLOS) run in ~0.3 ns when no deployable arrays are active.
    /// </summary>
    internal static class DeployableArrayRegistry
    {
        public static bool HasActiveArrays;
        public static bool HasActiveSolarArrays;

        private static readonly Dictionary<int, ModuleBPNPDeployableArray> ByDeployPartId =
            new Dictionary<int, ModuleBPNPDeployableArray>(16);
        private static int _solarCount;

        public static void Register(int deployPartInstanceId, ModuleBPNPDeployableArray mod, bool isSolar)
        {
            if (mod == null) return;
            if (!ByDeployPartId.ContainsKey(deployPartInstanceId))
            {
                ByDeployPartId[deployPartInstanceId] = mod;
                if (isSolar) _solarCount++;
            }
            else
            {
                ByDeployPartId[deployPartInstanceId] = mod;
            }
            HasActiveArrays = ByDeployPartId.Count > 0;
            HasActiveSolarArrays = _solarCount > 0;
        }

        public static void Unregister(int deployPartInstanceId, bool isSolar)
        {
            if (ByDeployPartId.Remove(deployPartInstanceId) && isSolar && _solarCount > 0)
                _solarCount--;
            HasActiveArrays = ByDeployPartId.Count > 0;
            HasActiveSolarArrays = _solarCount > 0;
        }

        public static bool TryGet(int deployPartInstanceId, out ModuleBPNPDeployableArray mod) =>
            ByDeployPartId.TryGetValue(deployPartInstanceId, out mod);
    }

    /// <summary>
    /// Universal Deployable Solar Panel &amp; Radiator Array PartModule (Phase 2, v2.2.0).
    /// Consolidates 2x-8x identical solar panels or deployable radiators (Linear Line with optional
    /// Mirrored Pair, or Radial Ring) into a single Part:
    ///   - Synchronized deploy/retract Animation across all clones (active only while animating)
    ///   - Exact sun-tracking / radiator edge-on tracking: flat localRotation copy for same-orientation
    ///     clones and exact per-slot yaw tracking for Radial Ring / Mirrored Pair clones
    ///   - Throttled 2 Hz (0.5 s) multi-point sun occlusion sampling with Slot-0 occlusion override
    ///   - TweakScale, B9PartSwitch, ModulePartVariants, SystemHeat, and KopernicusSolarPanel interop
    ///   - Breakable panel sync and automatic MonoBehaviour sleep (0.000 ms) whenever idle/retracted/broken
    /// </summary>
    public sealed class ModuleBPNPDeployableArray : PartModule, IPartMassModifier, IPartCostModifier, IModuleInfo, IBPNPInteropTarget
    {
        private const string GroupId = "BPNP_DeployableArray";
        private const string GroupTitle = "Deployable Array";
        private const string SlotPrefix = "BPNP_DEP_";
        private const float OcclusionIntervalSec = 0.5f;
        private const float PivotAngleEpsilonDeg = 0.15f;
        private const float MaxOcclusionRayDist = 10000f;

        private static readonly string[] ModeOptions = { "Linear", "Radial" };
        private static readonly string[] ModeDisplays = { "Linear Line", "Radial Ring" };
        private static readonly string[] AxisOptions = { "Auto", "ParentY", "ParentX", "ParentZ" };
        private static readonly string[] AxisDisplays = { "Auto (Parent Y)", "Parent Y", "Parent X", "Parent Z" };

        #region Persistent Fields

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = true, guiName = "Panel Count",
            guiFormat = "F0",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_FloatRange(minValue = 1f, maxValue = 8f, stepIncrement = 1f, scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public float panelCount = 1f;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Array Mode",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_ChooseOption(options = new[] { "Linear", "Radial" },
            display = new[] { "Linear Line", "Radial Ring" },
            scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public string arrayModeOpt = "Linear";

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Spacing",
            guiUnits = "m", guiFormat = "F2",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_FloatRange(minValue = 0.2f, maxValue = 30f, stepIncrement = 0.05f, scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public float spacing = 2.0f;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Mirrored Pair",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_Toggle(disabledText = "Single Side", enabledText = "Both Sides", scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public bool mirroredPair = false;

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Axis",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_ChooseOption(options = new[] { "Auto", "ParentY", "ParentX", "ParentZ" },
            display = new[] { "Auto (Parent Y)", "Parent Y", "Parent X", "Parent Z" },
            scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public string axisMode = "Auto";

        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = false, guiName = "Radius Offset",
            guiUnits = "m", guiFormat = "F2",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        [UI_FloatRange(minValue = -5.0f, maxValue = 5.0f, stepIncrement = 0.02f, scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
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

        [KSPField(isPersistant = false, guiActive = false, guiActiveEditor = false, guiName = "Array",
            groupName = GroupId, groupDisplayName = GroupTitle, groupStartCollapsed = false)]
        public string arrayStatusDisplay = string.Empty;

        // Persisted part-local geometry so Flight & .craft reload are 100% deterministic
        [KSPField(isPersistant = true)]
        public bool hasCachedAxis = false;

        [KSPField(isPersistant = true)]
        public Vector3 cachedAxisOriginLocal = new Vector3(0f, 0f, -0.625f);

        [KSPField(isPersistant = true)]
        public Vector3 cachedAxisDirLocal = Vector3.up;

        [KSPField(isPersistant = true)]
        public bool hasAutoSpacing = false;

        [KSPField(isPersistant = true)]
        public int appliedResourceFactor = 1;

        [KSPField(isPersistant = true)]
        public double savedKopernicusBaseRate = -1.0;

        #endregion

        #region Runtime State

        private readonly BPNPPassiveScaler _scaler = new BPNPPassiveScaler();

        private ModuleDeployablePart _deployPart;
        private ModuleDeployableSolarPanel _solarPanel;
        private PartModule _kopernicusSolar;
        private bool _kopernicusActive;
        private bool _isEligible;
        private bool _registered;
        private int _registeredDeployId;

        // Solar baseline tracking (re-entrant safe against TweakScale/B9)
        private bool _solarBaselineCaptured;
        private float _baseChargeRate;
        private double[] _baseSolarOutputRates = Array.Empty<double>();
        private float _baseOrigEffMult = 1f;
        private double _baseKopernicusRate;
        private int _externalSolarDepth;
        private int _appliedStockSolarFactor = 1;
        private int _planetLayerMask;
        private int _defaultLayerMask;

        // Slot geometry & per-clone cached animation/pivot/raycast bindings (flat arrays -> zero GC)
        private Transform[] _slotRoots;
        private bool[] _slotSameOrientation;
        private bool _hasRotatedSlots;
        private Animation _primaryAnim;
        private AnimationState _primaryAnimState;
        private Animation[] _cloneAnims;
        private AnimationState[] _cloneAnimStates;
        private Transform _primaryPivot;
        private Transform[] _clonePivots;
        private Transform[] _slotRaycastTransforms;

        private ModuleDeployablePart.DeployState _lastDeployState = ModuleDeployablePart.DeployState.RETRACTED;
        private float _lastAnimTime = -1f;
        private Quaternion _lastPivotRot = Quaternion.identity;
        private bool _pivotRotInitialized;
        private bool _brokenApplied;

        // 2 Hz multi-point occlusion state
        private float _nextOcclusionTime;
        private int _litCount;
        private int _lastDisplayedLitCount = -1;
        private bool _planetEclipsed;
        private float _sunlitFraction = 1f;

        private Vector3 _baseCoMOffset;
        private bool _baseCoMCaptured;
        private bool _started;
        private bool _suppressCallbacks;
        private bool _editorEventHooked;

        public int BasePanelCount => Mathf.Clamp(Mathf.RoundToInt(panelCount), 1, 8);
        public bool IsRadialMode => string.Equals(arrayModeOpt, "Radial", StringComparison.Ordinal);
        public bool UseMirroredPair => !IsRadialMode && mirroredPair && BasePanelCount > 1;
        public int TotalPanelCount => BasePanelCount > 1 ? BasePanelCount * (UseMirroredPair ? 2 : 1) : 1;

        #endregion

        #region KSP Lifecycle

        public override void OnStart(StartState state)
        {
            base.OnStart(state);
            enabled = false;

            if (!HighLogic.LoadedSceneIsEditor && !HighLogic.LoadedSceneIsFlight) return;

            SoftInterop.EnsureInitialized();
            LocateTargetModules();

            if (!_isEligible)
            {
                HideAllPawFields();
                return;
            }

            CaptureBaseCoM();
            _scaler.CaptureBaselines(part, appliedResourceFactor);
            CaptureSolarBaselines(includeKopernicus: false);
            ConfigureUIControls();

            if (HighLogic.LoadedSceneIsEditor)
            {
                if (part.parent != null && (!hasCachedAxis || TotalPanelCount <= 1))
                    CaptureParentAxisFromEditor();

                if (!_editorEventHooked)
                {
                    GameEvents.onEditorPartEvent.Add(OnEditorPartEvent);
                    _editorEventHooked = true;
                }
            }

            Transform modelRoot = ClusterGeometryBuilder.FindModelRoot(part);
            bool hasExistingWrapper = modelRoot != null && modelRoot.Find(SlotPrefix + "0") != null;

            if (TotalPanelCount > 1 || hasExistingWrapper)
            {
                RebuildArray(recalculateDragCubes: false, refreshPAW: false);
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
            if (!_isEligible || (!HighLogic.LoadedSceneIsEditor && !HighLogic.LoadedSceneIsFlight))
            {
                enabled = false;
                return;
            }

            // KopernicusSolarPanel.OnStart runs during OnStart; detect active Kopernicus control here
            DetectAndCaptureKopernicusBaseline();

            if (TotalPanelCount > 1 && _slotRoots != null && _slotRoots.Length > 1)
            {
                ClusterGeometryBuilder.SyncAllClonesFromSlotZero(_slotRoots);
                PositionSlotsAndCoM();
                BindCloneComponents();

                _scaler.ApplyScaling(part, TotalPanelCount, ref appliedResourceFactor);
                _litCount = TotalPanelCount;
                _sunlitFraction = 1f;
                _planetEclipsed = false;
                ApplySolarScaling(TotalPanelCount, _sunlitFraction);

                SnapClonesToPrimaryState(force: true);
                if (_deployPart.deployState == ModuleDeployablePart.DeployState.BROKEN)
                    ApplyBrokenVisualsToClones();

                UpdateRegistry(active: true);
                BPNPTransformUtils.RefreshPartHighlighters(part);

                if (HighLogic.LoadedSceneIsEditor)
                    ClusterAdapterState.NotifyTweakScaleMassCost(part);
            }
            else
            {
                UpdateRegistry(active: false);
            }

            _nextOcclusionTime = 0f;
            _lastDisplayedLitCount = -1;
            UpdateStatusString();
            UpdatePawVisibility(refreshWindow: false);
            UpdateMonoBehaviourEnabledState();
        }

        private void OnDestroy()
        {
            UpdateRegistry(active: false);
            if (_editorEventHooked)
            {
                GameEvents.onEditorPartEvent.Remove(OnEditorPartEvent);
                _editorEventHooked = false;
            }
        }

        public override void OnWasCopied(PartModule copyPartModule, bool asSymCounterpart)
        {
            base.OnWasCopied(copyPartModule, asSymCounterpart);
            if (copyPartModule is ModuleBPNPDeployableArray copy)
            {
                copy._baseCoMOffset = _baseCoMOffset;
                copy._baseCoMCaptured = _baseCoMCaptured;
                copy.appliedResourceFactor = appliedResourceFactor;
                copy.savedKopernicusBaseRate = savedKopernicusBaseRate;
            }
        }

        #endregion

        #region IPartMassModifier, IPartCostModifier, IModuleInfo

        public float GetModuleMass(float defaultMass, ModifierStagingSituation sit)
        {
            int n = TotalPanelCount;
            return n > 1 ? (n - 1) * defaultMass : 0f;
        }

        public ModifierChangeWhen GetModuleMassChangeWhen() => ModifierChangeWhen.CONSTANTLY;

        public float GetModuleCost(float defaultCost, ModifierStagingSituation sit)
        {
            int n = TotalPanelCount;
            return n > 1 ? (n - 1) * defaultCost : 0f;
        }

        public ModifierChangeWhen GetModuleCostChangeWhen() => ModifierChangeWhen.CONSTANTLY;

        public string GetModuleTitle() => "Deployable Array";

        public override string GetInfo()
        {
            return "Configurable Linear Line (1–8x, optional Mirrored Pair) or Radial Ring (2–8x) deployable solar panel / radiator array in a single part. Synchronized animation, sun tracking, and 2 Hz multi-point occlusion.";
        }

        public Callback<Rect> GetDrawModulePanelCallback() => null;

        public string GetPrimaryField() => "<b>Deployable Array:</b> Linear / Mirrored / Radial";

        #endregion

        #region IBPNPInteropTarget (TweakScale / B9 / Variants / Waterfall)

        public void OnBeforeExternalModuleChange()
        {
            if (!_started || !_isEligible) return;
            if (_scaler.Captured)
                _scaler.BeginExternalChange(part, ref appliedResourceFactor);
            BeginExternalSolarChange();
        }

        public void OnAfterTweakScaleChanged()
        {
            if (!_started || !_isEligible) return;
            if (_scaler.Captured && _scaler.EndExternalChangeAndRecapture(part))
                _scaler.ApplyScaling(part, TotalPanelCount, ref appliedResourceFactor);

            if (EndExternalSolarChangeAndRecapture())
                ApplySolarScaling(TotalPanelCount, _sunlitFraction);

            if (TotalPanelCount > 1 && _slotRoots != null)
                PositionSlotsAndCoM();
        }

        public void OnAfterB9SubtypeChanged()
        {
            if (!_started || !_isEligible) return;
            if (_scaler.Captured && _scaler.EndExternalChangeAndRecapture(part))
                _scaler.ApplyScaling(part, TotalPanelCount, ref appliedResourceFactor);

            if (EndExternalSolarChangeAndRecapture())
                ApplySolarScaling(TotalPanelCount, _sunlitFraction);

            if (TotalPanelCount > 1 && _slotRoots != null && _slotRoots.Length > 1)
            {
                ClusterGeometryBuilder.SyncAllClonesFromSlotZero(_slotRoots);
                PositionSlotsAndCoM();
                BindCloneComponents();
                SnapClonesToPrimaryState(force: true);
            }
            if (HighLogic.LoadedSceneIsEditor)
                ClusterAdapterState.NotifyTweakScaleMassCost(part);
        }

        public void OnAfterPartVariantRefreshed()
        {
            if (!_started || !_isEligible || TotalPanelCount <= 1 || _slotRoots == null || _slotRoots.Length <= 1) return;
            ClusterGeometryBuilder.SyncAllClonesFromSlotZero(_slotRoots);
        }

        public void OnAfterWaterfallInitialized() { }

        #endregion

        #region Harmony Callbacks (Extend / Retract / Break / LOS)

        internal void OnDeployStateTriggered()
        {
            if (!_isEligible || TotalPanelCount <= 1 || _deployPart == null) return;
            if (_deployPart.deployState == ModuleDeployablePart.DeployState.BROKEN)
                ApplyBrokenVisualsToClones();
            _nextOcclusionTime = 0f;
            enabled = true;
        }

        internal void ApplyMultiPointLosOverride(ref bool trackingLOS, ref string blocker)
        {
            if (!HighLogic.LoadedSceneIsFlight || _solarPanel == null || TotalPanelCount <= 1) return;
            if (_kopernicusActive) return;

            // If Slot 0 is shadowed by a vessel part (not a planet eclipse) while other slots are sunlit,
            // allow stock PostCalculateTracking to compute sunAOA and scale output via _sunlitFraction.
            if (!trackingLOS && !_planetEclipsed && _litCount > 0)
            {
                trackingLOS = true;
                blocker = string.Empty;
            }
        }

        #endregion

        #region Zero-GC LateUpdate Sync & 2 Hz Occlusion

        private void LateUpdate()
        {
            if (!_isEligible || _deployPart == null || _slotRoots == null || _slotRoots.Length <= 1)
            {
                enabled = false;
                return;
            }

            ModuleDeployablePart.DeployState state = _deployPart.deployState;
            bool stateChanged = state != _lastDeployState;

            if (state == ModuleDeployablePart.DeployState.BROKEN)
            {
                if (!_brokenApplied)
                    ApplyBrokenVisualsToClones();
                _lastDeployState = state;
                enabled = false;
                return;
            }

            // 1. Animation sync (only while animating or on state change)
            bool isAnimating = state == ModuleDeployablePart.DeployState.EXTENDING ||
                               state == ModuleDeployablePart.DeployState.RETRACTING;
            if (_deployPart.useAnimation && (isAnimating || stateChanged))
                SyncCloneAnimations(state, force: stateChanged);

            if (stateChanged && _primaryPivot != null && _clonePivots != null)
            {
                bool activeSelf = _primaryPivot.gameObject.activeSelf;
                for (int i = 1; i < _clonePivots.Length; i++)
                {
                    if (_clonePivots[i] != null && _clonePivots[i].gameObject.activeSelf != activeSelf)
                        _clonePivots[i].gameObject.SetActive(activeSelf);
                }
            }

            // 2. Pivot tracking / retraction sync
            if (_deployPart.hasPivot && _primaryPivot != null && _clonePivots != null)
            {
                if (state == ModuleDeployablePart.DeployState.RETRACTED)
                {
                    if (stateChanged)
                    {
                        Quaternion orig = _deployPart.originalRotation;
                        for (int i = 1; i < _clonePivots.Length; i++)
                        {
                            if (_clonePivots[i] != null) _clonePivots[i].localRotation = orig;
                        }
                        _lastPivotRot = orig;
                        _pivotRotInitialized = true;
                    }
                }
                else if (state == ModuleDeployablePart.DeployState.RETRACTING)
                {
                    float t = _primaryAnimState != null
                        ? Mathf.Clamp01((1f - _primaryAnimState.normalizedTime) * TimeWarp.deltaTime)
                        : Mathf.Clamp01(TimeWarp.deltaTime * 2f);
                    Quaternion orig = _deployPart.originalRotation;
                    for (int i = 1; i < _clonePivots.Length; i++)
                    {
                        Transform cp = _clonePivots[i];
                        if (cp != null) cp.localRotation = Quaternion.Lerp(cp.localRotation, orig, t);
                    }
                    _pivotRotInitialized = false;
                }
                else if (_deployPart.isTracking && HighLogic.LoadedSceneIsFlight &&
                         (state == ModuleDeployablePart.DeployState.EXTENDED || !_deployPart.useAnimation))
                {
                    SyncClonePivots(stateChanged);
                }
            }

            // 3. Throttled 2 Hz multi-point solar occlusion sampling in Flight
            if (HighLogic.LoadedSceneIsFlight && _solarPanel != null &&
                (state == ModuleDeployablePart.DeployState.EXTENDED || !_deployPart.useAnimation))
            {
                float now = Time.unscaledTime;
                if (stateChanged || now >= _nextOcclusionTime)
                {
                    _nextOcclusionTime = now + OcclusionIntervalSec;
                    UpdateMultiPointOcclusion();
                }
            }

            _lastDeployState = state;

            // Auto-sleep whenever idle (retracted, editor after finish, or static non-solar)
            if (stateChanged && !isAnimating)
                UpdateMonoBehaviourEnabledState();
        }

        private void SyncCloneAnimations(ModuleDeployablePart.DeployState state, bool force)
        {
            if (_cloneAnims == null || _cloneAnimStates == null) return;

            // IMPORTANT: Check deployState BEFORE reading _primaryAnimState.normalizedTime!
            // When EXTENDING finishes, ModuleDeployablePart.updateFSM() calls anim.Stop(animationName)
            // which in Unity legacy Animation resets normalizedTime back to 0f while leaving Slot 0 open.
            // Reading normalizedTime on EXTENDED would snap every clone straight back to folded (0f).
            float normTime;
            switch (state)
            {
                case ModuleDeployablePart.DeployState.EXTENDED:
                    normTime = 1f;
                    break;
                case ModuleDeployablePart.DeployState.RETRACTED:
                case ModuleDeployablePart.DeployState.BROKEN:
                    normTime = 0f;
                    break;
                case ModuleDeployablePart.DeployState.EXTENDING:
                    if (_primaryAnimState != null)
                    {
                        float raw = _primaryAnimState.normalizedTime;
                        bool primaryStopped = _primaryAnim == null || !_primaryAnim.isPlaying;
                        // Guard against Unity's WrapMode.Once resetting normalizedTime to 0 on the final frame before updateFSM()
                        if (raw <= 0.0001f && _lastAnimTime > 0.5f && primaryStopped)
                            normTime = 1f;
                        else
                            normTime = Mathf.Clamp01(raw);
                    }
                    else
                    {
                        normTime = Mathf.Clamp01(_deployPart.storedAnimationTime);
                    }
                    break;
                case ModuleDeployablePart.DeployState.RETRACTING:
                    if (_primaryAnimState != null)
                    {
                        float raw = _primaryAnimState.normalizedTime;
                        bool primaryStopped = _primaryAnim == null || !_primaryAnim.isPlaying;
                        if (raw >= 0.9999f && _lastAnimTime < 0.5f && primaryStopped)
                            normTime = 0f;
                        else
                            normTime = Mathf.Clamp01(raw);
                    }
                    else
                    {
                        normTime = Mathf.Clamp01(_deployPart.storedAnimationTime);
                    }
                    break;
                default:
                    normTime = 0f;
                    break;
            }

            if (!force && Mathf.Abs(normTime - _lastAnimTime) <= 0.001f) return;
            _lastAnimTime = normTime;

            bool keepEnabled = state == ModuleDeployablePart.DeployState.EXTENDING ||
                               state == ModuleDeployablePart.DeployState.RETRACTING;

            for (int i = 1; i < _cloneAnims.Length; i++)
            {
                Animation ca = _cloneAnims[i];
                AnimationState cs = _cloneAnimStates[i];
                if (ca == null || cs == null) continue;

                // Use ClampForever so normalizedTime = 1f never wraps back to 0f,
                // and force AlwaysAnimate during Sample() so off-screen clones still update their pose.
                cs.wrapMode = WrapMode.ClampForever;
                cs.enabled = true;
                cs.weight = 1f;
                cs.speed = 0f;
                cs.normalizedTime = normTime;
                AnimationCullingType prevCull = ca.cullingType;
                ca.cullingType = AnimationCullingType.AlwaysAnimate;
                ca.Sample();
                ca.cullingType = prevCull;
                if (!keepEnabled)
                    cs.enabled = false;
            }
        }

        private void SyncClonePivots(bool force)
        {
            Quaternion primRot = _primaryPivot.localRotation;
            bool primMoved = force || !_pivotRotInitialized || Quaternion.Angle(primRot, _lastPivotRot) > PivotAngleEpsilonDeg;
            if (!primMoved && !_hasRotatedSlots) return;

            if (primMoved)
            {
                _lastPivotRot = primRot;
                _pivotRotInitialized = true;
            }

            bool hasTarget = false;
            Vector3 targetPos = Vector3.zero;
            if (_hasRotatedSlots)
            {
                Transform tgt = _deployPart.trackingTransformLocal;
                if (tgt != null)
                {
                    targetPos = tgt.position;
                    hasTarget = true;
                }
                else if (Planetarium.fetch != null && Planetarium.fetch.Sun != null)
                {
                    targetPos = Planetarium.fetch.Sun.transform.position;
                    hasTarget = true;
                }
            }

            float lerpT = Mathf.Clamp01(TimeWarp.deltaTime * Mathf.Max(0.01f, _deployPart.trackingSpeed));
            float alignOff = _deployPart.TrackingAlignmentOffset;

            for (int i = 1; i < _clonePivots.Length; i++)
            {
                Transform cp = _clonePivots[i];
                if (cp == null) continue;

                if (_slotSameOrientation != null && i < _slotSameOrientation.Length && _slotSameOrientation[i])
                {
                    if (primMoved)
                        cp.localRotation = primRot;
                }
                else if (hasTarget)
                {
                    Vector3 localDir = cp.InverseTransformPoint(targetPos);
                    float yaw = alignOff + Mathf.Atan2(localDir.x, localDir.z) * Mathf.Rad2Deg;
                    if (Mathf.Abs(yaw) > PivotAngleEpsilonDeg || force)
                    {
                        Quaternion desired = cp.rotation * Quaternion.Euler(0f, yaw, 0f);
                        cp.rotation = force ? desired : Quaternion.Lerp(cp.rotation, desired, lerpT);
                    }
                }
                else if (primMoved)
                {
                    cp.localRotation = primRot;
                }
            }
        }

        private void UpdateMultiPointOcclusion()
        {
            int n = TotalPanelCount;
            if (n <= 1 || _slotRaycastTransforms == null || _solarPanel == null) return;

            // Resolve active star position (supports Kopernicus multi-star trackedSun via soft-reflection)
            CelestialBody starBody = null;
            if (_kopernicusActive && _kopernicusSolar != null && SoftInterop.KspSolarTrackedSun != null)
                starBody = SoftInterop.KspSolarTrackedSun.GetValue(_kopernicusSolar) as CelestialBody;
            if (starBody == null && Planetarium.fetch != null)
                starBody = Planetarium.fetch.Sun;

            Transform localTarget = _deployPart.trackingTransformLocal;
            Vector3 starWorldPos;
            if (starBody != null)
                starWorldPos = starBody.position;
            else if (localTarget != null)
                starWorldPos = localTarget.position;
            else
                return;

            Vector3 partPos = part.transform.position;
            Vector3 toStar = starWorldPos - partPos;
            float distSq = toStar.sqrMagnitude;
            if (distSq < 1e-4f) return;
            Vector3 sunDir = toStar * (1f / Mathf.Sqrt(distSq));

            // 1. Single planet-eclipse raycast in ScaledSpace
            bool eclipsed = false;
            if (_planetLayerMask != 0 && starBody != null && starBody.scaledBody != null)
            {
                Vector3 scaledOrigin = ScaledSpace.LocalToScaledSpace(partPos);
                Vector3 scaledStar = starBody.scaledBody.transform.position;
                Vector3 scaledDelta = scaledStar - scaledOrigin;
                float scaledDist = scaledDelta.magnitude;
                if (scaledDist > 1e-3f &&
                    Physics.Raycast(scaledOrigin, scaledDelta / scaledDist, out RaycastHit pHit, scaledDist, _planetLayerMask))
                {
                    if (pHit.transform != null && pHit.transform.gameObject != starBody.scaledBody)
                        eclipsed = true;
                }
            }

            _planetEclipsed = eclipsed;
            int lit = 0;

            if (!eclipsed)
            {
                float rayOff = _solarPanel.raycastOffset;
                int count = Mathf.Min(n, _slotRaycastTransforms.Length);
                for (int i = 0; i < count; i++)
                {
                    Transform rt = _slotRaycastTransforms[i];
                    if (rt == null)
                    {
                        lit++;
                        continue;
                    }

                    Vector3 origin = rt.position + sunDir * rayOff;
                    if (!Physics.Raycast(origin, sunDir, out RaycastHit hit, MaxOcclusionRayDist, _defaultLayerMask))
                    {
                        lit++;
                    }
                    else
                    {
                        Part hitPart = hit.collider != null
                            ? FlightGlobals.GetPartUpwardsCached(hit.collider.gameObject)
                            : null;
                        // Ignore self-collisions (same part colliders) matching stock/Kopernicus behavior
                        if (hitPart == part)
                            lit++;
                    }
                }
            }

            _litCount = lit;
            float newFrac = n > 0 ? (lit / (float)n) : 1f;
            if (Mathf.Abs(newFrac - _sunlitFraction) > 0.001f)
            {
                _sunlitFraction = newFrac;
                ApplySolarScaling(n, _sunlitFraction);
            }

            if (_lastDisplayedLitCount != lit)
            {
                _lastDisplayedLitCount = lit;
                UpdateStatusString();
            }
        }

        private void UpdateMonoBehaviourEnabledState()
        {
            if (!_isEligible || _deployPart == null || TotalPanelCount <= 1)
            {
                enabled = false;
                return;
            }

            ModuleDeployablePart.DeployState state = _deployPart.deployState;
            if (state == ModuleDeployablePart.DeployState.BROKEN)
            {
                enabled = false;
                return;
            }

            if (state == ModuleDeployablePart.DeployState.EXTENDING ||
                state == ModuleDeployablePart.DeployState.RETRACTING)
            {
                enabled = true;
                return;
            }

            if (HighLogic.LoadedSceneIsFlight &&
                (state == ModuleDeployablePart.DeployState.EXTENDED || !_deployPart.useAnimation))
            {
                enabled = _deployPart.isTracking || _solarPanel != null;
                return;
            }

            enabled = false;
        }

        private void SnapClonesToPrimaryState(bool force)
        {
            if (_deployPart == null) return;
            ModuleDeployablePart.DeployState state = _deployPart.deployState;
            if (_deployPart.useAnimation)
                SyncCloneAnimations(state, force);

            if (_primaryPivot != null && _clonePivots != null)
            {
                bool activeSelf = _primaryPivot.gameObject.activeSelf;
                for (int i = 1; i < _clonePivots.Length; i++)
                {
                    if (_clonePivots[i] != null)
                        _clonePivots[i].gameObject.SetActive(activeSelf);
                }

                if (_deployPart.isTracking && HighLogic.LoadedSceneIsFlight &&
                    (state == ModuleDeployablePart.DeployState.EXTENDED || !_deployPart.useAnimation))
                {
                    SyncClonePivots(force: true);
                }
                else
                {
                    Quaternion orig = _deployPart.originalRotation;
                    for (int i = 1; i < _clonePivots.Length; i++)
                    {
                        if (_clonePivots[i] != null) _clonePivots[i].localRotation = orig;
                    }
                    _lastPivotRot = orig;
                    _pivotRotInitialized = true;
                }
            }

            _lastDeployState = state;
        }

        private void ApplyBrokenVisualsToClones()
        {
            _brokenApplied = true;
            if (_slotRoots == null || _deployPart == null) return;

            for (int i = 1; i < _slotRoots.Length; i++)
            {
                Transform sr = _slotRoots[i];
                if (sr == null) continue;

                bool hidSpecific = false;
                if (!string.IsNullOrEmpty(_deployPart.breakName))
                {
                    Transform bt = ClusterGeometryBuilder.FindChildRecursive(sr, _deployPart.breakName);
                    if (bt != null)
                    {
                        bt.gameObject.SetActive(false);
                        hidSpecific = true;
                    }
                }

                if (_deployPart.destroyOnBreakObjects != null)
                {
                    for (int k = 0; k < _deployPart.destroyOnBreakObjects.Count; k++)
                    {
                        string bn = _deployPart.destroyOnBreakObjects[k];
                        if (string.IsNullOrEmpty(bn)) continue;
                        Transform dt = ClusterGeometryBuilder.FindChildRecursive(sr, bn);
                        if (dt != null)
                        {
                            dt.gameObject.SetActive(false);
                            hidSpecific = true;
                        }
                    }
                }

                if (_clonePivots != null && i < _clonePivots.Length && _clonePivots[i] != null)
                {
                    _clonePivots[i].gameObject.SetActive(false);
                    hidSpecific = true;
                }

                if (!hidSpecific)
                    sr.gameObject.SetActive(false);
            }

            // Ensure broken array never leaves residual output
            if (_kopernicusActive && _kopernicusSolar != null && SoftInterop.KspSolarNominalRate != null)
                SoftInterop.KspSolarNominalRate.SetValue(_kopernicusSolar, 0.0);
        }

        #endregion

        #region Module Discovery & Solar Scaling

        private void LocateTargetModules()
        {
            _isEligible = false;
            if (part == null || part.CrewCapacity > 0) return;

            _solarPanel = part.FindModuleImplementing<ModuleDeployableSolarPanel>();
            if (_solarPanel != null)
            {
                _deployPart = _solarPanel;
            }
            else
            {
                var rad = part.FindModuleImplementing<ModuleDeployableRadiator>();
                if (rad != null)
                    _deployPart = rad;
            }

            if (_deployPart == null) return;

            if (_solarPanel != null)
            {
                _planetLayerMask = SoftInterop.SolarPlanetLayerMask != null
                    ? (int)SoftInterop.SolarPlanetLayerMask.GetValue(_solarPanel)
                    : (1 << LayerMask.NameToLayer("Scaled Scenery"));
                _defaultLayerMask = SoftInterop.SolarDefaultLayerMask != null
                    ? (int)SoftInterop.SolarDefaultLayerMask.GetValue(_solarPanel)
                    : ((1 << LayerMask.NameToLayer("PhysicalObjects")) |
                       (1 << LayerMask.NameToLayer("TerrainColliders")) |
                       (1 << LayerMask.NameToLayer("Local Scenery")) |
                       LayerUtil.DefaultEquivalent);

                if (SoftInterop.KopernicusSolarPanelType != null && part.Modules != null)
                {
                    for (int i = 0; i < part.Modules.Count; i++)
                    {
                        PartModule pm = part.Modules[i];
                        if (pm != null && SoftInterop.KopernicusSolarPanelType.IsAssignableFrom(pm.GetType()))
                        {
                            _kopernicusSolar = pm;
                            break;
                        }
                    }
                }
            }

            _isEligible = true;
        }

        private void CaptureSolarBaselines(bool includeKopernicus)
        {
            if (_solarPanel == null) return;
            if (!_solarBaselineCaptured)
            {
                _baseChargeRate = _solarPanel.chargeRate;
                if (_solarPanel.resHandler != null && _solarPanel.resHandler.outputResources != null)
                {
                    int c = _solarPanel.resHandler.outputResources.Count;
                    _baseSolarOutputRates = new double[c];
                    for (int i = 0; i < c; i++)
                        _baseSolarOutputRates[i] = _solarPanel.resHandler.outputResources[i].rate;
                }
                _baseOrigEffMult = SoftInterop.SolarOrigEffMult != null
                    ? (float)SoftInterop.SolarOrigEffMult.GetValue(_solarPanel)
                    : _solarPanel.efficiencyMult;
                if (_baseOrigEffMult <= 0f) _baseOrigEffMult = 1f;
                _solarBaselineCaptured = true;
            }

            if (includeKopernicus)
                DetectAndCaptureKopernicusBaseline();
        }

        private void DetectAndCaptureKopernicusBaseline()
        {
            _kopernicusActive = false;
            if (_solarPanel == null || _kopernicusSolar == null || SoftInterop.KspSolarNominalRate == null) return;

            bool disabled = false;
            if (SoftInterop.KspSolarDisableScenario != null)
            {
                try { disabled = (bool)SoftInterop.KspSolarDisableScenario.Invoke(null, new object[] { _kopernicusSolar }); }
                catch { disabled = false; }
            }
            if (disabled || !_kopernicusSolar.isEnabled || !_kopernicusSolar.moduleIsEnabled) return;

            _kopernicusActive = true;
            if (savedKopernicusBaseRate > 0.0)
            {
                _baseKopernicusRate = savedKopernicusBaseRate;
            }
            else
            {
                double curNominal = (double)SoftInterop.KspSolarNominalRate.GetValue(_kopernicusSolar);
                if (curNominal > 0.0)
                    _baseKopernicusRate = curNominal / Mathf.Max(1, _appliedStockSolarFactor);
                else
                    _baseKopernicusRate = _baseChargeRate;
                savedKopernicusBaseRate = _baseKopernicusRate;
            }
        }

        private void BeginExternalSolarChange()
        {
            if (_solarPanel == null || !_solarBaselineCaptured) return;
            if (_externalSolarDepth == 0)
            {
                _solarPanel.chargeRate = _baseChargeRate;
                if (!_kopernicusActive)
                {
                    if (_solarPanel.resHandler != null && _solarPanel.resHandler.outputResources != null)
                    {
                        int c = Mathf.Min(_baseSolarOutputRates.Length, _solarPanel.resHandler.outputResources.Count);
                        for (int i = 0; i < c; i++)
                            _solarPanel.resHandler.outputResources[i].rate = _baseSolarOutputRates[i];
                    }
                    if (SoftInterop.SolarOrigEffMult != null)
                        SoftInterop.SolarOrigEffMult.SetValue(_solarPanel, _baseOrigEffMult);
                    _solarPanel.efficiencyMult = _baseOrigEffMult;
                    _appliedStockSolarFactor = 1;
                }
                else if (_kopernicusSolar != null && SoftInterop.KspSolarNominalRate != null && _baseKopernicusRate > 0.0)
                {
                    SoftInterop.KspSolarNominalRate.SetValue(_kopernicusSolar, _baseKopernicusRate);
                }
            }
            _externalSolarDepth++;
        }

        private bool EndExternalSolarChangeAndRecapture()
        {
            if (_solarPanel == null || !_solarBaselineCaptured) return false;
            if (_externalSolarDepth > 0) _externalSolarDepth--;
            if (_externalSolarDepth > 0) return false;

            float oldBase = _baseChargeRate;
            _baseChargeRate = _solarPanel.chargeRate;

            if (!_kopernicusActive)
            {
                if (_solarPanel.resHandler != null && _solarPanel.resHandler.outputResources != null)
                {
                    int c = _solarPanel.resHandler.outputResources.Count;
                    _baseSolarOutputRates = new double[c];
                    for (int i = 0; i < c; i++)
                        _baseSolarOutputRates[i] = _solarPanel.resHandler.outputResources[i].rate;
                }
            }
            else if (_kopernicusSolar != null && SoftInterop.KspSolarNominalRate != null)
            {
                if (oldBase > 1e-6f && _baseChargeRate > 1e-6f && Mathf.Abs(_baseChargeRate - oldBase) > 1e-5f)
                {
                    _baseKopernicusRate *= (_baseChargeRate / (double)oldBase);
                    savedKopernicusBaseRate = _baseKopernicusRate;
                }
                else
                {
                    double curNom = (double)SoftInterop.KspSolarNominalRate.GetValue(_kopernicusSolar);
                    if (curNom > 0.0)
                    {
                        _baseKopernicusRate = curNom;
                        savedKopernicusBaseRate = curNom;
                    }
                }
            }

            return true;
        }

        private void ApplySolarScaling(int total, float sunlitFraction)
        {
            if (_solarPanel == null || !_solarBaselineCaptured || _externalSolarDepth > 0) return;
            int n = Mathf.Max(1, total);
            float frac = Mathf.Clamp01(sunlitFraction);

            _solarPanel.chargeRate = _baseChargeRate * n;

            if (_kopernicusActive && _kopernicusSolar != null && SoftInterop.KspSolarNominalRate != null)
            {
                double effRate = _baseKopernicusRate * n * (HighLogic.LoadedSceneIsFlight ? frac : 1.0);
                SoftInterop.KspSolarNominalRate.SetValue(_kopernicusSolar, effRate);
            }
            else
            {
                if (_solarPanel.resHandler != null && _solarPanel.resHandler.outputResources != null)
                {
                    int c = Mathf.Min(_baseSolarOutputRates.Length, _solarPanel.resHandler.outputResources.Count);
                    for (int i = 0; i < c; i++)
                        _solarPanel.resHandler.outputResources[i].rate = _baseSolarOutputRates[i] * n;
                }

                float eff = _baseOrigEffMult * (HighLogic.LoadedSceneIsFlight ? frac : 1f);
                if (SoftInterop.SolarOrigEffMult != null)
                    SoftInterop.SolarOrigEffMult.SetValue(_solarPanel, eff);
                _solarPanel.efficiencyMult = eff;
                _appliedStockSolarFactor = n;
            }
        }

        private void UpdateRegistry(bool active)
        {
            if (active && _deployPart != null && TotalPanelCount > 1)
            {
                int id = _deployPart.GetInstanceID();
                if (_registered && _registeredDeployId != id)
                    DeployableArrayRegistry.Unregister(_registeredDeployId, _solarPanel != null);
                DeployableArrayRegistry.Register(id, this, _solarPanel != null);
                _registeredDeployId = id;
                _registered = true;
            }
            else if (_registered)
            {
                DeployableArrayRegistry.Unregister(_registeredDeployId, _solarPanel != null);
                _registered = false;
            }
        }

        #endregion

        #region Geometry, Auto-Axis, Binding & Rebuild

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
            switch (axisMode)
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

        private void EstimateAutoSpacingIfNeeded()
        {
            if (hasAutoSpacing || part == null) return;
            Transform modelRoot = ClusterGeometryBuilder.FindModelRoot(part);
            if (modelRoot == null) return;

            Vector3 axisWorld = part.transform.TransformDirection(
                cachedAxisDirLocal.sqrMagnitude > 1e-6f ? cachedAxisDirLocal.normalized : Vector3.up);

            Renderer[] rends = modelRoot.GetComponentsInChildren<Renderer>(includeInactive: false);
            float minP = float.MaxValue;
            float maxP = float.MinValue;
            bool any = false;

            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null || !r.enabled) continue;
                Bounds b = r.bounds;
                Vector3 c = b.center;
                Vector3 e = b.extents;
                float projC = Vector3.Dot(c, axisWorld);
                float projE = Mathf.Abs(e.x * axisWorld.x) + Mathf.Abs(e.y * axisWorld.y) + Mathf.Abs(e.z * axisWorld.z);
                if (projC - projE < minP) minP = projC - projE;
                if (projC + projE > maxP) maxP = projC + projE;
                any = true;
            }

            if (any && maxP > minP)
            {
                float width = (maxP - minP) * 1.15f;
                spacing = Mathf.Clamp(Mathf.Round(width * 20f) / 20f, 0.4f, 25f);
            }
            hasAutoSpacing = true;
        }

        private void RebuildArray(bool recalculateDragCubes, bool refreshPAW)
        {
            Transform modelRoot = ClusterGeometryBuilder.FindModelRoot(part);
            if (modelRoot == null) return;

            int total = TotalPanelCount;
            _brokenApplied = false;
            _pivotRotInitialized = false;
            _lastAnimTime = -1f;

            if (total <= 1)
            {
                BPNPTransformUtils.UnwrapSlots(modelRoot, SlotPrefix);
                _slotRoots = null;
                _slotSameOrientation = null;
                _cloneAnims = null;
                _cloneAnimStates = null;
                _clonePivots = null;
                _slotRaycastTransforms = null;
                part.CoMOffset = _baseCoMOffset;
                _scaler.ApplyScaling(part, 1, ref appliedResourceFactor);
                _litCount = 1;
                _sunlitFraction = 1f;
                ApplySolarScaling(1, 1f);
                UpdateRegistry(active: false);
            }
            else
            {
                if (HighLogic.LoadedSceneIsEditor && part.parent != null)
                    CaptureParentAxisFromEditor();
                if (HighLogic.LoadedSceneIsEditor)
                    EstimateAutoSpacingIfNeeded();

                _slotRoots = BPNPTransformUtils.RebuildIdenticalSlots(part, modelRoot, SlotPrefix, total);
                PositionSlotsAndCoM();
                BPNPTransformUtils.ApplyUniformColliderLod(_slotRoots, optimizeColliders, 4);
                BindCloneComponents();
                SnapClonesToPrimaryState(force: true);
                _scaler.ApplyScaling(part, total, ref appliedResourceFactor);
                _litCount = total;
                _sunlitFraction = 1f;
                ApplySolarScaling(total, 1f);
                ClusterAdapterState.RefreshVisualModules(part, notifyB9: true);
                UpdateRegistry(active: true);
            }

            if (recalculateDragCubes && part.DragCubes != null)
                part.DragCubes.ForceUpdate(true, true, false);

            BPNPTransformUtils.RefreshPartHighlighters(part);

            if (HighLogic.LoadedSceneIsEditor)
                ClusterAdapterState.NotifyTweakScaleMassCost(part);

            _lastDisplayedLitCount = -1;
            UpdateStatusString();
            UpdatePawVisibility(refreshWindow: refreshPAW);
            UpdateMonoBehaviourEnabledState();
        }

        private void PositionSlotsAndCoM()
        {
            if (_slotRoots == null || _slotRoots.Length <= 1 || part == null) return;
            Transform modelRoot = ClusterGeometryBuilder.FindModelRoot(part);
            if (modelRoot == null) return;

            int total = _slotRoots.Length;
            if (_slotSameOrientation == null || _slotSameOrientation.Length != total)
                _slotSameOrientation = new bool[total];
            _hasRotatedSlots = false;

            Vector3 axisDir = cachedAxisDirLocal.sqrMagnitude > 1e-6f ? cachedAxisDirLocal.normalized : Vector3.up;
            Vector3 origin = cachedAxisOriginLocal;
            Vector3 baseRadial = -origin;
            Vector3 radialUnit = baseRadial.sqrMagnitude > 1e-6f ? baseRadial.normalized : Vector3.right;

            Vector3 comSum = Vector3.zero;
            int slotIdx = 0;

            if (IsRadialMode)
            {
                int count = total;
                for (int i = 0; i < count; i++)
                {
                    float deg = i * (360f / count) + angleOffsetDeg;
                    Quaternion ringRot = Quaternion.AngleAxis(deg, axisDir);
                    Vector3 radialVec = baseRadial + radialUnit * radiusOffset;
                    Vector3 posPartLocal = origin + ringRot * radialVec;

                    Transform tf = _slotRoots[i];
                    if (tf != null)
                    {
                        tf.localPosition = BPNPTransformUtils.PartLocalToModelLocalPos(part.transform, modelRoot, posPartLocal);
                        tf.localRotation = BPNPTransformUtils.PartLocalToModelLocalRot(modelRoot, ringRot);
                        tf.localScale = Vector3.one;
                    }

                    bool same = (i == 0);
                    _slotSameOrientation[i] = same;
                    if (!same) _hasRotatedSlots = true;

                    comSum += posPartLocal + ringRot * _baseCoMOffset;
                    slotIdx++;
                }
            }
            else
            {
                int count = BasePanelCount;
                int sides = UseMirroredPair ? 2 : 1;
                Quaternion mirrorRot = Quaternion.AngleAxis(180f, axisDir);

                for (int side = 0; side < sides; side++)
                {
                    Quaternion sideRot = side == 0 ? Quaternion.identity : mirrorRot;
                    Vector3 sideBasePos = side == 0 ? Vector3.zero : (origin + mirrorRot * baseRadial);

                    for (int i = 0; i < count; i++)
                    {
                        if (slotIdx >= total) break;
                        float axialOff = (i - (count - 1) * 0.5f) * spacing;
                        Vector3 posPartLocal = sideBasePos + axisDir * axialOff;

                        Transform tf = _slotRoots[slotIdx];
                        if (tf != null)
                        {
                            tf.localPosition = BPNPTransformUtils.PartLocalToModelLocalPos(part.transform, modelRoot, posPartLocal);
                            tf.localRotation = BPNPTransformUtils.PartLocalToModelLocalRot(modelRoot, sideRot);
                            tf.localScale = Vector3.one;
                        }

                        bool same = (side == 0);
                        _slotSameOrientation[slotIdx] = same;
                        if (!same) _hasRotatedSlots = true;

                        comSum += posPartLocal + sideRot * _baseCoMOffset;
                        slotIdx++;
                    }
                }
            }

            if (slotIdx > 0)
                part.CoMOffset = comSum / slotIdx;
        }

        private void BindCloneComponents()
        {
            _primaryAnim = null;
            _primaryAnimState = null;
            _primaryPivot = null;
            _cloneAnims = null;
            _cloneAnimStates = null;
            _clonePivots = null;
            _slotRaycastTransforms = null;

            if (_slotRoots == null || _slotRoots.Length <= 1 || _slotRoots[0] == null || _deployPart == null) return;

            int n = _slotRoots.Length;
            Transform slot0 = _slotRoots[0];

            // 1. Bind Animation + AnimationState
            if (_deployPart.useAnimation && !string.IsNullOrEmpty(_deployPart.animationName))
            {
                string animName = _deployPart.animationName;
                if (SoftInterop.DeployableAnim != null)
                    _primaryAnim = SoftInterop.DeployableAnim.GetValue(_deployPart) as Animation;
                if (_primaryAnim == null)
                    _primaryAnim = FindAnimationWithClip(slot0, animName);

                if (_primaryAnim != null)
                    _primaryAnimState = _primaryAnim[animName];

                int[] animPath = _primaryAnim != null ? BuildChildIndexPath(slot0, _primaryAnim.transform) : null;

                _cloneAnims = new Animation[n];
                _cloneAnimStates = new AnimationState[n];
                for (int i = 1; i < n; i++)
                {
                    Transform sr = _slotRoots[i];
                    if (sr == null) continue;
                    Animation ca = null;
                    if (animPath != null)
                    {
                        Transform at = ResolveChildIndexPath(sr, animPath);
                        if (at != null) ca = at.GetComponent<Animation>();
                    }
                    if (ca == null)
                        ca = FindAnimationWithClip(sr, animName);

                    if (ca != null)
                    {
                        ca.playAutomatically = false;
                        ca.Stop();
                        AnimationState cs = ca[animName];
                        if (cs != null)
                        {
                            cs.wrapMode = WrapMode.ClampForever;
                            cs.weight = 1f;
                            cs.speed = 0f;
                            _cloneAnims[i] = ca;
                            _cloneAnimStates[i] = cs;
                        }
                    }
                }
            }

            // 2. Bind panelRotationTransform (pivot)
            _primaryPivot = _deployPart.panelRotationTransform;
            if (_primaryPivot == null && !string.IsNullOrEmpty(_deployPart.pivotName))
                _primaryPivot = ClusterGeometryBuilder.FindChildRecursive(slot0, _deployPart.pivotName);

            if (_primaryPivot != null)
            {
                int[] pivotPath = BuildChildIndexPath(slot0, _primaryPivot);
                _clonePivots = new Transform[n];
                _clonePivots[0] = _primaryPivot;
                for (int i = 1; i < n; i++)
                {
                    Transform sr = _slotRoots[i];
                    if (sr == null) continue;
                    Transform cp = pivotPath != null ? ResolveChildIndexPath(sr, pivotPath) : null;
                    if (cp == null && !string.IsNullOrEmpty(_deployPart.pivotName))
                        cp = ClusterGeometryBuilder.FindChildRecursive(sr, _deployPart.pivotName);
                    _clonePivots[i] = cp;
                }
            }

            // 3. Bind solar raycast transforms (0..N-1)
            if (_solarPanel != null)
            {
                Transform primaryRay = null;
                if (!string.IsNullOrEmpty(_solarPanel.raycastTransformName))
                    primaryRay = ClusterGeometryBuilder.FindChildRecursive(slot0, _solarPanel.raycastTransformName);
                if (primaryRay == null && !string.IsNullOrEmpty(_deployPart.secondaryTransformName))
                    primaryRay = ClusterGeometryBuilder.FindChildRecursive(slot0, _deployPart.secondaryTransformName);
                if (primaryRay == null)
                    primaryRay = _primaryPivot ?? slot0;

                int[] rayPath = BuildChildIndexPath(slot0, primaryRay);
                _slotRaycastTransforms = new Transform[n];
                _slotRaycastTransforms[0] = primaryRay;
                for (int i = 1; i < n; i++)
                {
                    Transform sr = _slotRoots[i];
                    if (sr == null) continue;
                    Transform cr = rayPath != null ? ResolveChildIndexPath(sr, rayPath) : null;
                    if (cr == null && !string.IsNullOrEmpty(_solarPanel.raycastTransformName))
                        cr = ClusterGeometryBuilder.FindChildRecursive(sr, _solarPanel.raycastTransformName);
                    if (cr == null && !string.IsNullOrEmpty(_deployPart.secondaryTransformName))
                        cr = ClusterGeometryBuilder.FindChildRecursive(sr, _deployPart.secondaryTransformName);
                    _slotRaycastTransforms[i] = cr ?? (_clonePivots != null ? _clonePivots[i] : null) ?? sr;
                }
            }
        }

        private static Animation FindAnimationWithClip(Transform root, string clipName)
        {
            if (root == null) return null;
            Animation[] anims = root.GetComponentsInChildren<Animation>(true);
            for (int i = 0; i < anims.Length; i++)
            {
                if (anims[i] != null && anims[i][clipName] != null)
                    return anims[i];
            }
            return anims.Length > 0 ? anims[0] : null;
        }

        private static int[] BuildChildIndexPath(Transform root, Transform target)
        {
            if (root == null || target == null || target == root) return null;
            var stack = new List<int>(6);
            Transform cur = target;
            while (cur != null && cur != root)
            {
                stack.Add(cur.GetSiblingIndex());
                cur = cur.parent;
            }
            if (cur != root) return null;
            stack.Reverse();
            return stack.ToArray();
        }

        private static Transform ResolveChildIndexPath(Transform root, int[] path)
        {
            if (root == null || path == null) return null;
            Transform cur = root;
            for (int i = 0; i < path.Length; i++)
            {
                int idx = path[i];
                if (idx < 0 || idx >= cur.childCount) return null;
                cur = cur.GetChild(idx);
                if (cur == null) return null;
            }
            return cur;
        }

        private void OnEditorPartEvent(ConstructionEventType evt, Part affectedPart)
        {
            if (!_started || !_isEligible || part == null || affectedPart == null) return;
            if (evt != ConstructionEventType.PartAttached &&
                evt != ConstructionEventType.PartOffset &&
                evt != ConstructionEventType.PartRotated)
                return;

            if (affectedPart == part || affectedPart == part.parent)
            {
                if (part.parent != null)
                {
                    CaptureParentAxisFromEditor();
                    if (TotalPanelCount > 1 && _slotRoots != null)
                    {
                        PositionSlotsAndCoM();
                        NotifyEditorModified();
                    }
                }
            }
        }

        #endregion

        #region PAW Controls & Symmetry

        private void ConfigureUIControls()
        {
            if (Fields[nameof(arrayModeOpt)].uiControlEditor is UI_ChooseOption modeOpt)
            {
                modeOpt.options = ModeOptions;
                modeOpt.display = ModeDisplays;
            }
            if (Fields[nameof(axisMode)].uiControlEditor is UI_ChooseOption axOpt)
            {
                axOpt.options = AxisOptions;
                axOpt.display = AxisDisplays;
            }

            HookEditorField(nameof(panelCount), OnRebuildParamChanged);
            HookEditorField(nameof(arrayModeOpt), OnRebuildParamChanged);
            HookEditorField(nameof(mirroredPair), OnRebuildParamChanged);
            HookEditorField(nameof(axisMode), OnAxisOrPoseChanged);
            HookEditorField(nameof(spacing), OnAxisOrPoseChanged);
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

        private void HideAllPawFields()
        {
            SetVis(nameof(panelCount), false, false);
            SetVis(nameof(arrayModeOpt), false, false);
            SetVis(nameof(spacing), false, false);
            SetVis(nameof(mirroredPair), false, false);
            SetVis(nameof(axisMode), false, false);
            SetVis(nameof(radiusOffset), false, false);
            SetVis(nameof(angleOffsetDeg), false, false);
            SetVis(nameof(optimizeColliders), false, false);
            SetVis(nameof(arrayStatusDisplay), false, false);
        }

        private void UpdatePawVisibility(bool refreshWindow)
        {
            if (!_isEligible)
            {
                HideAllPawFields();
                return;
            }

            int total = TotalPanelCount;
            bool isArray = BasePanelCount > 1;
            bool radial = IsRadialMode;

            SetVis(nameof(panelCount), true, false);
            SetVis(nameof(arrayModeOpt), isArray, false);
            SetVis(nameof(spacing), isArray && !radial, false);
            SetVis(nameof(mirroredPair), isArray && !radial, false);
            SetVis(nameof(axisMode), isArray, false);
            SetVis(nameof(radiusOffset), isArray && radial, false);
            SetVis(nameof(angleOffsetDeg), isArray && radial, false);
            SetVis(nameof(optimizeColliders), total > 4, false);
            SetVis(nameof(arrayStatusDisplay), total > 1, total > 1);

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
            int total = TotalPanelCount;
            if (total <= 1)
            {
                arrayStatusDisplay = string.Empty;
                return;
            }

            string desc = IsRadialMode
                ? $"{total}x Radial"
                : (UseMirroredPair ? $"{BasePanelCount}x2 Mirrored ({total})" : $"{total}x Linear");

            if (HighLogic.LoadedSceneIsFlight && _solarPanel != null && _deployPart != null &&
                (_deployPart.deployState == ModuleDeployablePart.DeployState.EXTENDED || !_deployPart.useAnimation))
            {
                arrayStatusDisplay = _planetEclipsed
                    ? $"{desc} | Eclipse"
                    : $"{desc} | {_litCount}/{total} lit";
            }
            else
            {
                arrayStatusDisplay = desc;
            }
        }

        private void OnRebuildParamChanged(BaseField f, object oldVal)
        {
            if (_suppressCallbacks) return;
            float pc = panelCount;
            string am = arrayModeOpt;
            bool mp = mirroredPair;
            ApplyToSelfAndSymmetry(m =>
            {
                m.panelCount = pc;
                m.arrayModeOpt = am;
                m.mirroredPair = mp;
                m.RebuildArray(recalculateDragCubes: true, refreshPAW: true);
            });
            NotifyEditorModified();
        }

        private void OnAxisOrPoseChanged(BaseField f, object oldVal)
        {
            if (_suppressCallbacks) return;
            string ax = axisMode;
            float sp = spacing;
            float ro = radiusOffset;
            float ao = angleOffsetDeg;
            ApplyToSelfAndSymmetry(m =>
            {
                m.axisMode = ax;
                m.spacing = sp;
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
                    BPNPTransformUtils.ApplyUniformColliderLod(m._slotRoots, opt, 4);
            });
        }

        private void ApplyToSelfAndSymmetry(Action<ModuleBPNPDeployableArray> action)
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
                        var other = sym.FindModuleImplementing<ModuleBPNPDeployableArray>();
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
