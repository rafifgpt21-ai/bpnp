using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace BestPartIsNoPart
{
    /// <summary>
    /// Initializes conditional Harmony patches once at startup for seamless interoperability
    /// across all BestPartIsNoPart modules (Engine Cluster, Differential Thrust, RCS Array,
    /// Symmetry Merge, and Runtime Part Weld) with TweakScale, B9PartSwitch, ModulePartVariants,
    /// Waterfall, zero-ring ignition checks, and .craft synthetic weld AttachNode resolution.
    /// Zero hard DLL dependencies on optional mods; safe if any third-party mod is absent or removed.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    internal sealed class BPNPHarmonyBootstrap : MonoBehaviour
    {
        private const string HarmonyId = "BestPartIsNoPart.Harmony";
        private static bool _patched;

        private void Awake()
        {
            if (_patched) return;
            _patched = true;

            try
            {
                SoftInterop.EnsureInitialized();
                var harmony = new Harmony(HarmonyId);

                // 1. Stock ModulePartVariants.RefreshVariant -> sync mesh visibility & materials to clones
                if (SoftInterop.PartVariantsRefresh != null)
                {
                    harmony.Patch(
                        SoftInterop.PartVariantsRefresh,
                        postfix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(PartVariants_RefreshVariant_Postfix)));
                }

                // 2. Stock ModuleEngines.Activate -> guard against activating when all cluster rings are OFF
                MethodInfo engineActivate = AccessTools.Method(typeof(ModuleEngines), nameof(ModuleEngines.Activate));
                if (engineActivate != null)
                {
                    harmony.Patch(
                        engineActivate,
                        prefix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(ModuleEngines_Activate_Prefix)));
                }

                // 2b. Stock ModuleEngines.UpdateThrottle -> ultra-fast O(1) cross-part Differential Thrust modulation
                MethodInfo engineUpdateThrottle = AccessTools.Method(typeof(ModuleEngines), nameof(ModuleEngines.UpdateThrottle));
                if (engineUpdateThrottle != null)
                {
                    harmony.Patch(
                        engineUpdateThrottle,
                        postfix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(ModuleEngines_UpdateThrottle_Postfix)));
                }

                // 2c. Stock Part.FindAttachNode(string) -> seamless .craft reload of bpnp_weld_* synthetic AttachNodes
                MethodInfo findAttachNode = AccessTools.Method(typeof(Part), nameof(Part.FindAttachNode), new[] { typeof(string) });
                if (findAttachNode != null)
                {
                    harmony.Patch(
                        findAttachNode,
                        postfix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(Part_FindAttachNode_Postfix)));
                }

                // 3. TweakScale.CallHandlers -> unscale before TweakScale applies exponents, capture & re-apply after
                if (SoftInterop.TsCallHandlers != null)
                {
                    harmony.Patch(
                        SoftInterop.TsCallHandlers,
                        prefix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(ExternalScaler_Prefix)),
                        postfix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(TweakScale_CallHandlers_Postfix)));
                }

                // 4. B9PartSwitch.UpdateSubtype & UpdateOnStart -> sync clones + re-capture stats cleanly
                if (SoftInterop.B9UpdateSubtype != null)
                {
                    harmony.Patch(
                        SoftInterop.B9UpdateSubtype,
                        prefix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(ExternalScaler_Prefix)),
                        postfix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(B9PartSwitch_Update_Postfix)));
                }

                if (SoftInterop.B9UpdateOnStart != null)
                {
                    harmony.Patch(
                        SoftInterop.B9UpdateOnStart,
                        prefix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(ExternalScaler_Prefix)),
                        postfix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(B9PartSwitch_Update_Postfix)));
                }

                // 5. Waterfall.ModuleWaterfallFX.Initialize -> bind per-slot plume roots & optimize lights (runs AFTER TweakScale_Waterfall)
                if (SoftInterop.WfInitialize != null)
                {
                    var wfPostfix = new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(Waterfall_Initialize_Postfix))
                    {
                        priority = Priority.Last
                    };
                    harmony.Patch(SoftInterop.WfInitialize, postfix: wfPostfix);
                }

                Debug.Log("[BestPartIsNoPart] Harmony interop patches initialized successfully.");
            }
            catch (Exception ex)
            {
                Debug.LogError("[BestPartIsNoPart] Failed to initialize Harmony patches: " + ex);
            }
        }

        private static bool IsActiveGameplayScene() => HighLogic.LoadedSceneIsEditor || HighLogic.LoadedSceneIsFlight;

        private static void ExternalScaler_Prefix(PartModule __instance)
        {
            if (__instance == null || __instance.part == null || !IsActiveGameplayScene()) return;
            try
            {
                var mods = __instance.part.Modules;
                for (int i = 0; i < mods.Count; i++)
                {
                    if (mods[i] is IBPNPInteropTarget target)
                        target.OnBeforeExternalModuleChange();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[BestPartIsNoPart] ExternalScaler_Prefix error: " + ex.Message);
            }
        }

        private static void TweakScale_CallHandlers_Postfix(PartModule __instance)
        {
            if (__instance == null || __instance.part == null || !IsActiveGameplayScene()) return;
            try
            {
                var mods = __instance.part.Modules;
                for (int i = 0; i < mods.Count; i++)
                {
                    if (mods[i] is IBPNPInteropTarget target)
                        target.OnAfterTweakScaleChanged();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[BestPartIsNoPart] TweakScale_CallHandlers_Postfix error: " + ex.Message);
            }
        }

        private static void B9PartSwitch_Update_Postfix(PartModule __instance)
        {
            if (__instance == null || __instance.part == null || !IsActiveGameplayScene()) return;
            try
            {
                var mods = __instance.part.Modules;
                for (int i = 0; i < mods.Count; i++)
                {
                    if (mods[i] is IBPNPInteropTarget target)
                        target.OnAfterB9SubtypeChanged();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[BestPartIsNoPart] B9PartSwitch_Update_Postfix error: " + ex.Message);
            }
        }

        private static void PartVariants_RefreshVariant_Postfix(ModulePartVariants __instance)
        {
            if (__instance == null || __instance.part == null || !IsActiveGameplayScene()) return;
            try
            {
                var mods = __instance.part.Modules;
                for (int i = 0; i < mods.Count; i++)
                {
                    if (mods[i] is IBPNPInteropTarget target)
                        target.OnAfterPartVariantRefreshed();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[BestPartIsNoPart] PartVariants_RefreshVariant_Postfix error: " + ex.Message);
            }
        }

        private static void Waterfall_Initialize_Postfix(PartModule __instance)
        {
            if (__instance == null || __instance.part == null || !IsActiveGameplayScene()) return;
            try
            {
                var mods = __instance.part.Modules;
                for (int i = 0; i < mods.Count; i++)
                {
                    if (mods[i] is IBPNPInteropTarget target)
                        target.OnAfterWaterfallInitialized();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[BestPartIsNoPart] Waterfall_Initialize_Postfix error: " + ex.Message);
            }
        }

        private static void ModuleEngines_UpdateThrottle_Postfix(ModuleEngines __instance)
        {
            // Fast path when no vessel has active differential thrust steering: single static bool (~0.5 ns)
            if (!DifferentialThrustRegistry.HasActiveModulation) return;
            if (__instance == null || __instance.requestedThrottle <= 0f) return;

            if (DifferentialThrustRegistry.TryGetScale(__instance.GetInstanceID(), out float scale))
                __instance.requestedThrottle *= scale;
        }

        private static void Part_FindAttachNode_Postfix(Part __instance, string nodeId, ref AttachNode __result)
        {
            // Ultra-fast path (~0.3 ns): almost all calls hit existing nodes or non-weld node IDs
            if (__result != null || __instance == null || string.IsNullOrEmpty(nodeId)) return;
            if (!nodeId.StartsWith(ModuleBPNPWeld.SyntheticNodePrefix, StringComparison.Ordinal)) return;

            // During ShipConstruct.LoadShip, attN values are parsed BEFORE MODULE nodes call ModuleBPNPWeld.OnLoad.
            // Dynamically create the synthetic stack node here so KSP links attachedPartId/pos/rot cleanly!
            var placeholder = new AttachNode
            {
                id = nodeId,
                owner = __instance,
                nodeType = AttachNode.NodeType.Stack,
                attachMethod = AttachNodeMethod.FIXED_JOINT,
                ResourceXFeed = true,
                size = 1,
                radius = 0.4f
            };
            __instance.attachNodes.Add(placeholder);
            __result = placeholder;
        }

        private static bool ModuleEngines_Activate_Prefix(ModuleEngines __instance)
        {
            try
            {
                if (!HighLogic.LoadedSceneIsFlight || __instance == null || __instance.part == null) return true;
                var uec = __instance.part.FindModuleImplementing<ModuleBPNPEngineCluster>();
                if (uec != null && !uec.CanActivateEngine())
                {
                    ScreenMessages.PostScreenMessage(
                        "[Engine Cluster] Cannot ignite: all cluster rings are disabled!",
                        3.5f,
                        ScreenMessageStyle.UPPER_CENTER);
                    return false;
                }
            }
            catch
            {
                // Never block stock ignition on unexpected error
            }
            return true;
        }
    }
}
