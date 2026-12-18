# BestPartIsNoPart — Deferred-Compatible Performance Expansion Plan (v2.1+ / v3.0)

> **Design Philosophy:** Let **Blackrack's `Deferred`** (+ `Scatterer` / `EVE`) own GPU lighting & shadow cascades natively with zero shader conflicts. Focus `BestPartIsNoPart`'s next expansion on **GPU Draw-Call Reduction**, **Deployable Array Part-Count Reduction**, and **Single-Thread CPU / GC Stutter Elimination** — areas that `Deferred` does *not* optimize and that **compound directly with `Deferred`** for maximum FPS on mega-stations, orbital drydocks, heavy launchers, and surface bases.

---

## Executive Summary & Phased Roadmap

| Phase | Pillar | Target Bottleneck | Expected Impact | Deferred Compat | Flight Overhead |
|---|---|---|---|---|---|
| **Phase 1** *(v2.1.0)* | **Flight Static Mesh Baking (`Mesh.CombineMeshes`)** inside `ModuleBPNPWeld` | GPU Draw Calls (G-Buffer + Shadow Pass) | **-70% to -95% draw calls** on welded spines & tank stacks | **100% Synergistic** *(cuts both G-Buffer & Shadow Map passes!)* | **`0.000 ms`** *(1-shot on Flight load)* |
| **Phase 2** *(v2.2.0)* | **Deployable Solar Panel & Radiator Array** (`ModuleBPNPDeployableArray`) | Part Count, PhysX Joints, Raycasts, `SystemHeat` Loops | **16–32 deployable station parts → 2–4 parts** | **100% Native** | **`~0.01 ms`** *(throttled 2 Hz occlusion + flat pivot mirror)* |
| **Phase 3** *(v2.3.0)* | **Background Stationary Base Physics Sleep** (`BPNPBackgroundSleepAddon`) | Single-Thread PhysX & Thermal CPU near large bases/fleets | **-60% to -80% CPU lag** when landing near 200+ part bases | **100% Native** | **`~0.005 ms`** *(0.5 Hz proximity check)* |
| **Phase 4** *(v2.3.0)* | **IVA Portrait Camera & PAW String-GC Throttler** (`BPNPPerfGuardAddon`) | Secondary Camera Rendering & UI `string.Format` GC Spikes | **-75% IVA camera cost**, eliminates periodic PAW micro-stutters | **100% Safe** *(no shader/light tampering)* | **`~0.002 ms`** *(configurable in Stock Settings)* |

---

## Pillar 1 — Flight Static Mesh Baking (`Mesh.CombineMeshes`) in `ModuleBPNPWeld`

### Problem Statement
`ModuleBPNPWeld` (v2.0.x) already eliminates 100% of CPU PhysX Rigidbodies, `ConfigurableJoint`s, Thermal, and Drag loops for welded structures. However, a 40-truss welded station spine still keeps **40 separate `MeshRenderer` draw calls**. Under **Deferred Rendering**, each static `MeshRenderer` is drawn at least **2× per frame** (1× G-Buffer pass + 1× Shadow Cascade pass, or 4× with 4 shadow cascades!).

### Technical Design (`BPNPStaticMeshBaker.cs`)
1. **Flight-Only Baking (Zero VAB Complexity):**
   - Runs **once** during `ModuleBPNPWeld.OnStartFinished(StartState)` **only when `HighLogic.LoadedSceneIsFlight`** and `bakeStaticMeshes == true` (default `true` when `WeldedPartCount >= 3`, configurable toggle in PAW).
   - In VAB/SPH, individual cloned `MeshRenderer`s stay untouched so **`Unweld Assembly`**, `Ctrl+Z`, and variant inspection stay 100% instant and lossless.
