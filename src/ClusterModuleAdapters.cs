using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace BestPartIsNoPart
{
    /// <summary>
    /// Cached once-at-startup soft reflection metadata for optional third-party mods
    /// (Waterfall, TweakScale, B9PartSwitch, SystemHeat, DeployableEngines, Restock, FFT).
    /// Zero hard DLL dependencies and zero runtime reflection lookups during Flight.
    /// </summary>
    internal static class SoftInterop
    {
        private static bool _initialized;

        // TweakScale
        public static Type TweakScaleType;
        public static FieldInfo TsCurrentScaleFactor;
        public static MethodInfo TsCalculateCostAndMass;
        public static MethodInfo TsCallHandlers;
        public static MethodInfo TsOnStartApplyScale;

        // B9PartSwitch
        public static Type B9PartSwitchType;
        public static MethodInfo B9OnPartModelChanged;
        public static MethodInfo B9UpdateSubtype;
        public static MethodInfo B9UpdateOnStart;
        public static PropertyInfo B9CurrentSubtypeName;

        // Waterfall
        public static Type WaterfallModuleType;
        public static Type WaterfallEffectType;
        public static PropertyInfo WfFXProp;
        public static MethodInfo WfGetEffectTransforms;
        public static MethodInfo WfInitialize;

        // SystemHeat
        public static Type SystemHeatEngineType;
        public static FieldInfo ShEngineSystemPower;
        public static Type SystemHeatType;
        public static FieldInfo ShVolume;
        public static Type SystemHeatRadiatorType;
        public static FieldInfo ShRadTempCurve;
        public static FieldInfo ShRadConvectiveArea;

        // DeployableEngines
        public static Type AdvLookAtType;
        public static FieldInfo AdvLookAtConstraints;
        public static FieldInfo AdvLcRotatorsName;
        public static FieldInfo AdvLcTargetName;
        public static FieldInfo AdvLcConstrained;
        public static FieldInfo AdvLcConstraintScale;

        public static Type DeployableEngineType;
        public static FieldInfo DepEngineAnimName;
        public static FieldInfo DepEngineStates;
        public static MethodInfo DepSetUpAnimation;

        // Restock
        public static Type RestockConstraintsType;
        public static FieldInfo RestockConstraintsList;
        public static Type RestockLookAtType;
        public static FieldInfo RestockLookAtRotatorName;
        public static FieldInfo RestockLookAtTargetName;
        public static Type RestockCopyPosType;
        public static FieldInfo RestockCopyPosMoverName;
        public static FieldInfo RestockCopyPosTargetName;
        public static FieldInfo RestockCopyPosLocal;
        public static Type RestockCopyRotType;
        public static FieldInfo RestockCopyRotRotatorName;
        public static FieldInfo RestockCopyRotTargetName;
        public static FieldInfo RestockCopyRotLocal;

        // FarFutureTechnologies
        public static Type FftChargeableEngineType;
        public static FieldInfo FftChargeGoal;
        public static FieldInfo FftChargeRate;

        // Stock private/internal helpers
        public static MethodInfo ColorChangerStart;
        public static MethodInfo ColorChangerUpdateColor;
        public static FieldInfo ColorChangerRenderers;
        public static Func<ModuleColorChanger, Color> GetColorChangerColor;
        public static MethodInfo PartVariantsRefresh;
        public static MethodInfo RcsFindThrusters;
        public static MethodInfo RcsSetupFX;
        public static FieldInfo LightMeshRendererField;
        public static FieldInfo LightFlareRendererField;
        public static FieldInfo LightBrightnessLevelsField;
        public static FieldInfo PartRendererListsCreated;
        public static FieldInfo PartHighlightRenderer;
        public static MethodInfo PartCreateRendererLists;

        // Deployable parts & KopernicusSolarPanel
        public static FieldInfo DeployableAnim;
        public static FieldInfo SolarOrigEffMult;
        public static FieldInfo SolarPlanetLayerMask;
        public static FieldInfo SolarDefaultLayerMask;
        public static Type KopernicusSolarPanelType;
        public static FieldInfo KspSolarNominalRate;
        public static FieldInfo KspSolarTrackedSun;
        public static MethodInfo KspSolarDisableScenario;

        // Kerbal portrait camera
        public static MethodInfo KerbalAvatarUpdate;
        public static MethodInfo KerbalSeatCamUpdate;

        public static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

            // TweakScale
            TweakScaleType = AccessTools.TypeByName("TweakScale.TweakScale");
            if (TweakScaleType != null)
            {
                TsCurrentScaleFactor = TweakScaleType.GetField("currentScaleFactor", any);
                TsCalculateCostAndMass = TweakScaleType.GetMethod("CalculateCostAndMass", any, null, new[] { typeof(bool) }, null);
                TsCallHandlers = TweakScaleType.GetMethod("CallHandlers", any);
                TsOnStartApplyScale = TweakScaleType.GetMethod("OnStart_ApplyScale", any);
            }

            // B9PartSwitch
            B9PartSwitchType = AccessTools.TypeByName("B9PartSwitch.ModuleB9PartSwitch");
            if (B9PartSwitchType != null)
            {
                B9OnPartModelChanged = B9PartSwitchType.GetMethod("OnPartModelChanged", any);
                B9UpdateSubtype = B9PartSwitchType.GetMethod("UpdateSubtype", any);
                B9UpdateOnStart = B9PartSwitchType.GetMethod("UpdateOnStart", any);
                B9CurrentSubtypeName = B9PartSwitchType.GetProperty("CurrentSubtypeName", any);
            }

            // Waterfall
            WaterfallModuleType = AccessTools.TypeByName("Waterfall.ModuleWaterfallFX");
            WaterfallEffectType = AccessTools.TypeByName("Waterfall.WaterfallEffect");
            if (WaterfallModuleType != null && WaterfallEffectType != null)
            {
                WfFXProp = WaterfallModuleType.GetProperty("FX", any);
                WfGetEffectTransforms = WaterfallEffectType.GetMethod("GetEffectTransforms", any);
                WfInitialize = WaterfallModuleType.GetMethod("Initialize", any);
            }

            // SystemHeat
            SystemHeatEngineType = AccessTools.TypeByName("SystemHeat.ModuleSystemHeatEngine");
            if (SystemHeatEngineType != null)
                ShEngineSystemPower = SystemHeatEngineType.GetField("systemPower", any);

            SystemHeatType = AccessTools.TypeByName("SystemHeat.ModuleSystemHeat");
            if (SystemHeatType != null)
                ShVolume = SystemHeatType.GetField("volume", any);

            SystemHeatRadiatorType = AccessTools.TypeByName("SystemHeat.ModuleSystemHeatRadiator");
            if (SystemHeatRadiatorType != null)
            {
                ShRadTempCurve = SystemHeatRadiatorType.GetField("temperatureCurve", any);
                ShRadConvectiveArea = SystemHeatRadiatorType.GetField("convectiveArea", any);
            }

            // DeployableEngines
            AdvLookAtType = AccessTools.TypeByName("DeployableEngines.ModuleAdvancedLookAtConstraint");
            if (AdvLookAtType != null)
            {
                AdvLookAtConstraints = AdvLookAtType.GetField("constraints", any);
                Type lcType = AdvLookAtType.GetNestedType("LookConstraint", any);
                if (lcType != null)
                {
                    AdvLcRotatorsName = lcType.GetField("rotatorsName", any);
                    AdvLcTargetName = lcType.GetField("targetName", any);
                    AdvLcConstrained = lcType.GetField("constrained", any);
                    AdvLcConstraintScale = lcType.GetField("constraintScale", any);
                }
            }

            DeployableEngineType = AccessTools.TypeByName("DeployableEngines.ModuleDeployableEngine");
            if (DeployableEngineType != null)
            {
                DepEngineAnimName = DeployableEngineType.GetField("EngineAnimationName", any);
                DepEngineStates = DeployableEngineType.GetField("engineStates", any);
                DepSetUpAnimation = DeployableEngineType.GetMethod("SetUpAnimation", any);
            }

            // Restock constraints
            RestockConstraintsType = AccessTools.TypeByName("Restock.ModuleRestockConstraints");
            if (RestockConstraintsType != null)
            {
                RestockConstraintsList = RestockConstraintsType.GetField("_constraints", any);

                RestockLookAtType = AccessTools.TypeByName("Restock.Constraints.LookAtConstraint");
                if (RestockLookAtType != null)
                {
                    RestockLookAtRotatorName = RestockLookAtType.GetField("rotatorsName", any);
                    RestockLookAtTargetName = RestockLookAtType.GetField("targetName", any);
                }

                RestockCopyPosType = AccessTools.TypeByName("Restock.Constraints.CopyPositionConstraint");
                if (RestockCopyPosType != null)
                {
                    RestockCopyPosMoverName = RestockCopyPosType.GetField("moversName", any);
                    RestockCopyPosTargetName = RestockCopyPosType.GetField("targetName", any);
                    RestockCopyPosLocal = RestockCopyPosType.GetField("local", any);
                }

                RestockCopyRotType = AccessTools.TypeByName("Restock.Constraints.CopyRotationConstraint");
                if (RestockCopyRotType != null)
                {
                    RestockCopyRotRotatorName = RestockCopyRotType.GetField("rotatorsName", any);
                    RestockCopyRotTargetName = RestockCopyRotType.GetField("targetName", any);
                    RestockCopyRotLocal = RestockCopyRotType.GetField("local", any);
                }
            }

            // FarFutureTechnologies
            FftChargeableEngineType = AccessTools.TypeByName("FarFutureTechnologies.ModuleChargeableEngine");
            if (FftChargeableEngineType != null)
            {
                FftChargeGoal = FftChargeableEngineType.GetField("ChargeGoal", any);
                FftChargeRate = FftChargeableEngineType.GetField("ChargeRate", any);
            }

            // Stock helpers
            ColorChangerStart = typeof(ModuleColorChanger).GetMethod("Start", any);
            ColorChangerUpdateColor = typeof(ModuleColorChanger).GetMethod("UpdateColor", any, null, new[] { typeof(MaterialPropertyBlock) }, null);
            ColorChangerRenderers = typeof(ModuleColorChanger).GetField("renderers", any);
            FieldInfo ccColorField = typeof(ModuleColorChanger).GetField("color", any);
            if (ccColorField != null)
            {
                try
                {
                    var param = System.Linq.Expressions.Expression.Parameter(typeof(ModuleColorChanger), "cc");
                    var fieldExpr = System.Linq.Expressions.Expression.Field(param, ccColorField);
                    GetColorChangerColor = System.Linq.Expressions.Expression
                        .Lambda<Func<ModuleColorChanger, Color>>(fieldExpr, param)
                        .Compile();
                }
                catch { GetColorChangerColor = null; }
            }
            PartVariantsRefresh = typeof(ModulePartVariants).GetMethod("RefreshVariant", any);
            RcsFindThrusters = typeof(ModuleRCS).GetMethod("FindThrusters", any);
            RcsSetupFX = typeof(ModuleRCS).GetMethod("SetupFX", any);
            LightMeshRendererField = typeof(ModuleLight).GetField("lightMeshRenderer", any);
            LightFlareRendererField = typeof(ModuleLight).GetField("flareRenderer", any);
            LightBrightnessLevelsField = typeof(ModuleLight).GetField("brightnessLevels", any);
            PartRendererListsCreated = typeof(Part).GetField("rendererlistscreated", any);
            PartHighlightRenderer = typeof(Part).GetField("highlightRenderer", any);
            PartCreateRendererLists = typeof(Part).GetMethod("CreateRendererLists", any);

            // Deployable parts & KopernicusSolarPanel
            DeployableAnim = typeof(ModuleDeployablePart).GetField("anim", any);
            SolarOrigEffMult = typeof(ModuleDeployableSolarPanel).GetField("originalEfficiencyMultiplier", any);
            SolarPlanetLayerMask = typeof(ModuleDeployableSolarPanel).GetField("planetLayerMask", any);
            SolarDefaultLayerMask = typeof(ModuleDeployableSolarPanel).GetField("defaultLayerMask", any);

            KopernicusSolarPanelType = AccessTools.TypeByName("Kopernicus.Components.KopernicusSolarPanel");
            if (KopernicusSolarPanelType != null)
            {
                KspSolarNominalRate = KopernicusSolarPanelType.GetField("nominalRate", any);
                KspSolarTrackedSun = KopernicusSolarPanelType.GetField("trackedSun", any);
                KspSolarDisableScenario = KopernicusSolarPanelType.GetMethod("DisableScenario", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            }

            // Kerbal portrait camera
            KerbalAvatarUpdate = typeof(Kerbal).GetMethod("kerbalAvatarUpdate", any);
            KerbalSeatCamUpdate = typeof(Kerbal).GetMethod("kerbalSeatCamUpdate", any, null, new[] { typeof(Camera) }, null);
        }
    }

    /// <summary>
    /// Zero-GC O(1) registry of clustered engine parts whose shut-down rings or diff-throttled nozzles
    /// must NOT have their ModuleColorChanger _EmissiveColor/_TintColor leaked onto Part.mpb
    /// (preventing Part.SetHighlight and Part.temperatureRenderer from lighting up dead outer nozzles!).
    /// </summary>
    internal static class ClusterColorChangerGuard
    {
        public static bool HasIsolatedParts;
        private static readonly HashSet<int> IsolatedPartIds = new HashSet<int>();
        private static readonly Dictionary<MaterialPropertyBlock, Part> IsolatedMpbToPart = new Dictionary<MaterialPropertyBlock, Part>(4);
        private static MaterialPropertyBlock _isolatedMpb;

        public static void SetIsolated(Part part, bool isolated)
        {
            if (part == null) return;
            int id = part.GetInstanceID();
            if (isolated)
            {
                IsolatedPartIds.Add(id);
                IsolatedMpbToPart[part.mpb] = part;
            }
            else
            {
                IsolatedPartIds.Remove(id);
                IsolatedMpbToPart.Remove(part.mpb);
            }

            HasIsolatedParts = IsolatedPartIds.Count > 0;
        }

        public static bool IsIsolated(int partInstanceId)
        {
            return HasIsolatedParts && IsolatedPartIds.Contains(partInstanceId);
        }

        public static bool TryGetIsolatedPart(MaterialPropertyBlock mpb, out Part part)
        {
            if (!HasIsolatedParts || mpb == null)
            {
                part = null;
                return false;
            }
            return IsolatedMpbToPart.TryGetValue(mpb, out part) && part != null;
        }

        public static MaterialPropertyBlock GetScratchMpb()
        {
            if (_isolatedMpb == null) _isolatedMpb = new MaterialPropertyBlock();
            return _isolatedMpb;
        }
    }

    internal enum FlatConstraintKind : byte
    {
        StockLookAt = 0,
        AdvLookAt = 1,
        AdvLookAtConstrained = 2,
        RestockLookAt = 3,
        CopyPosWorld = 4,
        CopyPosLocal = 5,
        CopyRotWorld = 6,
        CopyRotLocal = 7
    }

    internal struct FlatConstraint
    {
        public FlatConstraintKind Kind;
        public Transform Mover;
        public Transform Target;
        public Vector3 AxisScales;
    }

    internal struct ThrottleAnimMirror
    {
        public FXModuleAnimateThrottle Source;
        public AnimationState[] CloneStates;
        public int[] CloneSlotIndices;
    }

    internal struct WaterfallSlotBinding
    {
        public int SlotIndex;
        public Transform EffectRoot;
        public Vector3 BaseScale;
        public Light[] Lights;
        public int[] OriginalCullingMasks;
    }

    internal sealed class ColorChangerBinding
    {
        public ModuleColorChanger Module;
        public List<Renderer> LiveRenderersList;
        public Renderer[] AllRenderers;
        public int[] RendererSlotIndex;
        public int[] RendererGroupIndex; // 0 = Center, 1 = Inner, 2 = Outer
        public float[] LastAppliedFactor;
        public float[] RingState;        // Current thermal/glow state [0..1] per ring group (0..2)
        public float[] RingLastPainted;  // Last painted state per ring group (dirty threshold)
        public float[] RingTarget;       // Target state per ring group (0 when ring off, liveScalar when ring on)
        public float LastFullLuma;
        public float FadeRate;           // Units/sec for ring cooldown & warmup
        public Color ZeroColor;
        public bool IsFastThrottleGlow;
        public bool IsGroupManaged;      // True when any ring differs from live ModuleColorChanger state
    }

    internal sealed class EngineBaseline
    {
        public ModuleEngines Engine;
        public float BaseMinThrust;
        public float BaseMaxThrust;
        public float[] BaseSubMultipliers; // Normalized multipliers for 1 single engine's thrustTransforms
        public int[] TransformToSlotIndex; // Parallel to Engine.thrustTransforms (future-ready for differential pitch/yaw TVC!)
        public float[] TransformBaseShare; // Parallel to Engine.thrustTransforms (single-engine share per transform)
    }

    internal sealed class AlternatorBaseline
    {
        public ModuleAlternator Alternator;
        public float BaseOutputRate;
        public double[] BaseResourceRates;
    }

    internal sealed class JettisonBaseline
    {
        public ModuleJettison Jettison;
        public bool OriginalShroudHideOverride;
        public bool OriginalAllowShroudToggle;
    }

    internal sealed class FloatFieldBaseline
    {
        public PartModule Module;
        public FieldInfo Field;
        public float BaseValue;
        public bool ScaleByActiveCount; // true = activeCount (e.g. SystemHeatEngine), false = totalCount (e.g. SystemHeat volume / ChargeGoal)
    }

    /// <summary>
    /// Manages scaling, transform discovery, per-clone constraints, throttle animation sync,
    /// Waterfall per-ring plumes/lights, and third-party module baselines for one part.
    /// </summary>
    internal sealed class ClusterAdapterState
    {
        public EngineBaseline[] Engines = Array.Empty<EngineBaseline>();
        public AlternatorBaseline[] Alternators = Array.Empty<AlternatorBaseline>();
        public JettisonBaseline[] Jettisons = Array.Empty<JettisonBaseline>();
        public FloatFieldBaseline[] ExtraScalers = Array.Empty<FloatFieldBaseline>();

        public FlatConstraint[] Constraints = Array.Empty<FlatConstraint>();
        public List<MonoBehaviour> SuppressedConstraintModules = new List<MonoBehaviour>(2);

        public ThrottleAnimMirror[] ThrottleMirrors = Array.Empty<ThrottleAnimMirror>();
        public WaterfallSlotBinding[] WaterfallBindings = Array.Empty<WaterfallSlotBinding>();
        public ColorChangerBinding[] ColorChangers = Array.Empty<ColorChangerBinding>();
        private bool[] _lightAllowScratch = Array.Empty<bool>();
        private static MaterialPropertyBlock _sharedMpb;

        public bool BaselinesCaptured;
        private int _externalChangeDepth;

        public bool IsInExternalChange => _externalChangeDepth > 0;
        public bool HasActiveRingGlowFade { get; private set; }
        public bool NeedsPerFrameUpdate => Constraints.Length > 0 || ThrottleMirrors.Length > 0 || HasActiveRingGlowFade;

        /// <summary>
        /// Copies exact 1-engine baselines directly from a source part during Alt-Click / symmetry duplication,
        /// preventing already-multiplied runtime maxThrust values from being re-captured as 1x baselines.
        /// </summary>
        public void CopyBaselinesFrom(ClusterAdapterState source, Part targetPart)
        {
            if (source == null || !source.BaselinesCaptured || targetPart == null) return;
            SoftInterop.EnsureInitialized();

            var targetEngines = targetPart.GetComponents<ModuleEngines>();
            int eLen = Mathf.Min(source.Engines.Length, targetEngines.Length);
            Engines = new EngineBaseline[eLen];
            for (int i = 0; i < eLen; i++)
            {
                EngineBaseline sb = source.Engines[i];
                var subCopy = new float[sb.BaseSubMultipliers.Length];
                Array.Copy(sb.BaseSubMultipliers, subCopy, subCopy.Length);
                Engines[i] = new EngineBaseline
                {
                    Engine = targetEngines[i],
                    BaseMinThrust = sb.BaseMinThrust,
                    BaseMaxThrust = sb.BaseMaxThrust,
                    BaseSubMultipliers = subCopy
                };
            }

            var targetAlts = targetPart.GetComponents<ModuleAlternator>();
            int aLen = Mathf.Min(source.Alternators.Length, targetAlts.Length);
            Alternators = new AlternatorBaseline[aLen];
            for (int i = 0; i < aLen; i++)
            {
                AlternatorBaseline sa = source.Alternators[i];
                var rCopy = new double[sa.BaseResourceRates.Length];
                Array.Copy(sa.BaseResourceRates, rCopy, rCopy.Length);
                Alternators[i] = new AlternatorBaseline
                {
                    Alternator = targetAlts[i],
                    BaseOutputRate = sa.BaseOutputRate,
                    BaseResourceRates = rCopy
                };
            }

            var targetJetts = targetPart.GetComponents<ModuleJettison>();
            int jLen = Mathf.Min(source.Jettisons.Length, targetJetts.Length);
            Jettisons = new JettisonBaseline[jLen];
            for (int i = 0; i < jLen; i++)
            {
                Jettisons[i] = new JettisonBaseline
                {
                    Jettison = targetJetts[i],
                    OriginalShroudHideOverride = source.Jettisons[i].OriginalShroudHideOverride,
                    OriginalAllowShroudToggle = source.Jettisons[i].OriginalAllowShroudToggle
                };
            }

            // Re-bind ExtraScalers to matching target modules
            var extras = new List<FloatFieldBaseline>(source.ExtraScalers.Length);
            for (int i = 0; i < source.ExtraScalers.Length; i++)
            {
                FloatFieldBaseline sf = source.ExtraScalers[i];
                if (sf.Module == null) continue;
                int modIdx = source.FindModuleIndex(sf.Module);
                if (modIdx >= 0 && modIdx < targetPart.Modules.Count && targetPart.Modules[modIdx] != null
                    && targetPart.Modules[modIdx].GetType() == sf.Module.GetType())
                {
                    extras.Add(new FloatFieldBaseline
                    {
                        Module = targetPart.Modules[modIdx],
                        Field = sf.Field,
                        BaseValue = sf.BaseValue,
                        ScaleByActiveCount = sf.ScaleByActiveCount
                    });
                }
            }
            ExtraScalers = extras.ToArray();
            BaselinesCaptured = true;
        }

        private int FindModuleIndex(PartModule mod)
        {
            if (mod == null || mod.part == null) return -1;
            for (int i = 0; i < mod.part.Modules.Count; i++)
            {
                if (mod.part.Modules[i] == mod) return i;
            }
            return -1;
        }

        /// <summary>
        /// Captures pristine 1-engine baselines BEFORE any cluster multiplier is applied.
        /// If the part was already cloned with UEC_Slot_0 present (without OnWasCopied),
        /// falls back to partPrefab engine thrust to guarantee zero double-multiplication.
        /// </summary>
        public void CaptureBaselines(Part part, bool alreadyWrappedFromClone = false)
        {
            if (BaselinesCaptured || part == null) return;
            SoftInterop.EnsureInitialized();

            Part prefab = part.partInfo != null ? part.partInfo.partPrefab : null;
            ModuleEngines[] prefabEngines = prefab != null ? prefab.GetComponents<ModuleEngines>() : null;

            // 1. ModuleEngines
            var engines = part.GetComponents<ModuleEngines>();
            Engines = new EngineBaseline[engines.Length];
            for (int i = 0; i < engines.Length; i++)
            {
                ModuleEngines eng = engines[i];
                ModuleEngines pEng = (alreadyWrappedFromClone && prefabEngines != null && i < prefabEngines.Length) ? prefabEngines[i] : eng;
                var b = new EngineBaseline
                {
                    Engine = eng,
                    BaseMinThrust = pEng.minThrust,
                    BaseMaxThrust = pEng.maxThrust
                };

                var srcMults = (alreadyWrappedFromClone && pEng.thrustTransformMultipliers != null && pEng.thrustTransformMultipliers.Count > 0)
                    ? pEng.thrustTransformMultipliers
                    : eng.thrustTransformMultipliers;

                if (srcMults != null && srcMults.Count > 0)
                {
                    int c = srcMults.Count;
                    b.BaseSubMultipliers = new float[c];
                    float sum = 0f;
                    for (int k = 0; k < c; k++)
                    {
                        b.BaseSubMultipliers[k] = srcMults[k];
                        sum += b.BaseSubMultipliers[k];
                    }
                    if (sum > 0.0001f)
                    {
                        for (int k = 0; k < c; k++)
                            b.BaseSubMultipliers[k] /= sum;
                    }
                    else
                    {
                        float eq = 1f / c;
                        for (int k = 0; k < c; k++)
                            b.BaseSubMultipliers[k] = eq;
                    }
                }
                else
                {
                    b.BaseSubMultipliers = new[] { 1f };
                }

                Engines[i] = b;
            }

            // 2. ModuleAlternator
            var alts = part.GetComponents<ModuleAlternator>();
            Alternators = new AlternatorBaseline[alts.Length];
            for (int i = 0; i < alts.Length; i++)
            {
                ModuleAlternator alt = alts[i];
                var ab = new AlternatorBaseline
                {
                    Alternator = alt,
                    BaseOutputRate = alt.outputRate
                };
                if (alt.resHandler != null && alt.resHandler.outputResources != null)
                {
                    int rc = alt.resHandler.outputResources.Count;
                    ab.BaseResourceRates = new double[rc];
                    for (int r = 0; r < rc; r++)
                        ab.BaseResourceRates[r] = alt.resHandler.outputResources[r].rate;
                }
                else
                {
                    ab.BaseResourceRates = Array.Empty<double>();
                }
                Alternators[i] = ab;
            }

            // 3. ModuleJettison
            var jetts = part.GetComponents<ModuleJettison>();
            Jettisons = new JettisonBaseline[jetts.Length];
            for (int i = 0; i < jetts.Length; i++)
            {
                Jettisons[i] = new JettisonBaseline
                {
                    Jettison = jetts[i],
                    OriginalShroudHideOverride = jetts[i].shroudHideOverride,
                    OriginalAllowShroudToggle = jetts[i].allowShroudToggle
                };
            }

            // 4. Optional mod float scalers (SystemHeat, FFT)
            var extras = new List<FloatFieldBaseline>(4);
            for (int i = 0; i < part.Modules.Count; i++)
            {
                PartModule pm = part.Modules[i];
                if (pm == null) continue;
                Type t = pm.GetType();

                if (SoftInterop.SystemHeatEngineType != null && SoftInterop.SystemHeatEngineType.IsAssignableFrom(t) && SoftInterop.ShEngineSystemPower != null)
                {
                    extras.Add(new FloatFieldBaseline
                    {
                        Module = pm,
                        Field = SoftInterop.ShEngineSystemPower,
                        BaseValue = (float)SoftInterop.ShEngineSystemPower.GetValue(pm),
                        ScaleByActiveCount = true
                    });
                }
                else if (SoftInterop.SystemHeatType != null && SoftInterop.SystemHeatType.IsAssignableFrom(t) && SoftInterop.ShVolume != null)
                {
                    extras.Add(new FloatFieldBaseline
                    {
                        Module = pm,
                        Field = SoftInterop.ShVolume,
                        BaseValue = (float)SoftInterop.ShVolume.GetValue(pm),
                        ScaleByActiveCount = false
                    });
                }
                else if (SoftInterop.FftChargeableEngineType != null && SoftInterop.FftChargeableEngineType.IsAssignableFrom(t))
                {
                    if (SoftInterop.FftChargeGoal != null)
                    {
                        extras.Add(new FloatFieldBaseline
                        {
                            Module = pm,
                            Field = SoftInterop.FftChargeGoal,
                            BaseValue = (float)SoftInterop.FftChargeGoal.GetValue(pm),
                            ScaleByActiveCount = false
                        });
                    }
                    if (SoftInterop.FftChargeRate != null)
                    {
                        extras.Add(new FloatFieldBaseline
                        {
                            Module = pm,
                            Field = SoftInterop.FftChargeRate,
                            BaseValue = (float)SoftInterop.FftChargeRate.GetValue(pm),
                            ScaleByActiveCount = false
                        });
                    }
                }
            }
            ExtraScalers = extras.ToArray();
            BaselinesCaptured = true;
        }

        /// <summary>
        /// Re-entrant guard: restores 1x single-engine values on outermost entry before TweakScale/B9 mutates the part.
        /// </summary>
        public void BeginExternalChange()
        {
            if (!BaselinesCaptured) return;
            if (_externalChangeDepth == 0)
            {
                for (int i = 0; i < Engines.Length; i++)
                {
                    EngineBaseline eb = Engines[i];
                    if (eb.Engine == null) continue;
                    eb.Engine.minThrust = eb.BaseMinThrust;
                    eb.Engine.maxThrust = eb.BaseMaxThrust;
                    SyncFuelFlow(eb.Engine);
                }

                for (int i = 0; i < Alternators.Length; i++)
                {
                    AlternatorBaseline ab = Alternators[i];
                    if (ab.Alternator == null) continue;
                    ab.Alternator.outputRate = ab.BaseOutputRate;
                    if (ab.Alternator.resHandler != null && ab.Alternator.resHandler.outputResources != null)
                    {
                        int rc = Mathf.Min(ab.BaseResourceRates.Length, ab.Alternator.resHandler.outputResources.Count);
                        for (int r = 0; r < rc; r++)
                            ab.Alternator.resHandler.outputResources[r].rate = ab.BaseResourceRates[r];
                    }
                }

                for (int i = 0; i < ExtraScalers.Length; i++)
                {
                    FloatFieldBaseline fb = ExtraScalers[i];
                    if (fb.Module != null)
                        fb.Field.SetValue(fb.Module, fb.BaseValue);
                }
            }
            _externalChangeDepth++;
        }

        /// <summary>
        /// Re-entrant guard: captures updated 1x baselines ONLY when the outermost TweakScale/B9 mutation completes.
        /// Returns true when the outermost change finished and cluster scaling should now be re-applied.
        /// </summary>
        public bool EndExternalChangeAndCapture()
        {
            if (!BaselinesCaptured) return false;
            if (_externalChangeDepth > 0) _externalChangeDepth--;
            if (_externalChangeDepth > 0) return false;

            for (int i = 0; i < Engines.Length; i++)
            {
                EngineBaseline eb = Engines[i];
                if (eb.Engine == null) continue;
                eb.BaseMinThrust = eb.Engine.minThrust;
                eb.BaseMaxThrust = eb.Engine.maxThrust;
            }

            for (int i = 0; i < Alternators.Length; i++)
            {
                AlternatorBaseline ab = Alternators[i];
                if (ab.Alternator == null) continue;
                ab.BaseOutputRate = ab.Alternator.outputRate;
                if (ab.Alternator.resHandler != null && ab.Alternator.resHandler.outputResources != null)
                {
                    int rc = Mathf.Min(ab.BaseResourceRates.Length, ab.Alternator.resHandler.outputResources.Count);
                    for (int r = 0; r < rc; r++)
                        ab.BaseResourceRates[r] = ab.Alternator.resHandler.outputResources[r].rate;
                }
            }

            for (int i = 0; i < ExtraScalers.Length; i++)
            {
                FloatFieldBaseline fb = ExtraScalers[i];
                if (fb.Module != null)
                    fb.BaseValue = (float)fb.Field.GetValue(fb.Module);
            }
            return true;
        }

        /// <summary>
        /// Re-discovers thrustTransforms across all slots and maps each transform index to its owning slotIndex.
        /// </summary>
        public void RebuildEngineTransformMappings(Part part, Transform[] slotRoots)
        {
            if (part == null) return;
            bool isSingle = (slotRoots == null || slotRoots.Length <= 1);

            for (int i = 0; i < Engines.Length; i++)
            {
                EngineBaseline eb = Engines[i];
                ModuleEngines eng = eb.Engine;
                if (eng == null) continue;

                Transform[] found = part.FindModelTransforms(eng.thrustVectorTransformName);
                if (eng.thrustTransforms == null)
                    eng.thrustTransforms = new List<Transform>(found.Length);
                else
                    eng.thrustTransforms.Clear();

                if (eng.thrustTransformMultipliers == null)
                    eng.thrustTransformMultipliers = new List<float>(found.Length);
                else
                    eng.thrustTransformMultipliers.Clear();

                eb.TransformToSlotIndex = new int[found.Length];
                eb.TransformBaseShare = new float[found.Length];

                // Track per-slot occurrence counter so multi-nozzle engines (e.g. RD-107 / verniers)
                // keep their exact BaseSubMultipliers ordering per clone!
                int slotCount = isSingle ? 1 : slotRoots.Length;
                var slotLocalCounter = new int[slotCount];
                int baseSubLen = eb.BaseSubMultipliers.Length;

                for (int k = 0; k < found.Length; k++)
                {
                    Transform tf = found[k];
                    eng.thrustTransforms.Add(tf);

                    int slotIdx = isSingle ? 0 : ResolveSlotIndex(tf, slotRoots);
                    if (slotIdx < 0 || slotIdx >= slotCount) slotIdx = 0;
                    eb.TransformToSlotIndex[k] = slotIdx;

                    int localIdx = slotLocalCounter[slotIdx]++;
                    float share = (localIdx < baseSubLen)
                        ? eb.BaseSubMultipliers[localIdx]
                        : (1f / Mathf.Max(1, baseSubLen));

                    eb.TransformBaseShare[k] = share;
                    eng.thrustTransformMultipliers.Add(share);
                }

                // If stock/RealPlume particle FX (non-Waterfall) is active and transform count changed,
                // keep engine running state preserved.
                if (found.Length == 0)
                    Debug.LogWarning($"[BestPartIsNoPart] No thrustTransforms '{eng.thrustVectorTransformName}' found on {part.name}.");
            }
        }

        /// <summary>
        /// Applies scaled minThrust/maxThrust/fuelFlow, per-slot thrustTransformMultipliers,
        /// alternator rate, and SystemHeat/FFT parameters for the currently active engine slots.
        /// NaN-proof even when activeCount == 0.
        /// </summary>
        public void ApplyActiveScaling(bool[] slotActive, int totalCount, int activeCount)
        {
            if (!BaselinesCaptured) return;
            if (_externalChangeDepth > 0) return;

            // Never allow maxThrust == 0 (KSP divides finalThrust / maxThrust in ThrustUpdate!)
            int effectiveThrustCount = activeCount > 0 ? activeCount : 1;

            for (int i = 0; i < Engines.Length; i++)
            {
                EngineBaseline eb = Engines[i];
                ModuleEngines eng = eb.Engine;
                if (eng == null) continue;

                eng.minThrust = eb.BaseMinThrust * effectiveThrustCount;
                eng.maxThrust = Mathf.Max(0.0001f, eb.BaseMaxThrust * effectiveThrustCount);
                SyncFuelFlow(eng);

                int tCount = eng.thrustTransforms != null ? eng.thrustTransforms.Count : 0;
                if (tCount > 0 && eb.TransformToSlotIndex != null && eb.TransformToSlotIndex.Length == tCount)
                {
                    if (eng.thrustTransformMultipliers.Count != tCount)
                    {
                        eng.thrustTransformMultipliers.Clear();
                        for (int k = 0; k < tCount; k++) eng.thrustTransformMultipliers.Add(0f);
                    }

                    float activeSum = 0f;
                    for (int k = 0; k < tCount; k++)
                    {
                        int sIdx = eb.TransformToSlotIndex[k];
                        bool isOn = (slotActive == null || sIdx < 0 || sIdx >= slotActive.Length)
                            ? true
                            : slotActive[sIdx];
                        float v = isOn ? eb.TransformBaseShare[k] : 0f;
                        eng.thrustTransformMultipliers[k] = v;
                        activeSum += v;
                    }

                    if (activeSum > 0.0001f)
                    {
                        float inv = 1f / activeSum;
                        for (int k = 0; k < tCount; k++)
                            eng.thrustTransformMultipliers[k] *= inv;
                    }
                    else
                    {
                        // All rings disabled: keep balanced non-zero fallback multipliers while engine is shut down
                        float inv = 1f / tCount;
                        for (int k = 0; k < tCount; k++)
                            eng.thrustTransformMultipliers[k] = inv;
                    }
                }
            }

            // Alternators
            for (int i = 0; i < Alternators.Length; i++)
            {
                AlternatorBaseline ab = Alternators[i];
                if (ab.Alternator == null) continue;
                ab.Alternator.outputRate = ab.BaseOutputRate * activeCount;
                if (ab.Alternator.resHandler != null && ab.Alternator.resHandler.outputResources != null)
                {
                    int rc = Mathf.Min(ab.BaseResourceRates.Length, ab.Alternator.resHandler.outputResources.Count);
                    for (int r = 0; r < rc; r++)
                        ab.Alternator.resHandler.outputResources[r].rate = ab.BaseResourceRates[r] * activeCount;
                }
            }

            // SystemHeat / FFT
            for (int i = 0; i < ExtraScalers.Length; i++)
            {
                FloatFieldBaseline fb = ExtraScalers[i];
                if (fb.Module == null) continue;
                int mult = fb.ScaleByActiveCount ? activeCount : totalCount;
                fb.Field.SetValue(fb.Module, fb.BaseValue * mult);
            }
        }

        private static void SyncFuelFlow(ModuleEngines eng)
        {
            if (eng == null || eng.atmosphereCurve == null) return;
            double ispVac = eng.atmosphereCurve.Evaluate(0f);
            double denom = ispVac * eng.g;
            if (denom > 0.0001)
            {
                eng.maxFuelFlow = (float)(eng.maxThrust / denom);
                eng.minFuelFlow = (float)(eng.minThrust / denom);
            }
        }

        /// <summary>
        /// Re-initializes all ModuleGimbal components while preserving user limiter/lock/axis settings.
        /// </summary>
        public static void ReinitGimbals(Part part, PartModule.StartState state)
        {
            if (part == null) return;
            var gimbals = part.GetComponents<ModuleGimbal>();
            for (int i = 0; i < gimbals.Length; i++)
            {
                ModuleGimbal g = gimbals[i];
                if (g == null) continue;

                float limiter = g.gimbalLimiter;
                bool locked = g.gimbalLock;
                bool pitch = g.enablePitch;
                bool yaw = g.enableYaw;
                bool roll = g.enableRoll;

                // Reset gimbal transforms to previous initRots before re-scanning so we don't bake in an active deflection
                if (g.gimbalTransforms != null && g.initRots != null)
                {
                    int oldCount = Mathf.Min(g.gimbalTransforms.Count, g.initRots.Count);
                    for (int k = 0; k < oldCount; k++)
                    {
                        if (g.gimbalTransforms[k] != null)
                            g.gimbalTransforms[k].localRotation = g.initRots[k];
                    }
                }

                g.gimbalTransforms = null;
                g.initRots = null;
                g.OnStart(state);

                g.gimbalLimiter = limiter;
                g.gimbalLock = locked;
                g.enablePitch = pitch;
                g.enableYaw = yaw;
                g.enableRoll = roll;
            }
        }

        /// <summary>
        /// Suppresses stock shrouds when clustered (N > 1), restores them when Single (N == 1).
        /// </summary>
        public void ApplyShroudState(Part part, Transform modelRoot, HashSet<string> shroudNames, bool suppress)
        {
            for (int i = 0; i < Jettisons.Length; i++)
            {
                JettisonBaseline jb = Jettisons[i];
                if (jb.Jettison == null) continue;

                if (suppress)
                {
                    jb.Jettison.shroudHideOverride = true;
                    jb.Jettison.allowShroudToggle = false;
                    BaseField fld = jb.Jettison.Fields["shroudHideOverride"];
                    if (fld != null) fld.guiActiveEditor = false;
                }
                else
                {
                    jb.Jettison.shroudHideOverride = jb.OriginalShroudHideOverride;
                    jb.Jettison.allowShroudToggle = jb.OriginalAllowShroudToggle;
                    BaseField fld = jb.Jettison.Fields["shroudHideOverride"];
                    if (fld != null) fld.guiActiveEditor = jb.OriginalAllowShroudToggle;
                }
            }

            if (suppress)
                ClusterGeometryBuilder.SetShroudTransformsActive(modelRoot, shroudNames, false);
        }

        /// <summary>
        /// Refreshes ModuleColorChanger, ModuleDeployableEngine, and B9PartSwitch transform caches after cloning.
        /// </summary>
        public static void RefreshVisualModules(Part part, bool notifyB9)
        {
            if (part == null) return;
            SoftInterop.EnsureInitialized();

            // 1. ModuleColorChanger (nozzle heat emissive glow)
            if (SoftInterop.ColorChangerStart != null)
            {
                var changers = part.GetComponents<ModuleColorChanger>();
                for (int i = 0; i < changers.Length; i++)
                {
                    try { SoftInterop.ColorChangerStart.Invoke(changers[i], null); }
                    catch { /* ignore safe fallback */ }
                }
            }

            // 2. DeployableEngines.ModuleDeployableEngine (extendable nozzles)
            if (SoftInterop.DeployableEngineType != null && SoftInterop.DepSetUpAnimation != null && SoftInterop.DepEngineAnimName != null && SoftInterop.DepEngineStates != null)
            {
                for (int i = 0; i < part.Modules.Count; i++)
                {
                    PartModule pm = part.Modules[i];
                    if (pm != null && SoftInterop.DeployableEngineType.IsAssignableFrom(pm.GetType()))
                    {
                        try
                        {
                            string animName = SoftInterop.DepEngineAnimName.GetValue(pm) as string;
                            if (!string.IsNullOrEmpty(animName))
                            {
                                object states = SoftInterop.DepSetUpAnimation.Invoke(pm, new object[] { animName, part });
                                SoftInterop.DepEngineStates.SetValue(pm, states);
                            }
                        }
                        catch { /* ignore safe fallback */ }
                    }
                }
            }

            // 3. Notify B9PartSwitch so its subtypes re-index newly cloned transforms
            if (notifyB9 && SoftInterop.B9PartSwitchType != null && SoftInterop.B9OnPartModelChanged != null)
            {
                for (int i = 0; i < part.Modules.Count; i++)
                {
                    PartModule pm = part.Modules[i];
                    if (pm != null && SoftInterop.B9PartSwitchType.IsAssignableFrom(pm.GetType()))
                    {
                        try { SoftInterop.B9OnPartModelChanged.Invoke(pm, null); }
                        catch { /* ignore safe fallback */ }
                    }
                }
            }
        }

        /// <summary>
        /// Rebuilds the zero-GC per-clone constraint table (Stock FXModuleLookAtConstraint,
        /// DeployableEngines ModuleAdvancedLookAtConstraint, Restock ModuleRestockConstraints)
        /// and FXModuleAnimateThrottle clone animation mirrors.
        /// </summary>
        public void RebuildPerCloneAnimatorsAndConstraints(Part part, Transform[] slotRoots)
        {
            RestoreSuppressedConstraintModules();
            Constraints = Array.Empty<FlatConstraint>();
            ThrottleMirrors = Array.Empty<ThrottleAnimMirror>();

            if (part == null || slotRoots == null || slotRoots.Length <= 1) return;
            SoftInterop.EnsureInitialized();

            var flatList = new List<FlatConstraint>(slotRoots.Length * 4);
            var tempMovers = new List<Transform>(4);

            // A. Stock FXModuleLookAtConstraint
            var stockLookAts = part.GetComponents<FXModuleLookAtConstraint>();
            for (int m = 0; m < stockLookAts.Length; m++)
            {
                FXModuleLookAtConstraint mod = stockLookAts[m];
                if (mod == null || mod.ObjectsList == null || mod.ObjectsList.Count == 0) continue;

                bool builtAny = false;
                for (int c = 0; c < mod.ObjectsList.Count; c++)
                {
                    var co = mod.ObjectsList[c];
                    if (co == null || string.IsNullOrEmpty(co.targetName) || string.IsNullOrEmpty(co.rotatorsName)) continue;

                    for (int s = 0; s < slotRoots.Length; s++)
                    {
                        Transform slotRoot = slotRoots[s];
                        Transform target = ClusterGeometryBuilder.FindChildRecursive(slotRoot, co.targetName);
                        if (target == null) continue;

                        tempMovers.Clear();
                        ClusterGeometryBuilder.FindChildrenRecursive(slotRoot, co.rotatorsName, tempMovers);
                        for (int k = 0; k < tempMovers.Count; k++)
                        {
                            flatList.Add(new FlatConstraint
                            {
                                Kind = FlatConstraintKind.StockLookAt,
                                Mover = tempMovers[k],
                                Target = target
                            });
                            builtAny = true;
                        }
                    }
                }

                if (builtAny)
                {
                    mod.enabled = false;
                    SuppressedConstraintModules.Add(mod);
                }
            }

            // B. DeployableEngines.ModuleAdvancedLookAtConstraint
            if (SoftInterop.AdvLookAtType != null && SoftInterop.AdvLookAtConstraints != null && SoftInterop.AdvLcRotatorsName != null && SoftInterop.AdvLcTargetName != null)
            {
                for (int m = 0; m < part.Modules.Count; m++)
                {
                    PartModule pm = part.Modules[m];
                    if (pm == null || !SoftInterop.AdvLookAtType.IsAssignableFrom(pm.GetType())) continue;

                    var listObj = SoftInterop.AdvLookAtConstraints.GetValue(pm) as IList;
                    if (listObj == null || listObj.Count == 0) continue;

                    bool builtAny = false;
                    for (int c = 0; c < listObj.Count; c++)
                    {
                        object lc = listObj[c];
                        if (lc == null) continue;
                        string rotName = SoftInterop.AdvLcRotatorsName.GetValue(lc) as string;
                        string tgtName = SoftInterop.AdvLcTargetName.GetValue(lc) as string;
                        if (string.IsNullOrEmpty(rotName) || string.IsNullOrEmpty(tgtName)) continue;

                        bool constrained = SoftInterop.AdvLcConstrained != null && (bool)SoftInterop.AdvLcConstrained.GetValue(lc);
                        Vector3 scales = SoftInterop.AdvLcConstraintScale != null ? (Vector3)SoftInterop.AdvLcConstraintScale.GetValue(lc) : Vector3.zero;

                        for (int s = 0; s < slotRoots.Length; s++)
                        {
                            Transform slotRoot = slotRoots[s];
                            Transform rot = ClusterGeometryBuilder.FindChildRecursive(slotRoot, rotName);
                            Transform tgt = ClusterGeometryBuilder.FindChildRecursive(slotRoot, tgtName);
                            if (rot == null || tgt == null) continue;

                            flatList.Add(new FlatConstraint
                            {
                                Kind = constrained ? FlatConstraintKind.AdvLookAtConstrained : FlatConstraintKind.AdvLookAt,
                                Mover = rot,
                                Target = tgt,
                                AxisScales = scales
                            });
                            builtAny = true;
                        }
                    }

                    if (builtAny)
                    {
                        pm.enabled = false;
                        SuppressedConstraintModules.Add(pm);
                    }
                }
            }

            // C. Restock.ModuleRestockConstraints
            if (SoftInterop.RestockConstraintsType != null && SoftInterop.RestockConstraintsList != null)
            {
                for (int m = 0; m < part.Modules.Count; m++)
                {
                    PartModule pm = part.Modules[m];
                    if (pm == null || !SoftInterop.RestockConstraintsType.IsAssignableFrom(pm.GetType())) continue;

                    var listObj = SoftInterop.RestockConstraintsList.GetValue(pm) as IList;
                    if (listObj == null || listObj.Count == 0) continue;

                    bool builtAny = false;
                    for (int c = 0; c < listObj.Count; c++)
                    {
                        object item = listObj[c];
                        if (item == null) continue;
                        Type ct = item.GetType();

                        if (ct == SoftInterop.RestockLookAtType && SoftInterop.RestockLookAtRotatorName != null && SoftInterop.RestockLookAtTargetName != null)
                        {
                            string rName = SoftInterop.RestockLookAtRotatorName.GetValue(item) as string;
                            string tName = SoftInterop.RestockLookAtTargetName.GetValue(item) as string;
                            AddSimplePairConstraints(flatList, slotRoots, rName, tName, FlatConstraintKind.RestockLookAt, ref builtAny);
                        }
                        else if (ct == SoftInterop.RestockCopyPosType && SoftInterop.RestockCopyPosMoverName != null && SoftInterop.RestockCopyPosTargetName != null)
                        {
                            string mName = SoftInterop.RestockCopyPosMoverName.GetValue(item) as string;
                            string tName = SoftInterop.RestockCopyPosTargetName.GetValue(item) as string;
                            bool isLocal = SoftInterop.RestockCopyPosLocal != null && (bool)SoftInterop.RestockCopyPosLocal.GetValue(item);
                            AddSimplePairConstraints(flatList, slotRoots, mName, tName, isLocal ? FlatConstraintKind.CopyPosLocal : FlatConstraintKind.CopyPosWorld, ref builtAny);
                        }
                        else if (ct == SoftInterop.RestockCopyRotType && SoftInterop.RestockCopyRotRotatorName != null && SoftInterop.RestockCopyRotTargetName != null)
                        {
                            string rName = SoftInterop.RestockCopyRotRotatorName.GetValue(item) as string;
                            string tName = SoftInterop.RestockCopyRotTargetName.GetValue(item) as string;
                            bool isLocal = SoftInterop.RestockCopyRotLocal != null && (bool)SoftInterop.RestockCopyRotLocal.GetValue(item);
                            AddSimplePairConstraints(flatList, slotRoots, rName, tName, isLocal ? FlatConstraintKind.CopyRotLocal : FlatConstraintKind.CopyRotWorld, ref builtAny);
                        }
                    }

                    if (builtAny)
                    {
                        pm.enabled = false;
                        SuppressedConstraintModules.Add(pm);
                    }
                }
            }

            Constraints = flatList.ToArray();

            // D. FXModuleAnimateThrottle clone mirrors (stock only animates first Animation component!)
            var throttleAnims = part.GetComponents<FXModuleAnimateThrottle>();
            if (throttleAnims.Length > 0)
            {
                var mirrors = new List<ThrottleAnimMirror>(throttleAnims.Length);
                for (int t = 0; t < throttleAnims.Length; t++)
                {
                    FXModuleAnimateThrottle src = throttleAnims[t];
                    if (src == null || string.IsNullOrEmpty(src.animationName)) continue;

                    var states = new List<AnimationState>(slotRoots.Length);
                    var slotIndices = new List<int>(slotRoots.Length);
                    for (int s = 1; s < slotRoots.Length; s++)
                    {
                        var anims = slotRoots[s].GetComponentsInChildren<Animation>(true);
                        for (int a = 0; a < anims.Length; a++)
                        {
                            Animation anim = anims[a];
                            if (anim == null) continue;
                            AnimationState st = anim[src.animationName];
                            if (st == null) continue;

                            st.layer = src.layer;
                            st.wrapMode = (WrapMode)src.animWrapMode;
                            st.speed = 0f;
                            st.enabled = true;
                            anim.Play(src.animationName);
                            states.Add(st);
                            slotIndices.Add(s);
                        }
                    }

                    if (states.Count > 0)
                    {
                        mirrors.Add(new ThrottleAnimMirror
                        {
                            Source = src,
                            CloneStates = states.ToArray(),
                            CloneSlotIndices = slotIndices.ToArray()
                        });
                    }
                }
                ThrottleMirrors = mirrors.ToArray();
            }
        }

        private static void AddSimplePairConstraints(
            List<FlatConstraint> dst,
            Transform[] slotRoots,
            string moverName,
            string targetName,
            FlatConstraintKind kind,
            ref bool builtAny)
        {
            if (string.IsNullOrEmpty(moverName) || string.IsNullOrEmpty(targetName)) return;
            for (int s = 0; s < slotRoots.Length; s++)
            {
                Transform slotRoot = slotRoots[s];
                Transform mover = ClusterGeometryBuilder.FindChildRecursive(slotRoot, moverName);
                Transform target = ClusterGeometryBuilder.FindChildRecursive(slotRoot, targetName);
                if (mover == null || target == null) continue;

                dst.Add(new FlatConstraint
                {
                    Kind = kind,
                    Mover = mover,
                    Target = target
                });
                builtAny = true;
            }
        }

        public void RestoreSuppressedConstraintModules()
        {
            for (int i = 0; i < SuppressedConstraintModules.Count; i++)
            {
                if (SuppressedConstraintModules[i] != null)
                    SuppressedConstraintModules[i].enabled = true;
            }
            SuppressedConstraintModules.Clear();
        }

        /// <summary>
        /// Zero-GC LateUpdate runner for per-clone gimbal pistons and throttle glow animations.
        /// Only invoked when NeedsPerFrameUpdate is true.
        /// </summary>
        public void TickConstraintsAndMirrors(Transform partTransform, bool[] slotActive)
        {
            // 1. Per-clone constraints
            int cLen = Constraints.Length;
            if (cLen > 0)
            {
                Vector3 partUp = partTransform.up;
                for (int i = 0; i < cLen; i++)
                {
                    FlatConstraint fc = Constraints[i];
                    if (fc.Mover == null || fc.Target == null) continue;

                    switch (fc.Kind)
                    {
                        case FlatConstraintKind.StockLookAt:
                            fc.Mover.LookAt(fc.Target, partUp);
                            break;

                        case FlatConstraintKind.AdvLookAt:
                        {
                            Vector3 dir = fc.Target.position - fc.Mover.position;
                            if (dir.sqrMagnitude > 1e-8f)
                                fc.Mover.rotation = Quaternion.LookRotation(dir, fc.Target.up);
                            break;
                        }

                        case FlatConstraintKind.AdvLookAtConstrained:
                        {
                            if (fc.Mover.parent != null)
                            {
                                Vector3 localTgt = fc.Mover.parent.InverseTransformPoint(fc.Target.position);
                                Vector3 dir = localTgt - fc.Mover.localPosition;
                                if (dir.sqrMagnitude > 1e-8f)
                                {
                                    Vector3 tgtEuler = Quaternion.LookRotation(dir).eulerAngles;
                                    Vector3 curEuler = fc.Mover.localRotation.eulerAngles;
                                    Vector3 s = fc.AxisScales;
                                    fc.Mover.localRotation = Quaternion.Euler(
                                        s.x * curEuler.x + (1f - s.x) * tgtEuler.x,
                                        s.y * curEuler.y + (1f - s.y) * tgtEuler.y,
                                        s.z * curEuler.z + (1f - s.z) * tgtEuler.z);
                                }
                            }
                            break;
                        }

                        case FlatConstraintKind.RestockLookAt:
                        {
                            Vector3 dir = fc.Target.position - fc.Mover.position;
                            if (dir.sqrMagnitude > 1e-8f)
                                fc.Mover.rotation = Quaternion.LookRotation(dir, fc.Mover.up);
                            break;
                        }

                        case FlatConstraintKind.CopyPosWorld:
                            fc.Mover.position = fc.Target.position;
                            break;

                        case FlatConstraintKind.CopyPosLocal:
                            fc.Mover.localPosition = fc.Target.localPosition;
                            break;

                        case FlatConstraintKind.CopyRotWorld:
                            fc.Mover.rotation = fc.Target.rotation;
                            break;

                        case FlatConstraintKind.CopyRotLocal:
                            fc.Mover.localRotation = fc.Target.localRotation;
                            break;
                    }
                }
            }

            // 2. FXModuleAnimateThrottle clone sync (respects shut-down ring slots)
            int mLen = ThrottleMirrors.Length;
            for (int i = 0; i < mLen; i++)
            {
                ThrottleAnimMirror tm = ThrottleMirrors[i];
                if (tm.Source == null) continue;
                float val = tm.Source.animState;
                AnimationState[] states = tm.CloneStates;
                int[] slotIds = tm.CloneSlotIndices;
                for (int k = 0; k < states.Length; k++)
                {
                    if (states[k] == null) continue;
                    int sIdx = (slotIds != null && k < slotIds.Length) ? slotIds[k] : 0;
                    bool isOn = (slotActive == null || sIdx < 0 || sIdx >= slotActive.Length) || slotActive[sIdx];
                    states[k].normalizedTime = isOn ? val : 0f;
                }
            }
        }

        /// <summary>
        /// Maps all active ModuleWaterfallFX effect transforms on the part to their owning slot index
        /// and collects plume lights for ring shutdown + GPU light optimization.
        /// </summary>
        public void BindWaterfallEffects(Part part, Transform[] slotRoots, bool[] slotActive, bool optimizeLights)
        {
            WaterfallBindings = Array.Empty<WaterfallSlotBinding>();
            if (part == null || slotRoots == null || slotRoots.Length <= 1) return;
            SoftInterop.EnsureInitialized();
            if (SoftInterop.WaterfallModuleType == null || SoftInterop.WfFXProp == null || SoftInterop.WfGetEffectTransforms == null)
                return;

            var bindings = new List<WaterfallSlotBinding>(slotRoots.Length * 2);

            for (int m = 0; m < part.Modules.Count; m++)
            {
                PartModule pm = part.Modules[m];
                if (pm == null || !SoftInterop.WaterfallModuleType.IsAssignableFrom(pm.GetType())) continue;

                var fxList = SoftInterop.WfFXProp.GetValue(pm) as IList;
                if (fxList == null) continue;

                for (int f = 0; f < fxList.Count; f++)
                {
                    object fx = fxList[f];
                    if (fx == null) continue;

                    var effectTransforms = SoftInterop.WfGetEffectTransforms.Invoke(fx, null) as List<Transform>;
                    if (effectTransforms == null) continue;

                    for (int e = 0; e < effectTransforms.Count; e++)
                    {
                        Transform efRoot = effectTransforms[e];
                        if (efRoot == null) continue;

                        int slotIdx = ResolveSlotIndex(efRoot, slotRoots);
                        if (slotIdx < 0) continue;

                        Light[] lights = efRoot.GetComponentsInChildren<Light>(true);
                        int[] origMasks = lights.Length > 0 ? new int[lights.Length] : Array.Empty<int>();
                        for (int l = 0; l < lights.Length; l++)
                        {
                            int mask = lights[l].cullingMask;
                            origMasks[l] = mask == 0 ? ~0 : mask;
                        }

                        bindings.Add(new WaterfallSlotBinding
                        {
                            SlotIndex = slotIdx,
                            EffectRoot = efRoot,
                            BaseScale = efRoot.localScale,
                            Lights = lights,
                            OriginalCullingMasks = origMasks
                        });
                    }
                }
            }

            WaterfallBindings = bindings.ToArray();
            ApplyWaterfallRingVisibilityAndLights(slotRoots.Length, slotActive, optimizeLights);
        }

        /// <summary>
        /// Toggles Waterfall plumes (and caps redundant real-time plume Lights) cleanly per slot.
        /// Zero allocations when toggling rings in Flight.
        /// </summary>
        public void ApplyWaterfallRingVisibilityAndLights(int slotCount, bool[] slotActive, bool optimizeLights)
        {
            if (WaterfallBindings.Length == 0) return;

            // Choose up to 4 evenly spaced ACTIVE slots to emit real-time pixel light when optimizeLights is on
            bool[] allowLight = null;
            if (optimizeLights && slotCount > 4)
            {
                if (_lightAllowScratch.Length < slotCount)
                    _lightAllowScratch = new bool[slotCount];
                else
                    Array.Clear(_lightAllowScratch, 0, slotCount);
                allowLight = _lightAllowScratch;
                int activeTotal = 0;
                for (int s = 0; s < slotCount; s++)
                {
                    if (slotActive == null || s >= slotActive.Length || slotActive[s])
                        activeTotal++;
                }

                if (activeTotal <= 4)
                {
                    for (int s = 0; s < slotCount; s++)
                        allowLight[s] = true;
                }
                else
                {
                    // Pick first active slot plus up to 3 evenly spaced active slots
                    float step = (float)activeTotal / 4f;
                    int nextTarget = 0;
                    int seenActive = 0;
                    int picked = 0;
                    for (int s = 0; s < slotCount && picked < 4; s++)
                    {
                        bool isOn = (slotActive == null || s >= slotActive.Length || slotActive[s]);
                        if (!isOn) continue;

                        if (seenActive >= nextTarget)
                        {
                            allowLight[s] = true;
                            picked++;
                            nextTarget = Mathf.FloorToInt(picked * step);
                        }
                        seenActive++;
                    }
                }
            }

            for (int i = 0; i < WaterfallBindings.Length; i++)
            {
                WaterfallSlotBinding b = WaterfallBindings[i];
                if (b.EffectRoot == null) continue;

                bool isOn = (slotActive == null || b.SlotIndex < 0 || b.SlotIndex >= slotActive.Length)
                    ? true
                    : slotActive[b.SlotIndex];

                if (b.EffectRoot.gameObject.activeSelf != isOn)
                    b.EffectRoot.gameObject.SetActive(isOn);

                if (b.Lights != null && b.Lights.Length > 0)
                {
                    bool keepLight = isOn && (allowLight == null || (b.SlotIndex >= 0 && b.SlotIndex < allowLight.Length && allowLight[b.SlotIndex]));
                    for (int l = 0; l < b.Lights.Length; l++)
                    {
                        Light lt = b.Lights[l];
                        if (lt == null) continue;
                        lt.cullingMask = keepLight ? b.OriginalCullingMasks[l] : 0;
                    }
                }
            }
        }

        /// <summary>
        /// Zero-GC per-slot Waterfall plume feedback during Differential Thrust Steering.
        /// Scales plume length &amp; width directly from slot throttle factor u in [0, 1],
        /// and cleanly extinguishes (SetActive(false)) plumes when u &lt;= 0.03 (e.g. Min Throttle Floor = 0%).
        /// </summary>
        public void ApplyWaterfallPlumeModulation(float[] slotFactors, bool[] slotActive, int slotCount)
        {
            int len = WaterfallBindings.Length;
            if (len == 0 || slotFactors == null) return;

            for (int i = 0; i < len; i++)
            {
                WaterfallSlotBinding b = WaterfallBindings[i];
                if (b.EffectRoot == null || b.SlotIndex < 0 || b.SlotIndex >= slotCount) continue;

                bool ringOn = (slotActive == null || b.SlotIndex >= slotActive.Length) || slotActive[b.SlotIndex];
                if (!ringOn)
                {
                    if (b.EffectRoot.gameObject.activeSelf)
                        b.EffectRoot.gameObject.SetActive(false);
                    continue;
                }

                float u = slotFactors[b.SlotIndex];
                if (u <= 0.03f)
                {
                    if (b.EffectRoot.gameObject.activeSelf)
                        b.EffectRoot.gameObject.SetActive(false);
                    continue;
                }

                if (!b.EffectRoot.gameObject.activeSelf)
                    b.EffectRoot.gameObject.SetActive(true);

                float lenScale = 0.15f + 0.85f * u;
                float widScale = 0.45f + 0.55f * Mathf.Sqrt(u);

                float tx = b.BaseScale.x * widScale;
                float ty = b.BaseScale.y * widScale;
                float tz = b.BaseScale.z * lenScale;

                Vector3 ls = b.EffectRoot.localScale;
                if (Mathf.Abs(ls.z - tz) > 0.004f || Mathf.Abs(ls.x - tx) > 0.004f)
                {
                    ls.x = tx;
                    ls.y = ty;
                    ls.z = tz;
                    b.EffectRoot.localScale = ls;
                }
            }
        }

        public void ResetWaterfallPlumeModulation(bool[] slotActive)
        {
            int len = WaterfallBindings.Length;
            for (int i = 0; i < len; i++)
            {
                WaterfallSlotBinding b = WaterfallBindings[i];
                if (b.EffectRoot == null) continue;

                bool ringOn = (slotActive == null || b.SlotIndex < 0 || b.SlotIndex >= slotActive.Length) || slotActive[b.SlotIndex];
                if (b.EffectRoot.gameObject.activeSelf != ringOn)
                    b.EffectRoot.gameObject.SetActive(ringOn);

                Vector3 ls = b.EffectRoot.localScale;
                if ((ls - b.BaseScale).sqrMagnitude > 1e-6f)
                    b.EffectRoot.localScale = b.BaseScale;
            }
        }

        /// <summary>
        /// Captures each ModuleColorChanger's renderer list mapped by slot &amp; ring group so shut-down rings
        /// smoothly cool down (and re-ignited rings smoothly warm back up) using the engine's exact color curves,
        /// while isolating Part.mpb and auto-sleeping to 0.000 ms CPU once transitions finish!
        /// </summary>
        public void BindColorChangers(Part part, Transform[] slotRoots, ClusterSlot[] layoutSlots, bool[] slotActive)
        {
            ColorChangers = Array.Empty<ColorChangerBinding>();
            HasActiveRingGlowFade = false;
            if (part == null || slotRoots == null || slotRoots.Length <= 1) return;
            SoftInterop.EnsureInitialized();
            if (SoftInterop.ColorChangerRenderers == null) return;

            var mods = part.GetComponents<ModuleColorChanger>();
            if (mods == null || mods.Length == 0) return;

            var list = new List<ColorChangerBinding>(mods.Length);
            for (int m = 0; m < mods.Length; m++)
            {
                ModuleColorChanger cc = mods[m];
                if (cc == null || string.IsNullOrEmpty(cc.shaderProperty)) continue;

                var liveList = SoftInterop.ColorChangerRenderers.GetValue(cc) as List<Renderer>;
                if (liveList == null || liveList.Count == 0) continue;

                int rCount = liveList.Count;
                var allRenderers = new Renderer[rCount];
                var slotIds = new int[rCount];
                var groupIds = new int[rCount];
                var lastFactors = new float[rCount];

                for (int r = 0; r < rCount; r++)
                {
                    Renderer rend = liveList[r];
                    allRenderers[r] = rend;
                    int sIdx = rend != null ? ResolveSlotIndex(rend.transform, slotRoots) : -1;
                    slotIds[r] = sIdx;
                    groupIds[r] = (layoutSlots != null && sIdx >= 0 && sIdx < layoutSlots.Length)
                        ? (int)layoutSlots[sIdx].Group
                        : 0;
                    lastFactors[r] = 1f;
                }

                Color zeroCol = EvaluateColorChangerAt(cc, 0f);
                bool isFastThrottle =
                    !cc.useRate ||
                    cc.animRate >= 0.5f ||
                    (cc.includedRenderers != null && cc.includedRenderers.Count > 0) ||
                    (!string.IsNullOrEmpty(cc.moduleID) && cc.moduleID.IndexOf("throttle", StringComparison.OrdinalIgnoreCase) >= 0);

                // Smooth physical fade speed:
                // - Fast combustion chamber glow (EngineCore / useRate=false): swift 0.25s tail-off (4.0/s)
                // - Slow metallic nozzle bell heat (_EmissiveColor): matches engine's own thermal inertia (clamped >= 0.06/s so cooldown is visible & smooth ~8-16s)
                float fadeRate = isFastThrottle
                    ? 4.0f
                    : Mathf.Clamp(cc.animRate > 0.001f ? cc.animRate * 2.0f : 0.12f, 0.06f, 0.45f);

                float initLive = ReadColorChangerLiveScalar(cc);
                var ringState = new float[3];
                var ringLast = new float[3];
                var ringTarget = new float[3];
                for (int g = 0; g < 3; g++)
                {
                    bool gOn = IsGroupActive(layoutSlots, slotActive, g);
                    ringState[g] = gOn ? initLive : 0f;
                    ringTarget[g] = ringState[g];
                    ringLast[g] = -1f;
                }

                list.Add(new ColorChangerBinding
                {
                    Module = cc,
                    LiveRenderersList = liveList,
                    AllRenderers = allRenderers,
                    RendererSlotIndex = slotIds,
                    RendererGroupIndex = groupIds,
                    LastAppliedFactor = lastFactors,
                    RingState = ringState,
                    RingLastPainted = ringLast,
                    RingTarget = ringTarget,
                    FadeRate = fadeRate,
                    ZeroColor = zeroCol,
                    IsFastThrottleGlow = isFastThrottle
                });
            }

            ColorChangers = list.ToArray();
            ApplyColorChangerRingStates(part, layoutSlots, slotActive, immediate: true);
        }

        private static bool IsGroupActive(ClusterSlot[] layoutSlots, bool[] slotActive, int groupIdx)
        {
            if (layoutSlots == null || slotActive == null) return true;
            int len = Mathf.Min(layoutSlots.Length, slotActive.Length);
            for (int i = 0; i < len; i++)
            {
                if ((int)layoutSlots[i].Group == groupIdx)
                    return slotActive[i];
            }
            return true;
        }

        private static float ReadColorChangerLiveScalar(ModuleColorChanger cc)
        {
            if (cc == null) return 0f;
            if (cc.useRate)
                return Mathf.Clamp01(cc.CurrentRateState);

            // For non-rate throttle glow (e.g. CryoEngines throttleColor), derive scalar from current live color
            if (SoftInterop.GetColorChangerColor != null)
            {
                Color live = SoftInterop.GetColorChangerColor(cc);
                float maxCh = Mathf.Max(live.r, Mathf.Max(live.g, live.b));
                if (cc.alphaOnly) maxCh = live.a;
                return Mathf.Clamp01(maxCh);
            }
            return cc.GetScalar;
        }

        private static Color EvaluateColorChangerAt(ModuleColorChanger cc, float t)
        {
            t = Mathf.Clamp01(t);
            if (cc.alphaOnly)
            {
                return new Color(
                    cc.redColor,
                    cc.greenColor,
                    cc.blueColor,
                    cc.alphaCurve != null ? cc.alphaCurve.Evaluate(t) : t);
            }
            return new Color(
                cc.redCurve != null ? cc.redCurve.Evaluate(t) : t,
                cc.greenCurve != null ? cc.greenCurve.Evaluate(t) : t,
                cc.blueCurve != null ? cc.blueCurve.Evaluate(t) : t,
                cc.alphaCurve != null ? cc.alphaCurve.Evaluate(t) : t);
        }

        /// <summary>
        /// Updates per-ring target glow states when rings are toggled.
        /// When immediate == false (normal Flight toggle), shut-down rings retain their current heat and
        /// smoothly cool down to 0, while re-ignited rings smoothly warm up from their current heat!
        /// </summary>
        public void ApplyColorChangerRingStates(Part part, ClusterSlot[] layoutSlots, bool[] slotActive, bool immediate = false)
        {
            if (ColorChangers.Length == 0)
            {
                HasActiveRingGlowFade = false;
                if (part != null) ClusterColorChangerGuard.SetIsolated(part, false);
                return;
            }
            if (_sharedMpb == null) _sharedMpb = new MaterialPropertyBlock();

            bool anySlotDisabled = false;
            if (slotActive != null)
            {
                for (int i = 0; i < slotActive.Length; i++)
                {
                    if (!slotActive[i]) { anySlotDisabled = true; break; }
                }
            }

            bool anyFading = false;

            for (int c = 0; c < ColorChangers.Length; c++)
            {
                ColorChangerBinding b = ColorChangers[c];
                if (b.Module == null || b.LiveRenderersList == null) continue;

                float liveScalar = ReadColorChangerLiveScalar(b.Module);
                int propId = b.Module.shaderPropertyInt != 0
                    ? b.Module.shaderPropertyInt
                    : Shader.PropertyToID(b.Module.shaderProperty);
                b.LastFullLuma = -1f;

                bool groupNeedsCustomState = false;
                for (int g = 0; g < 3; g++)
                {
                    bool gOn = IsGroupActive(layoutSlots, slotActive, g);
                    float target = gOn ? liveScalar : 0f;
                    b.RingTarget[g] = target;

                    if (immediate)
                    {
                        b.RingState[g] = target;
                    }
                    else
                    {
                        // If a ring was previously following live ModuleColorChanger cleanly and was just shut off,
                        // make sure its starting heat reflects the actual live heat BEFORE starting cooldown!
                        if (!gOn && b.RingLastPainted[g] < 0f)
                            b.RingState[g] = liveScalar;
                    }

                    if (!gOn || Mathf.Abs(b.RingState[g] - liveScalar) > 0.004f)
                        groupNeedsCustomState = true;
                    if (Mathf.Abs(b.RingState[g] - target) > 0.004f)
                        anyFading = true;
                }

                b.IsGroupManaged = groupNeedsCustomState || anySlotDisabled;

                // Rebuild LiveRenderersList: only groups that are ON AND already synced with liveScalar
                // stay directly driven by stock ModuleColorChanger; cooling/warming/cold groups are driven by RingState!
                b.LiveRenderersList.Clear();

                if (b.IsGroupManaged && part != null)
                    part.mpb.SetColor(propId, b.ZeroColor);

                for (int r = 0; r < b.AllRenderers.Length; r++)
                {
                    Renderer rend = b.AllRenderers[r];
                    if (rend == null) continue;

                    int g = b.RendererGroupIndex[r];
                    bool gOn = IsGroupActive(layoutSlots, slotActive, g);
                    bool syncedToLive = gOn && Mathf.Abs(b.RingState[g] - liveScalar) <= 0.004f;

                    if (syncedToLive)
                    {
                        b.LiveRenderersList.Add(rend);
                        b.LastAppliedFactor[r] = 1f;
                        b.RingLastPainted[g] = -1f; // Indicates synced to live
                    }
                    else
                    {
                        Color col = EvaluateColorChangerAt(b.Module, b.RingState[g]);
                        rend.GetPropertyBlock(_sharedMpb);
                        _sharedMpb.SetColor(propId, col);
                        rend.SetPropertyBlock(_sharedMpb);
                        b.LastAppliedFactor[r] = b.RingState[g];
                        b.RingLastPainted[g] = b.RingState[g];
                    }
                }
            }

            HasActiveRingGlowFade = anyFading;
            if (part != null)
                ClusterColorChangerGuard.SetIsolated(part, anySlotDisabled || anyFading);
        }

        /// <summary>
        /// Zero-GC per-frame smooth thermal cooldown &amp; warmup tick (only runs while HasActiveRingGlowFade == true!).
        /// Automatically clears HasActiveRingGlowFade to false once all rings finish cooling/warming,
        /// allowing ModuleBPNPEngineCluster to drop back to enabled = false (0.000 ms CPU)!
        /// </summary>
        public void TickRingGlowFades(Part part, ClusterSlot[] layoutSlots, bool[] slotActive, float dt)
        {
            if (!HasActiveRingGlowFade || ColorChangers.Length == 0 || dt <= 0f)
            {
                HasActiveRingGlowFade = false;
                return;
            }
            if (_sharedMpb == null) _sharedMpb = new MaterialPropertyBlock();

            bool anyStillFading = false;
            bool anySlotDisabled = false;
            if (slotActive != null)
            {
                for (int i = 0; i < slotActive.Length; i++)
                {
                    if (!slotActive[i]) { anySlotDisabled = true; break; }
                }
            }

            for (int c = 0; c < ColorChangers.Length; c++)
            {
                ColorChangerBinding b = ColorChangers[c];
                if (b.Module == null || b.LiveRenderersList == null) continue;

                float liveScalar = ReadColorChangerLiveScalar(b.Module);
                int propId = b.Module.shaderPropertyInt != 0
                    ? b.Module.shaderPropertyInt
                    : Shader.PropertyToID(b.Module.shaderProperty);
                float maxStep = b.FadeRate * dt;

                bool needRebuildLiveList = false;
                bool g0Repaint = false, g1Repaint = false, g2Repaint = false;

                for (int g = 0; g < 3; g++)
                {
                    bool gOn = IsGroupActive(layoutSlots, slotActive, g);
                    float target = gOn ? liveScalar : 0f;
                    b.RingTarget[g] = target;

                    // If already synced directly to stock ModuleColorChanger (RingLastPainted < 0 and ring is ON), track liveScalar
                    if (gOn && b.RingLastPainted[g] < 0f)
                    {
                        b.RingState[g] = liveScalar;
                        continue;
                    }

                    float cur = b.RingState[g];
                    float next = Mathf.MoveTowards(cur, target, maxStep);
                    b.RingState[g] = next;

                    bool reachedTarget = Mathf.Abs(next - target) <= 0.003f;
                    if (reachedTarget)
                    {
                        next = target;
                        b.RingState[g] = next;
                        if (gOn)
                        {
                            // Warmup complete! Hand this ring back to stock ModuleColorChanger directly!
                            b.RingLastPainted[g] = -1f;
                            needRebuildLiveList = true;
                        }
                        else if (Mathf.Abs(b.RingLastPainted[g] - next) > 0.0005f)
                        {
                            // Final clean paint at 0.0 (cold dark metal)
                            if (g == 0) g0Repaint = true;
                            else if (g == 1) g1Repaint = true;
                            else g2Repaint = true;
                        }
                    }
                    else
                    {
                        anyStillFading = true;
                        if (b.RingLastPainted[g] < 0f || Mathf.Abs(b.RingLastPainted[g] - next) >= 0.012f)
                        {
                            if (g == 0) g0Repaint = true;
                            else if (g == 1) g1Repaint = true;
                            else g2Repaint = true;
                        }
                    }
                }

                if (needRebuildLiveList)
                {
                    b.LiveRenderersList.Clear();
                    for (int r = 0; r < b.AllRenderers.Length; r++)
                    {
                        Renderer rend = b.AllRenderers[r];
                        if (rend == null) continue;
                        int g = b.RendererGroupIndex[r];
                        if (b.RingLastPainted[g] < 0f)
                        {
                            b.LiveRenderersList.Add(rend);
                            Color liveCol = EvaluateColorChangerAt(b.Module, liveScalar);
                            rend.GetPropertyBlock(_sharedMpb);
                            _sharedMpb.SetColor(propId, liveCol);
                            rend.SetPropertyBlock(_sharedMpb);
                        }
                    }
                }

                if (g0Repaint || g1Repaint || g2Repaint)
                {
                    Color c0 = g0Repaint ? EvaluateColorChangerAt(b.Module, b.RingState[0]) : Color.black;
                    Color c1 = g1Repaint ? EvaluateColorChangerAt(b.Module, b.RingState[1]) : Color.black;
                    Color c2 = g2Repaint ? EvaluateColorChangerAt(b.Module, b.RingState[2]) : Color.black;

                    for (int r = 0; r < b.AllRenderers.Length; r++)
                    {
                        Renderer rend = b.AllRenderers[r];
                        if (rend == null) continue;
                        int g = b.RendererGroupIndex[r];
                        if ((g == 0 && g0Repaint) || (g == 1 && g1Repaint) || (g == 2 && g2Repaint))
                        {
                            Color col = g == 0 ? c0 : (g == 1 ? c1 : c2);
                            rend.GetPropertyBlock(_sharedMpb);
                            _sharedMpb.SetColor(propId, col);
                            rend.SetPropertyBlock(_sharedMpb);
                        }
                    }

                    if (g0Repaint) b.RingLastPainted[0] = b.RingState[0];
                    if (g1Repaint) b.RingLastPainted[1] = b.RingState[1];
                    if (g2Repaint) b.RingLastPainted[2] = b.RingState[2];
                }
            }

            HasActiveRingGlowFade = anyStillFading;
            if (!anyStillFading && !anySlotDisabled && part != null)
                ClusterColorChangerGuard.SetIsolated(part, false);
        }

        /// <summary>
        /// Re-stamps exact per-ring colors (active, cooling down, warming up, or cold) immediately after
        /// Part.SetHighlight or MaterialColorUpdater.Update writes shared Part.mpb, eliminating all flicker!
        /// </summary>
        public void ReapplyColorChangerStatesAfterPartMpb(Part part)
        {
            if (ColorChangers.Length == 0 || part == null) return;
            if (_sharedMpb == null) _sharedMpb = new MaterialPropertyBlock();

            for (int c = 0; c < ColorChangers.Length; c++)
            {
                ColorChangerBinding b = ColorChangers[c];
                if (b.Module == null) continue;

                int propId = b.Module.shaderPropertyInt != 0
                    ? b.Module.shaderPropertyInt
                    : Shader.PropertyToID(b.Module.shaderProperty);
                Color liveCol = SoftInterop.GetColorChangerColor != null
                    ? SoftInterop.GetColorChangerColor(b.Module)
                    : EvaluateColorChangerAt(b.Module, ReadColorChangerLiveScalar(b.Module));

                Color c0 = b.RingLastPainted[0] < 0f ? liveCol : EvaluateColorChangerAt(b.Module, b.RingState[0]);
                Color c1 = b.RingLastPainted[1] < 0f ? liveCol : EvaluateColorChangerAt(b.Module, b.RingState[1]);
                Color c2 = b.RingLastPainted[2] < 0f ? liveCol : EvaluateColorChangerAt(b.Module, b.RingState[2]);

                for (int r = 0; r < b.AllRenderers.Length; r++)
                {
                    Renderer rend = b.AllRenderers[r];
                    if (rend == null) continue;
                    int g = b.RendererGroupIndex[r];
                    Color col = g == 0 ? c0 : (g == 1 ? c1 : c2);
                    // Only touch renderers that actually have a non-zero color to preserve
                    if (col == b.ZeroColor) continue;
                    rend.GetPropertyBlock(_sharedMpb);
                    _sharedMpb.SetColor(propId, col);
                    rend.SetPropertyBlock(_sharedMpb);
                }
            }
        }

        /// <summary>
        /// Modulates fast throttle-glow renderers (e.g. EngineCore inside CryoEngines/ReStock nozzles)
        /// per slot during Differential Thrust Steering so throttled-down nozzles visibly dim/extinguish.
        /// Isolates Part.mpb and only touches MaterialPropertyBlock when a slot's throttle factor changes by &gt; 0.04.
        /// </summary>
        public void ApplyColorChangerDiffModulation(Part part, float[] slotFactors, bool[] slotActive, int slotCount)
        {
            if (ColorChangers.Length == 0 || slotFactors == null) return;
            if (_sharedMpb == null) _sharedMpb = new MaterialPropertyBlock();

            if (part != null)
                ClusterColorChangerGuard.SetIsolated(part, true);

            for (int c = 0; c < ColorChangers.Length; c++)
            {
                ColorChangerBinding b = ColorChangers[c];
                if (!b.IsFastThrottleGlow || b.Module == null || b.LiveRenderersList == null) continue;

                Color fullColor = SoftInterop.GetColorChangerColor != null
                    ? SoftInterop.GetColorChangerColor(b.Module)
                    : Color.white;
                int propId = b.Module.shaderPropertyInt != 0
                    ? b.Module.shaderPropertyInt
                    : Shader.PropertyToID(b.Module.shaderProperty);
                float fullLuma = fullColor.r + fullColor.g + fullColor.b;
                bool lumaChanged = Mathf.Abs(b.LastFullLuma - fullLuma) > 0.04f;
                if (lumaChanged) b.LastFullLuma = fullLuma;

                if (part != null)
                    part.mpb.SetColor(propId, b.ZeroColor);

                b.LiveRenderersList.Clear();

                for (int r = 0; r < b.AllRenderers.Length; r++)
                {
                    Renderer rend = b.AllRenderers[r];
                    if (rend == null) continue;

                    int sIdx = b.RendererSlotIndex[r];
                    bool ringOn = (slotActive == null || sIdx < 0 || sIdx >= slotActive.Length) || slotActive[sIdx];
                    if (!ringOn) continue;

                    float u = (sIdx >= 0 && sIdx < slotCount) ? slotFactors[sIdx] : 1f;
                    if (u >= 0.96f)
                    {
                        b.LiveRenderersList.Add(rend);
                        if (b.LastAppliedFactor[r] < 0.96f || lumaChanged)
                        {
                            rend.GetPropertyBlock(_sharedMpb);
                            _sharedMpb.SetColor(propId, fullColor);
                            rend.SetPropertyBlock(_sharedMpb);
                            b.LastAppliedFactor[r] = 1f;
                        }
                    }
                    else
                    {
                        float targetFactor = u <= 0.03f ? 0f : u;
                        if (lumaChanged || Mathf.Abs(b.LastAppliedFactor[r] - targetFactor) > 0.04f)
                        {
                            Color cVal = Color.Lerp(b.ZeroColor, fullColor, targetFactor);
                            rend.GetPropertyBlock(_sharedMpb);
                            _sharedMpb.SetColor(propId, cVal);
                            rend.SetPropertyBlock(_sharedMpb);
                            b.LastAppliedFactor[r] = targetFactor;
                        }
                    }
                }
            }
        }

        public void ResetColorChangerDiffModulation(Part part, ClusterSlot[] layoutSlots, bool[] slotActive)
        {
            if (ColorChangers.Length == 0) return;
            ApplyColorChangerRingStates(part, layoutSlots, slotActive, immediate: false);
        }

        /// <summary>
        /// Smartly coordinates ModuleGimbal when Differential Thrust Steering is enabled:
        /// disables ONLY gimbal axes that are genuinely covered by Differential Thrust (pitchCovered / yawCovered),
        /// while keeping Roll AND any uncovered Pitch/Yaw axis (e.g. a 1-row Twin or 3-core line) active on Gimbal!
        /// Preserves original enablePitch/Yaw/Roll in savedGimbalMask for lossless restore across quicksave/load.
        /// </summary>
        public static void ApplyGimbalAxisCoordination(
            Part part,
            bool diffEnabled,
            bool autoUncoveredGimbalMode,
            bool pitchCoveredByDiff,
            bool yawCoveredByDiff,
            ref int savedGimbalMask)
        {
            if (part == null) return;
            var gimbals = part.GetComponents<ModuleGimbal>();
            if (gimbals == null || gimbals.Length == 0) return;

            if (diffEnabled && autoUncoveredGimbalMode && (pitchCoveredByDiff || yawCoveredByDiff))
            {
                if (savedGimbalMask < 0)
                {
                    ModuleGimbal g0 = gimbals[0];
                    savedGimbalMask =
                        (g0.enablePitch ? 1 : 0) |
                        (g0.enableYaw ? 2 : 0) |
                        (g0.enableRoll ? 4 : 0);
                }

                bool origPitch = (savedGimbalMask & 1) != 0;
                bool origYaw = (savedGimbalMask & 2) != 0;

                for (int i = 0; i < gimbals.Length; i++)
                {
                    ModuleGimbal g = gimbals[i];
                    if (g == null) continue;
                    g.enablePitch = !pitchCoveredByDiff && origPitch;
                    g.enableYaw = !yawCoveredByDiff && origYaw;
                    g.enableRoll = true;
                }
            }
            else if (savedGimbalMask >= 0)
            {
                bool origPitch = (savedGimbalMask & 1) != 0;
                bool origYaw = (savedGimbalMask & 2) != 0;
                bool origRoll = (savedGimbalMask & 4) != 0;

                for (int i = 0; i < gimbals.Length; i++)
                {
                    ModuleGimbal g = gimbals[i];
                    if (g == null) continue;
                    g.enablePitch = origPitch;
                    g.enableYaw = origYaw;
                    g.enableRoll = origRoll;
                }

                savedGimbalMask = -1;
            }
        }

        /// <summary>
        /// Also disables stock/RealPlume particle emitters attached to shut-down slots.
        /// </summary>
        public void ApplyStockParticleRingVisibility(Transform[] slotRoots, bool[] slotActive)
        {
            if (slotRoots == null || slotActive == null) return;
            for (int i = 0; i < Engines.Length; i++)
            {
                EngineBaseline eb = Engines[i];
                if (eb.Engine == null || eb.Engine.thrustTransforms == null || eb.TransformToSlotIndex == null) continue;

                int count = Mathf.Min(eb.Engine.thrustTransforms.Count, eb.TransformToSlotIndex.Length);
                for (int k = 0; k < count; k++)
                {
                    Transform tt = eb.Engine.thrustTransforms[k];
                    if (tt == null) continue;
                    int sIdx = eb.TransformToSlotIndex[k];
                    bool isOn = (sIdx < 0 || sIdx >= slotActive.Length) || slotActive[sIdx];

                    var psList = tt.GetComponentsInChildren<ParticleSystem>(true);
                    for (int p = 0; p < psList.Length; p++)
                    {
                        ParticleSystem ps = psList[p];
                        if (ps == null) continue;
                        // Skip Waterfall-owned particle systems (handled by WaterfallBindings)
                        if (IsUnderWaterfallFX(ps.transform, tt)) continue;
                        var emission = ps.emission;
                        emission.enabled = isOn;
                        if (!isOn && ps.isPlaying) ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                    }
                }
            }
        }

        private static bool IsUnderWaterfallFX(Transform t, Transform stopAt)
        {
            Transform cur = t;
            while (cur != null && cur != stopAt)
            {
                if (cur.name.StartsWith("Waterfall_FX_", StringComparison.Ordinal)) return true;
                cur = cur.parent;
            }
            return false;
        }

        /// <summary>
        /// Prompts TweakScale (if present on this part) to recalculate its scaled extraMass/extraCost
        /// using our updated IPartMassModifier/IPartCostModifier values.
        /// </summary>
        public static void NotifyTweakScaleMassCost(Part part)
        {
            if (part == null) return;
            SoftInterop.EnsureInitialized();
            if (SoftInterop.TweakScaleType == null || SoftInterop.TsCalculateCostAndMass == null) return;

            for (int i = 0; i < part.Modules.Count; i++)
            {
                PartModule pm = part.Modules[i];
                if (pm != null && SoftInterop.TweakScaleType.IsAssignableFrom(pm.GetType()))
                {
                    try { SoftInterop.TsCalculateCostAndMass.Invoke(pm, new object[] { true }); }
                    catch { /* ignore safe fallback */ }
                    break;
                }
            }
        }

        public static int ResolveSlotIndex(Transform t, Transform[] slotRoots)
        {
            if (t == null || slotRoots == null) return -1;
            Transform cur = t;
            while (cur != null)
            {
                for (int i = 0; i < slotRoots.Length; i++)
                {
                    if (cur == slotRoots[i]) return i;
                }
                cur = cur.parent;
            }
            return -1;
        }
    }
}
