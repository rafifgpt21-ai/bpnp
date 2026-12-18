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

                // 2d. Stock ModuleColorChanger.Start / UpdateColor(MPB), Part.SetHighlight & MaterialColorUpdater.Update:
                //     - Re-bind after Unity's ModuleColorChanger.Start() (which runs AFTER OnStartFinished and rebuilds renderers!)
                //     - Isolate active nozzle glow from shared Part.mpb so Part.SetHighlight and Part.temperatureRenderer
                //       NEVER paint active orange glow onto dead outer rings AND active inner nozzles never flicker!
                if (SoftInterop.ColorChangerStart != null)
                {
                    harmony.Patch(
                        SoftInterop.ColorChangerStart,
                        postfix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(ModuleColorChanger_Start_Postfix)));
                }

                if (SoftInterop.ColorChangerUpdateColor != null)
                {
                    harmony.Patch(
                        SoftInterop.ColorChangerUpdateColor,
                        prefix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(ModuleColorChanger_UpdateColor_Prefix)));
                }

                MethodInfo partSetHighlight = AccessTools.Method(typeof(Part), nameof(Part.SetHighlight), new[] { typeof(bool), typeof(bool) });
                if (partSetHighlight != null)
                {
                    harmony.Patch(
                        partSetHighlight,
                        postfix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(Part_SetHighlight_Postfix)));
                }

                MethodInfo matColorUpdate = AccessTools.Method(typeof(MaterialColorUpdater), nameof(MaterialColorUpdater.Update), new[] { typeof(Color), typeof(bool) });
                if (matColorUpdate != null)
                {
                    harmony.Patch(
                        matColorUpdate,
                        postfix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(MaterialColorUpdater_Update_Postfix)));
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

                // 6. ModuleDeployablePart Extend/Retract/breakPanels + SolarPanel.CalculateTrackingLOS (Phase 2 Deployable Arrays)
                MethodInfo depExtend = AccessTools.Method(typeof(ModuleDeployablePart), nameof(ModuleDeployablePart.Extend), Type.EmptyTypes);
                if (depExtend != null)
                    harmony.Patch(depExtend, postfix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(DeployablePart_State_Postfix)));

                MethodInfo depRetract = AccessTools.Method(typeof(ModuleDeployablePart), nameof(ModuleDeployablePart.Retract), Type.EmptyTypes);
                if (depRetract != null)
                    harmony.Patch(depRetract, postfix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(DeployablePart_State_Postfix)));

                MethodInfo depBreak = AccessTools.Method(typeof(ModuleDeployablePart), nameof(ModuleDeployablePart.breakPanels), Type.EmptyTypes);
                if (depBreak != null)
                    harmony.Patch(depBreak, postfix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(DeployablePart_State_Postfix)));

                MethodInfo solarLos = AccessTools.Method(
                    typeof(ModuleDeployableSolarPanel),
                    nameof(ModuleDeployableSolarPanel.CalculateTrackingLOS),
                    new[] { typeof(Vector3), typeof(string).MakeByRefType() });
                if (solarLos != null)
                    harmony.Patch(solarLos, postfix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(SolarPanel_CalculateTrackingLOS_Postfix)));

                // 7. Kerbal IVA portrait camera throttling & pause-when-hidden (Phase 4A)
                if (SoftInterop.KerbalAvatarUpdate != null)
                    harmony.Patch(SoftInterop.KerbalAvatarUpdate, prefix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(Kerbal_PortraitRender_Prefix)));
                if (SoftInterop.KerbalSeatCamUpdate != null)
                    harmony.Patch(SoftInterop.KerbalSeatCamUpdate, prefix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(Kerbal_PortraitRender_Prefix)));

                // 8. PAW read-only label / thermal / aero display refresh throttling (Phase 4B)
                MethodInfo pawLabelUpdate = AccessTools.Method(typeof(UIPartActionLabel), nameof(UIPartActionLabel.UpdateItem), Type.EmptyTypes);
                if (pawLabelUpdate != null)
                    harmony.Patch(pawLabelUpdate, prefix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(PawLabel_UpdateItem_Prefix)));

                MethodInfo pawThermalUpdate = AccessTools.Method(typeof(UIPartActionThermalDisplay), nameof(UIPartActionThermalDisplay.UpdateItem), Type.EmptyTypes);
                if (pawThermalUpdate != null)
                    harmony.Patch(pawThermalUpdate, prefix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(PawReadOnlyDisplay_UpdateItem_Prefix)));

                MethodInfo pawAeroUpdate = AccessTools.Method(typeof(UIPartActionAeroDisplay), nameof(UIPartActionAeroDisplay.UpdateItem), Type.EmptyTypes);
                if (pawAeroUpdate != null)
                    harmony.Patch(pawAeroUpdate, prefix: new HarmonyMethod(typeof(BPNPHarmonyBootstrap), nameof(PawReadOnlyDisplay_UpdateItem_Prefix)));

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

        private static bool ModuleColorChanger_UpdateColor_Prefix(ModuleColorChanger __instance, MaterialPropertyBlock mpb)
        {
            // Ultra-fast path (~0.3 ns) when no clustered engine has shut-down rings or active diff-thrust color dimming
            if (!ClusterColorChangerGuard.HasIsolatedParts) return true;
            if (__instance == null || __instance.part == null) return true;
            if (!ClusterColorChangerGuard.IsIsolated(__instance.part.GetInstanceID())) return true;

            if (SoftInterop.ColorChangerRenderers == null || SoftInterop.GetColorChangerColor == null) return true;
            var liveRenderers = SoftInterop.ColorChangerRenderers.GetValue(__instance) as System.Collections.Generic.List<Renderer>;
            if (liveRenderers == null) return false;

            int propId = __instance.shaderPropertyInt != 0
                ? __instance.shaderPropertyInt
                : Shader.PropertyToID(__instance.shaderProperty);
            Color col = SoftInterop.GetColorChangerColor(__instance);
            MaterialPropertyBlock scratch = ClusterColorChangerGuard.GetScratchMpb();

            // Write live color ONLY to active renderers using a separate scratch MPB,
            // preserving each renderer's existing _RimColor/_TemperatureColor without poisoning Part.mpb!
            for (int i = liveRenderers.Count - 1; i >= 0; i--)
            {
                Renderer r = liveRenderers[i];
                if (r == null)
                {
                    liveRenderers.RemoveAt(i);
                    continue;
                }
                r.GetPropertyBlock(scratch);
                scratch.SetColor(propId, col);
                r.SetPropertyBlock(scratch);
            }

            return false;
        }

        private static Func<MaterialColorUpdater, MaterialPropertyBlock> _getMcuMpb;
        private static bool _mcuMpbInit;

        private static void ModuleColorChanger_Start_Postfix(ModuleColorChanger __instance)
        {
            if (__instance == null || __instance.part == null || !HighLogic.LoadedSceneIsFlight) return;
            try
            {
                var uec = __instance.part.FindModuleImplementing<ModuleBPNPEngineCluster>();
                if (uec != null)
                    uec.OnAfterColorChangerStarted();
            }
            catch { }
        }

        private static void Part_SetHighlight_Postfix(Part __instance)
        {
            // Ultra-fast path (~0.3 ns) when no clustered engine has isolated shut-down rings
            if (!ClusterColorChangerGuard.HasIsolatedParts) return;
            if (__instance == null || !ClusterColorChangerGuard.IsIsolated(__instance.GetInstanceID())) return;
            ReapplyActiveColorChangers(__instance);
        }

        private static void MaterialColorUpdater_Update_Postfix(MaterialColorUpdater __instance)
        {
            // Ultra-fast path (~0.3 ns) when no clustered engine has isolated shut-down rings
            if (!ClusterColorChangerGuard.HasIsolatedParts || __instance == null) return;
            if (!_mcuMpbInit)
            {
                _mcuMpbInit = true;
                FieldInfo f = AccessTools.Field(typeof(MaterialColorUpdater), "mpb");
                if (f != null)
                {
                    try
                    {
                        var p = System.Linq.Expressions.Expression.Parameter(typeof(MaterialColorUpdater), "u");
                        _getMcuMpb = System.Linq.Expressions.Expression
                            .Lambda<Func<MaterialColorUpdater, MaterialPropertyBlock>>(
                                System.Linq.Expressions.Expression.Field(p, f), p)
                            .Compile();
                    }
                    catch { _getMcuMpb = null; }
                }
            }
            if (_getMcuMpb == null) return;

            MaterialPropertyBlock mpb = _getMcuMpb(__instance);
            if (ClusterColorChangerGuard.TryGetIsolatedPart(mpb, out Part part))
                ReapplyActiveColorChangers(part);
        }

        private static void ReapplyActiveColorChangers(Part part)
        {
            if (part == null) return;
            var uec = part.FindModuleImplementing<ModuleBPNPEngineCluster>();
            if (uec != null)
            {
                uec.ReapplyColorChangerStatesAfterPartMpb();
                return;
            }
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

        private static void DeployablePart_State_Postfix(ModuleDeployablePart __instance)
        {
            if (!DeployableArrayRegistry.HasActiveArrays || __instance == null) return;
            if (DeployableArrayRegistry.TryGet(__instance.GetInstanceID(), out ModuleBPNPDeployableArray arr))
                arr.OnDeployStateTriggered();
        }

        private static void SolarPanel_CalculateTrackingLOS_Postfix(
            ModuleDeployableSolarPanel __instance,
            ref bool __result,
            ref string blocker)
        {
            if (!DeployableArrayRegistry.HasActiveSolarArrays || __instance == null) return;
            if (DeployableArrayRegistry.TryGet(__instance.GetInstanceID(), out ModuleBPNPDeployableArray arr))
                arr.ApplyMultiPointLosOverride(ref __result, ref blocker);
        }

        private static bool Kerbal_PortraitRender_Prefix(Kerbal __instance)
        {
            if (!BPNPPerfGuardState.PortraitThrottleEnabled) return true;
            return BPNPPerfGuardState.ShouldAllowPortraitRender(__instance);
        }

        private static bool PawLabel_UpdateItem_Prefix(UIPartActionLabel __instance)
        {
            if (!BPNPPerfGuardState.PawLabelThrottleEnabled) return true;
            bool hasText = __instance != null && __instance.labelText != null && !string.IsNullOrEmpty(__instance.labelText.text);
            return BPNPPerfGuardState.ShouldAllowPawLabelUpdate(hasText);
        }

        private static bool PawReadOnlyDisplay_UpdateItem_Prefix()
        {
            if (!BPNPPerfGuardState.PawLabelThrottleEnabled) return true;
            return BPNPPerfGuardState.ShouldAllowPawLabelUpdate(hasExistingText: true);
        }
    }
}