2. **Safe Candidate Filtering & Material Grouping:**
   - Walks all `MeshFilter` + `MeshRenderer` pairs under Anchor's `model` (Anchor's own static meshes + all `BPNP_WELD_*` slots).
   - **Skip (leave untouched as standalone renderers):**
     - `SkinnedMeshRenderer`, `ParticleSystemRenderer`, inactive GameObjects (`!activeInHierarchy`), disabled renderers (`!mr.enabled`)
     - Meshes where `!mf.sharedMesh.isReadable` (GPU-only non-CPU-readable AssetBundle meshes — avoids Unity exception!)
     - Any transform controlled by an `Animation` / `Animator`, `ModuleColorChanger`, or `Waterfall_FX_*`
     - Renderers with `sharedMaterials.Length == 0`
   - **Group combinable sub-meshes** by exact tuple key:
     `(Material sharedMaterial, ShadowCastingMode castShadows, bool receiveShadows, int layer)`
     *(Multi-submesh parts split cleanly by `subMeshIndex` into each matching material bucket!)*
3. **Chunked `Mesh.CombineMeshes` (Zero Overflow, Zero VRAM Leaks):**
   - Transforms each `CombineInstance.transform` into `modelRoot.worldToLocalMatrix * mf.transform.localToWorldMatrix` (automatically bakes `TweakScale` & `BPNP_WELD_*` slot offsets!).
   - Splits any bucket that would exceed **60,000 vertices** into a second chunk (avoids 16-bit index overflow and keeps GPU vertex cache hot).
   - Calls `combinedMesh.CombineMeshes(chunk, mergeSubMeshes: true, useMatrices: true, hasLightmapData: false)` and `combinedMesh.UploadMeshData(markNoLongerReadable: true)` to **free CPU-side RAM immediately after uploading to VRAM**!
   - Disables the original source `MeshRenderer.enabled = false` (keeping `Collider`s intact for PhysX!).
   - Creates 1 child `GameObject("BPNP_BAKED_" + idx)` under `modelRoot` with the combined `MeshFilter` + `MeshRenderer` sharing the exact original `Material` (100% compatible with `Deferred` PBR/Bumped/TexturesUnlimited shaders!).
4. **KSP Highlighter & Thermal Integration + Cleanup:**
   - Calls `BPNPTransformUtils.RefreshPartHighlighters(part)` once after baking so hover highlight & reentry thermal glow (`MaterialColorUpdater`) apply cleanly to the single baked mesh.
   - Tracks all runtime-created `Mesh` objects in `_bakedMeshes` and calls `UnityEngine.Object.Destroy(mesh)` in `OnDestroy()` to guarantee **0 bytes VRAM leak** on Revert / Scene Change.

### Verification Criteria
- 40-truss welded station spine: draw calls drop from 40+ → 1–3; zero visual artifacts under both Stock Forward and `Deferred`; zero missing colliders; zero exceptions on non-readable modded meshes; zero VRAM leak across 5× Revert to VAB cycles.

---

## Pillar 2 — Deployable Solar Panel & Radiator Array (`ModuleBPNPDeployableArray`)

### Problem Statement
Solar panels and deployable radiators are intentionally excluded from generic `ModuleBPNPSymmetryMerge` & `ModuleBPNPWeld` because stock `ModuleDeployablePart` only animates 1 deploy clip, rotates 1 `panelRotationTransform` (`sunPivot`), and fires 1 sun-occlusion raycast (`raycastTransformName`). As a result, large stations and interplanetary craft still carry **16–32 heavy deployable parts**.

### Technical Design (`ModuleBPNPDeployableArray.cs` + `BestPartIsNoPart_DeployableArray.cfg`)

1. **MM Patch Scope (`BestPartIsNoPart_DeployableArray.cfg`):**
   - Pass: `:AFTER[TweakScale]:NEEDS[BestPartIsNoPart]`
   - Targets standalone deployable solar panels & deployable radiators:
     - `@PART[*]:HAS[@MODULE[ModuleDeployableSolarPanel],!MODULE[ModuleCommand],!MODULE[ModuleEngines*],!MODULE[ModuleDockingNode],!MODULE[ModuleBPNPDeployableArray]]`
     - `@PART[*]:HAS[@MODULE[ModuleDeployableRadiator],!MODULE[ModuleCommand],!MODULE[ModuleEngines*],!MODULE[ModuleEngines*],!MODULE[ModuleBPNPDeployableArray]]`
   - Excludes curved/non-deployable static solar blankets if `!useAnimation`? No — static non-tracking solar panels (`isTracking == false`, `useAnimation == false`) work EVEN EASIER (0 pivot sync needed, `enabled = false` in Flight!).

2. **Array Geometry Modes (PAW Group: `"Deployable Array"`):**
   - **`Array Mode`:** `Linear Line` (along parent truss axis — ideal for ISS/station truss spines!) or `Radial Ring` (around cylindrical core/hub — `2x`, `3x`, `4x`, `6x`, `8x`).
   - **`Panel Count`:** `1x` to `8x` (default `1x`, zero overhead when `1x`).
   - **`Spacing` (`m`):** distance between panels in Linear mode (auto-estimated from panel stowed/deployed bounding width!).
   - **`Axis`:** `Auto (Parent Y)` / `Parent X` / `Parent Z` (reuses `ModuleBPNPRcsArray`'s proven parent-axis projection math).
   - **`Mirrored Pair` toggle (optional):** mirrors opposite sides (`+X` and `-X` of a truss) in 1 part!
   - **Auto-Centered `CoMOffset`** + **`TweakScale` offset compensation** + **Collider LOD** + **`BPNPTransformUtils.RefreshPartHighlighters(part)`**.

3. **Synchronized Animation & Sun-Tracking Mirroring (Zero-GC):**
   - **Deploy / Retract Animation:**
     - Captures Slot 0's primary `AnimationState` (`deployPart.animationName`) and every clone slot `1..N-1`'s matching `AnimationState` once in `OnStartFinished`.
     - Syncs `cloneState.normalizedTime = primaryState.normalizedTime` ONLY while `deployState == EXTENDING || deployState == RETRACTING` (or on state change in Editor)!
   - **Sun-Tracking / Radiator Edge-On Tracking Pivot (`panelRotationTransform`):**
     - Captures Slot 0's `panelRotationTransform` (`pivotName`, e.g. `"sunPivot"`) and each clone's matching transform `clonePivots[1..N-1]` once in `OnStartFinished`.
     - In `LateUpdate()` (ONLY active while `isTracking && deployState == EXTENDED`, sleeps `enabled = false` when retracted or non-tracking!):
       - Compares `Quaternion.Angle(primaryPivot.localRotation, _lastSyncedRot) > 0.15f` — skips all writes when sun angle hasn't moved!
       - Copies `clonePivots[i].localRotation = primaryPivot.localRotation` in a flat zero-GC loop (1–7 transforms = `< 0.002 ms`!).

4. **Accurate Output Scaling & Throttled Multi-Point Occlusion (`0.5 s` interval):**
   - **Solar Panels (`ModuleDeployableSolarPanel`):**
     - Scales `chargeRate` & `resHandler.outputResources[i].rate` × `N` (with re-entrant `TweakScale` / `B9PartSwitch` baseline guard!).
     - **Smart Multi-Point Occlusion (prevents "all-or-nothing" shadow bug!):**
       - Every **0.5 seconds** (2 Hz, zero-GC `Physics.Raycast` using `solar.planetLayerMask | solar.defaultLayerMask`), samples each slot's `raycastTransformName` toward the active Sun (`Planetarium.fetch.Sun` / Kopernicus active star).
       - Computes exact visible fraction `sunlitFraction = litSlots / (float)N` and modulates `solar.efficiencyMult` smoothly (relative to Slot 0's occlusion state so if 6 of 8 panels are in sunlight while Slot 0 is shadowed, you still get 75% power — or if 6 of 8 are lit while Slot 0 is lit, you get 75% instead of an unfair 100%!).
       - *Note:* If Kopernicus multi-star solar panel controller (`KopernicusSolarPanel`) replaces stock `ModuleDeployableSolarPanel`, detect cleanly via soft-reflection and scale its `chargeRate` safely without breaking Kopernicus tracking!
   - **Deployable Radiators (`ModuleDeployableRadiator` + `ModuleActiveRadiator` + `SystemHeat.ModuleSystemHeatRadiator`):**
     - Reuses `BPNPPassiveScaler` to scale `ModuleActiveRadiator.maxEnergyTransfer`, `ModuleSystemHeatRadiator.convectiveArea`, `temperatureCurve`, and `ModuleSystemHeat.volume` × `N`!
   - **Mass & Cost:** Exact `IPartMassModifier` `(N - 1) * defaultMass` and `IPartCostModifier` `(N - 1) * defaultCost`.

### Safety & Edge Cases
- **Breakable Panels (`isBreakable`):** If aerodynamic/impact stress breaks Slot 0 (`deployState == BROKEN`), cleanly disable/break all clone panels so a broken array never produces phantom power.
- **Zero-Clutter PAW:** Only shows `Panel Count` (`1x`) until increased above 1, then reveals `Array Mode`, `Spacing`, `Axis`, and `Optimize Colliders`.

---

## Pillar 3 — Deferred-Safe CPU & GC Stutter Optimizers

> **Packaging Decision:** Can live as optional toggles inside `BestPartIsNoPart` (configured via KSP Stock **Difficulty Settings -> `BPNPPerformanceSettings : GameParameters.CustomParameterNode`** — zero extra toolbar icons!) OR as a lightweight companion DLL `BPNPPerfGuard.dll` in `D:\Game\ksp-mod-dev`. Keeping them behind clean, opt-in/opt-out **KSP Stock Settings toggles** inside `BestPartIsNoPart` keeps installation to 1 single folder while letting any user toggle each optimizer independently!

### 3A. Background Stationary Surface Base / Landed Vessel Physics Sleep (`BPNPBackgroundSleepAddon`)

#### Problem Statement
When landing near a 200–400 part Mun/Mars surface base (or docking near idle landed craft within the 2.3 km physics bubble), KSP runs full 50 Hz PhysX Rigidbody/Joint solving, collision checks, and aero/thermal updates on the completely motionless background base — dropping FPS from 60 to 15 even though nothing on the base is moving.

#### Technical Design
1. **Strict Eligibility Criteria (ALL must be true for ≥ 3.0 continuous seconds before sleeping):**
   - `v != FlightGlobals.ActiveVessel` (NEVER sleeps the player's active vessel!)
   - `v.loaded && !v.packed` (only affects loaded physics-bubble background vessels)
   - `v.situation == Vessel.Situations.LANDED || v.situation == Vessel.Situations.PRELAUNCH` (never freezes airborne, splashed, or orbital vessels that might be drifting/docking!)
   - `v.parts.Count >= MinPartsToSleep` (default `30` parts — small flags/rovers stay untouched)
   - `v.srf_velocity.sqrMagnitude < 0.01` (`< 0.1 m/s`) AND `v.angularVelocity.sqrMagnitude < 0.0025`
   - `v.ctrlState.mainThrottle <= 0.001f` AND no active burning `ModuleEngines`
   - Distance to `FlightGlobals.ActiveVessel` > `SleepDistanceMeters` (default **`120 m`**; wake threshold **`90 m`** hysteresis so it never oscillates!)
2. **Ultra-Safe Sleep Mechanism:**
   - Instead of hacky Rigidbody destruction, uses KSP's **native built-in `v.GoOnRails()`** (or marks parts kinematic while preserving resource/SystemHeat/TAC-LS background simulation cleanly!).
   - *Design check before coding:* Inspect `Vessel.GoOnRails()` vs `Part.rb.isKinematic = true` in `Assembly-CSharp.dll` for landed vessels — specifically verifying compatibility with **ExtraplanetaryLaunchpads**, **SystemHeat**, **TAC-LS**, and **Parallax Colliders** so a sleeping base never sinks into terrain or halts background ISRU/LS production!
   - **Instant Wake Triggers (guaranteed zero-latency wake):**
     - Active vessel approaches within `90 m` (`WakeDistanceMeters`)
     - Player switches vessels (`GameEvents.onVesselChange`)
     - Any collision/explosion event or velocity impulse
     - Scene change / Quicksave (`GameEvents.onGameStateSave` — wakes cleanly or saves standard landed state!)
3. **CPU Cost:** Checks background vessels at **2 Hz** (`0.5 s` timer) using a flat loop (`0 B` GC, `< 0.005 ms`).

---

### 3B. IVA Kerbal Portrait Camera & PAW String-GC Throttler (`BPNPPerfGuardAddon`)

#### Problem Statement
1. **IVA Portrait Cameras:** Unity renders up to 3 separate 3D IVA interior cameras into portrait `RenderTexture`s **every single frame (60 Hz)** — even when Kerbals are sitting completely still or the portrait strip is collapsed.
2. **PAW String GC Spikes:** Every open `UIPartActionWindow` updates dozens of `KSPField` formatted strings (`string.Format` / `ToString("F2")`) every frame on the UI thread, creating steady Gen-0 GC pressure and periodic Unity GC hitches on heavily modded ships.

#### Technical Design
1. **IVA Portrait Camera Rate Limiter:**
   - Default target rate: **`12 FPS`** (configurable in Stock Settings: `Off / 5 / 10 / 15 / 30 FPS`, plus **`Pause When Collapsed`** toggle).
   - Hooks `KerbalPortraitGallery.Instance.Portraits`: disables continuous `Camera.enabled = false` on each portrait's IVA camera and invokes `portraitCam.Render()` on a round-robin or fixed `1 / targetFps` interval!
   - Automatically triggers an immediate `Render()` on crew transfer, EVA, or camera mode change so portraits never appear blank/stale.
   - **100% `Deferred`-safe:** Portrait cameras render isolated IVA layers only; never touches the main flight camera, Scatterer, or Deferred G-Buffer!
2. **PAW Non-Critical Text Refresh Throttler (Optional, Default `15 Hz`):**
   - Lightweight Harmony Prefix on `UIPartActionLabel.UpdateItem()` / `UIPartActionFieldItem` read-only text updates (NOT sliders or interactive buttons — interactive controls remain 60 Hz instant!).
   - Skips redundant string formatting when elapsed time `< 1 / targetHz` (`~66 ms` at 15 Hz), cutting PAW Gen-0 string allocations by **~75%** while keeping numbers smooth and readable.

---

## Non-Negotiable Engineering Guardrails

1. **Zero Shader / Lighting Conflicts with `Deferred`, `Scatterer`, `EVE`, `TUFX`, `Parallax`:**
   - Never modify `QualitySettings.shadowDistance`, `shadowCascades`, `pixelLightCount`, camera rendering paths, or global shaders.
2. **Zero Hard Third-Party DLL Dependencies:**
   - All integrations (`TweakScale`, `B9PartSwitch`, `Waterfall`, `SystemHeat`, `Kopernicus`) remain cached soft-reflection / Harmony interop; mod loads cleanly on stock KSP + ModuleManager + Harmony only.
3. **Zero-GC & Auto-Sleep Discipline:**
   - No LINQ, no per-frame `GetComponent` / `Find`, no per-frame allocations in `Update` / `LateUpdate` / `FixedUpdate`.
   - Every module disables itself (`enabled = false`) whenever idle.
4. **Build, Verification & Git Policy:**
   - Target `net472`, `<Private>false</Private>`, verify every build via `Mono.Cecil` PE verification (`ksp-dev.cmd build BestPartIsNoPart -Configuration Release -Zip`), stage to `agent-plugins`, validate every new `.cfg` via `ksp-graph.ps1 validate-patch`, and automatically commit + push to `https://github.com/rafifgpt21-ai/bpnp.git` (`main`).

---

## Recommended Implementation Order

1. **Phase 1 (`v2.1.0`) — Flight Static Mesh Baking (`Mesh.CombineMeshes`)** in `ModuleBPNPWeld`
   - *Why first:* Smallest, cleanest scope (~200 LOC), zero new `.cfg` patches required, instant GPU G-Buffer + Shadow Pass win on every welded craft & station, 100% synergistic with `Deferred`!
2. **Phase 2 (`v2.2.0`) — Deployable Solar Panel & Radiator Array (`ModuleBPNPDeployableArray`)**
   - *Why second:* Completes `BestPartIsNoPart`'s part-count coverage across EVERY major ship & station component (Engines + RCS + Structural/Tanks + Radial Accessories + Solar/Radiator Arrays!).
3. **Phase 3 & 4 (`v2.3.0`) — Stock Settings Panel + IVA Portrait/PAW Throttler + Background Stationary Base Sleep**
   - *Why third:* Pure runtime FPS/stutter polish with full user toggles in KSP Difficulty Settings.
