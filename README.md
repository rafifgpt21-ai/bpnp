<div align="center">

# BestPartIsNoPart (BPNP)

### *"The best part is no part."* — Slash your KSP 1.12.5 part count by 50–85% without sacrificing a single nozzle, tank, RCS thruster, or spotlight.

[![KSP Version](https://img.shields.io/badge/KSP-1.12.5-1E90FF?style=for-the-badge)](https://www.kerbalspaceprogram.com/)
[![Release](https://img.shields.io/badge/Version-2.3.1-00C853?style=for-the-badge)](https://github.com/rafifgpt21-ai/bpnp/releases)
[![Flight Overhead](https://img.shields.io/badge/Flight_CPU-0.000_ms_Passive-00B8D4?style=for-the-badge)](#performance-engineering)
[![License: MIT](https://img.shields.io/badge/License-MIT-F59E0B?style=for-the-badge)](LICENSE)

**Universal Engine Clusters (1–50x) • N1-Style Differential Thrust Steering • Auto-Fitted Dual-Ring RCS Arrays • One-Click Symmetry & Sibling Merge • Instant Runtime Multi-Select Part Welding (`Alt+W`)**

*Zero game restarts. Zero static `.cfg` clutter. 100% reversible in the VAB/SPH. Built from the ground up for maximum FPS and zero Kraken.*

</div>

---

## Why BestPartIsNoPart?

Every Kerbal engineer hits the same wall eventually: you build a 33-engine Super Heavy booster, an N1 moon rocket, or a sprawling orbital space station with 3 docked visiting ships — and suddenly **the MET clock turns red, FPS tanks into a slideshow, and 400 PhysX joints start shaking your station apart.**

In KSP 1.12.5, single-threaded CPU physics, joint solving, thermal conduction, drag cubes, resource flow, and mod loops scale super-linearly with **part count**. **BestPartIsNoPart** attacks that bottleneck at the root with **four tightly engineered, reversible, zero-bloat tools** in one lightweight plugin:

| Real Craft Scenario | Stock / Modded Build | With **BestPartIsNoPart** | What You Eliminate |
|---|---|---|---|
| **Starship Super Heavy** (33 engines + 16 RCS + 8 lights) | `57 parts` | **`3 parts`** | **-54 Rigidbodies, -54 Joints, -29 Plume Lights** |
| **4-Booster Launch Vehicle** (16 Sepratrons + 12 stacked tanks) | `28 parts` | **`8 parts`** | **-20 Parts** *(100% decouple-safe per booster!)* |
| **Multi-Module Space Station** (6 modules + 2 docked ships) | `~420 parts` | **`~95 parts`** | **-325 Physics Joints** *(zero station wobble, green MET!)* |
| **Apollo / Orion Capsule** (8x RCS + 4x batteries + 4x lights) | `16 parts` | **`3 parts`** | **-13 Parts** *(perfectly flush on conical hull!)* |

---

## The 4 Pillars of BestPartIsNoPart

### 1. Universal Engine Cluster & Differential Thrust Steering (`ModuleBPNPEngineCluster`)
Turn **any stack liquid, cryo, nuclear, ion, or fusion engine** (Stock, ReStock, CryoEngines, NearFuture, Far Future Technologies, Bluedog, Tundra, etc.) into a **1–50 engine cluster in a single part** — right inside the PAW.

* **Curated Presets & Custom 3-Ring Builder:** Instant Saturn V (`1+4`), Falcon 9 (`1+8`), N1 (`6+24`), Starship (`3+10+20`), or dial in any custom `Center + Inner + Outer` ring layout up to 50 engines with real-time spacing, radius, rotation, vertical offset, and radial/uniform nozzle yaw.
* **Independent Ring Shutdown:** Shut down the Outer Ring, Inner Ring, or step down rings in Flight or via Action Groups — complete with **per-slot Waterfall plume cutoff**, **per-slot `ModuleColorChanger` nozzle emissive extinction** (dead nozzles actually go dark!), and real-time thrust/TWR/Δv updates.
* **N1 KORD-Style Differential Thrust Steering:**
  * Steers **Pitch & Yaw** by differentially throttling outer nozzles — works **intra-cluster AND vessel-wide across separate engines/boosters** (e.g., 3-core Falcon Heavy or 4 separate radial engines!).
  * **`Min Throttle Floor (%)` slider (`0%–95%`):** Prevents throttled nozzles from ever dipping to 0% during maneuvers — or set to `0%` for full authority where throttled-down nozzles dynamically dim/extinguish their plumes & glow.
  * **Smart Gimbal Coordination (`Uncovered + Roll`):** Automatically detects which axes have differential lever arms. On 2D clusters, Differential Thrust handles Pitch/Yaw while **keeping `ModuleGimbal` active for Roll**. On single-row setups (e.g., Twin or inline 3-core), gimbal automatically stays active for **both Roll and the uncovered Pitch/Yaw axis**! Original gimbal settings are persisted losslessly across quicksaves and decouples.
  * **Full Stock SAS & MechJeb2 Support:** Implements `ITorqueProvider` (`Roll = 0`) so KSP's SAS PID tunes itself accurately with zero wobble or double-counting.
* **GPU & PhysX Optimizers:** Automatic **Plume Light Culling** (stops 30 Waterfall point lights from triggering 30 forward-rendering passes!) and **Perimeter Collider LOD** for clusters > 8 engines.

---

### 2. Auto-Fitted Universal RCS Array (`ModuleBPNPRcsArray`)
Stop placing 8–16 separate RCS blocks on every upper stage, tanker, and station tug. Place **one single RCS block** on a tank wall and let BPNP build the entire thruster ring around your vehicle.

* **Auto Parent-Axis Detection:** Automatically reads your parent tank's cylinder axis and radius on attach/offset — clones wrap flush around any tank diameter (with fine-tune `Radius Offset`, `Angle Offset`, and `Ring Axis` override).
* **Dual-Ring (`Top + Bottom`) in 1 Part:** Flip one toggle to mirror the entire ring at the opposite end of your stage (`Vertical Span` `-25 m` to `+25 m`), plus **`2nd Ring Orientation: Mirrored`** for angled/5-way blocks!
* **Nozzle Pack (`1x–4x`):** Stack 2–4 compact RCS blocks side-by-side at every station for heavy Starship-class control authority without scaling blocks into giant cartoonish bricks.
* **Auto-Centered `CoMOffset` & TweakScale Compensation:** Mass stays dead-center on your rocket axis, and resizing the block with TweakScale scales the block *in place* on the tank wall instead of pushing clones into space.
* **100% Native Physics & Plumes:** Automatically re-binds `ModuleRCS` / `ModuleRCSFX`, **`Waterfall.RCSController`** (every individual nozzle fires its own exact plume!), and **`z_BetterRCS`** — with **`0.000 ms` Flight CPU cost**.

---

### 3. One-Click Symmetry & Sibling Leaf-Part Merge (`ModuleBPNPSymmetryMerge`)
Have 4x RCS blocks on a conical capsule, 8x spotlights on a station ring, 8x radial batteries, or 2 Sepratrons (top + bottom) on each of 4 radial boosters? **Merge them in one click right from the PAW — and unmerge anytime.**

* **Supported Safe Leaf-Part Categories:**
  * **RCS Blocks** (ideal for conical pods, Mk2/Mk3 spaceplanes, and curved landers where cylindrical rings don't conform)
  * **Radial Engines & Sepratrons / Mini-SRBs** (thrust vectors stay at exact top & bottom nozzle positions so boosters separate cleanly without spinning!)
  * **Lights & Spotlights** — uses a **Zero-CPU Shared Material** so dimming, blinking, and RGB color updates all cloned lenses/flares in 1 GPU write (`0.000 ms` CPU) + optional **`Max Active Lights`** cap to protect forward-rendering FPS!
  * **Radial Batteries, Fuel/MonoProp/Xenon/Life-Support Tanks, RTGs, Static Radiators (`Stock` + `SystemHeat`), Static Antennas** *(exact KSP CommNet `N^exponent` combinable range math!)*, **Radial Reaction Wheels, and Structural Greebles**.
* **Decouple-Safe Parent-Symmetry Broadcast:** Strictly groups by **`same parent` + `same stage` + `leaf-only`**. Click **`Merge All Siblings (2x)`** on one side booster's Sepratron and BPNP automatically merges the top + bottom Sepratrons on *all 4 radial boosters simultaneously* (`8 → 4 parts`), preserving symmetry links and clean stage separation!
* **Zero PAW Clutter & Lossless `Unmerge`:** Controls stay completely hidden unless eligible counterparts/siblings exist on the same parent. Click **`Unmerge`** (or press `Ctrl+Z`) anytime in the VAB to restore every part, resource fill ratio, and symmetry link.

---

### 4. Runtime Dynamic Multi-Select Part Weld (`ModuleBPNPWeld` + VAB Tool)
Forget legacy static part welders that bloat your part catalog and require restarting KSP. Press **`Alt + W`** (or click the **BPNP Weld** toolbar button in the VAB/SPH) to weld connected structural frames, fuel tanks, and batteries **live in under 10 milliseconds**.

* **Color-Coded Multi-Select HUD:**
  * **Cyan** = Anchor Part (rootmost selected part) • **Green** = Selected • **Yellow** = Eligible hover • **Red** = Blocked (with exact reason shown) • **Magenta** = Already welded (click to Unweld).
  * **`+ Connected Safe` Flood-Fill:** Click 1 truss on a 40-part station spine, hit `+ Connected Safe`, and weld all 40 trusses into **1 rock-solid, wobble-free part** in 2 clicks.
  * **Auto-Symmetric-Branch Weld:** Select a 4-tank stack on one of your 4 radial boosters — BPNP automatically detects the symmetric branches and welds all 4 boosters identically in a single click!
* **Rock-Solid Physics, Visuals & Save Persistence:**
  * Exact summed dry mass, exact KSP wet/dry cost (accurate whether tanks are full, half-empty, or dry), exact **mass-weighted `CoMOffset`**, and merged `PartResources` (supports cross-type welding like Truss + Battery or LFO + MonoProp!).
  * Preserves **`TweakScale`**, **`ModulePartVariants`**, and **`B9PartSwitch`** active meshes & textures on absorbed parts.
  * Automatically reparents external stack & surface child parts (docking ports, engines, solar panels, RCS) to the Anchor Part and preserves open external stack `AttachNode`s seamlessly across `.craft` save/load, subassemblies, Launch, and Quicksave/Quickload.
  * **100% Reversible `Unweld Assembly`:** Restores every original part, resource, attach node, and external child back onto its original owner part (even parts you attached *after* welding!).
* **Strict Anti-Kraken Safety Gate:** Intentionally blocks active/physics-sensitive modules (wings/control surfaces, wheels/landing legs, solar panels, decouplers, docking ports, parachutes, crewed pods, `ProceduralPart`, fairings, launch clamps, robotics) so you never corrupt a craft or summon the Kraken.

---

## Performance Engineering

BestPartIsNoPart is built with strict **zero-GC** and **zero-idle-overhead** engineering standards:

| Component | Flight CPU Cost | Flight GC Alloc | Key Optimizations |
|---|---|---|---|
| `ModuleBPNPRcsArray` | **`0.000 ms`** (`enabled = false`) | **`0 B/frame`** | Native `ModuleRCSFX` + `Waterfall.RCSController`; Collider LOD |
| `ModuleBPNPWeld` | **`0.000 ms`** (`enabled = false`) | **`0 B/frame`** | Eliminates N-1 Rigidbodies, Joints, Thermal & Aero loops; Collider LOD |
| `ModuleBPNPSymmetryMerge` | **`0.000 ms`** *(passive/RCS/lights/Sepratrons)* | **`0 B/frame`** | Zero-CPU Shared Material for lights; GPU `Max Active Lights` cap |
| `ModuleBPNPEngineCluster` | **`0.000 ms`** *(no pistons/throttle anim)* | **`0 B/frame`** | Flat value-type constraint loop when needed; Plume Light & Collider LOD |
| `BPNPDifferentialThrustVesselModule` | **`0.000 ms`** *(when Off)* / O(N) flat array *(when On)* | **`0 B/frame`** | `~0.5 ns` static bool Harmony guard; event-driven topology cache |
| `BPNPWeldEditorAddon` | **Does not exist in Flight** (`EditorAny`) | **`0 B`** | `Physics.RaycastNonAlloc` zero-alloc picking in VAB/SPH |

> **Honest Engineering Note:** BestPartIsNoPart eliminates **CPU physics, PhysX joints, thermal, drag, resource flow, mod iteration loops, and realtime forward-lighting passes** — the #1 causes of red MET clocks and wobble on 80–500+ part ships and space stations. Because visual clones keep separate `MeshRenderer`s (to preserve B9PartSwitch, PartVariants, Waterfall, and instant Unweld/Unmerge), raw GPU triangle count stays similar; on small (<40-part) GPU-bound crafts running heavy visual packs (Volumetric Clouds / Scatterer / Parallax), FPS gains will naturally be smaller than on large ships and docked space stations where savings are dramatic.

---

## Mod Compatibility

BestPartIsNoPart has **zero hard dependencies on optional mods** (all third-party integrations use cached soft-reflection / Harmony interop and stay 100% safe if any mod is added or removed):

| Mod / Ecosystem | Support Status | Notes |
|---|---|---|
| **Waterfall** (`Engine` & `RCSController`) | ✅ Full Native | Per-ring engine shutdown, plume light optimization, per-nozzle RCS plumes, differential thrust plume scaling |
| **TweakScale / TweakScale Rescaled** | ✅ Full Native | Re-entrant scaling guard (zero double-multiply) + automatic slot offset compensation on RCS/Merge/Weld |
| **B9PartSwitch** | ✅ Full Native | Syncs mesh/material subtypes across clones, re-captures thrust/resource baselines cleanly, preserves welded visuals |
| **ModulePartVariants & ReStock** | ✅ Full Native | Mirrors variants & Restock gimbal piston constraints across all slots |
| **CryoEngines / NearFuture / FFT / SystemHeat** | ✅ Full Native | Scales `ModuleSystemHeatEngine`, `ModuleSystemHeat.volume`, `ModuleSystemHeatRadiator`, `ModuleChargeableEngine`, `ModuleColorChanger` |
| **z_BetterRCS** | ✅ Full Native | Works seamlessly with both `ModuleBPNPRcsArray` and `ModuleBPNPSymmetryMerge` |
| **Stock SAS, MechJeb2, KER, Stock Δv** | ✅ Full Native | Exact mass, cost, fuel flow, resources, and `ITorqueProvider` reporting |
| **ProceduralParts** | 🛡️ Safely Excluded | Procedural tanks are already 1 part; automatically excluded from Weld/Merge to prevent dynamic mesh issues |

---

## Quick-Start Controls

* **Engine Cluster & Diff. Thrust:** Right-click any stack engine → expand **Engine Cluster** → choose a Preset or toggle **Custom Rings**, then optionally enable **Diff. Thrust Steering** and dial your **Min Throttle Floor (%)**.
* **RCS Array:** Attach 1 RCS block to a tank → right-click → **RCS Array** → pick `4x Ring` and toggle **Dual Ring (`Top + Bottom`)** + adjust **Vertical Span**.
* **Symmetry / Sibling Merge:** Attach radial batteries, lights, RCS, radial engines, or Sepratrons → right-click one → click **`Merge Symmetry (Nx)`** or **`Merge All Siblings (Nx)`** → click **`Unmerge`** anytime to split back.
* **Multi-Select Part Weld:** In the VAB/SPH, click the **BPNP toolbar icon** or press **`Alt + W`** → click connected structural/tank/battery parts (or hit **`+ Connected Safe`**) → click **`Weld`**. Right-click any welded assembly (or click it in Pick Mode) to **`Unweld Assembly`**.

---

## Requirements & Installation

### Requirements
* **Kerbal Space Program 1.12.5**
* **[ModuleManager](https://forum.kerbalspaceprogram.com/topic/50533-18x-112x-module-manager/)** (4.2.x+)
* **[Harmony 2 (`HarmonyKSP`)](https://github.com/KSPModdingLibs/HarmonyKSP)** (`000_Harmony`)

### Installation
1. Download the latest `BestPartIsNoPart.zip` from **[GitHub Releases](https://github.com/rafifgpt21-ai/bpnp/releases)**.
2. Extract the `GameData/BestPartIsNoPart/` folder directly into your `<KSP_Install>/GameData/` directory.
3. Launch KSP and build bigger than ever.

---

## Changelog

### v2.3.1
* **Fixed** active radiator pump power scaling in `BPNPPassiveScaler`: `ModuleActiveRadiator.resHandler.inputResources` (ElectricCharge / pump resource draw, shared by both stock `ModuleActiveRadiator` and `SystemHeat.ModuleSystemHeatRadiator`) now scales accurately by panel/part count `N` (with re-entrant 1x restore & recapture across `TweakScale` and `B9PartSwitch` changes) for both `ModuleBPNPDeployableArray` and `ModuleBPNPSymmetryMerge`.
* **Fixed** `ModuleBPNPDeployableArray` clones snapping back to the retracted pose the instant a deploy animation finishes: `ModuleDeployablePart.updateFSM()` calls `anim.Stop(animationName)` when entering `EXTENDED`, which resets Unity's legacy `AnimationState.normalizedTime` back to `0f`. `SyncCloneAnimations` now evaluates `deployState` first (`EXTENDED -> 1f`, `RETRACTED/BROKEN -> 0f`), only samples `normalizedTime` during `EXTENDING`/`RETRACTING` (with final-frame wrap guard), forces `WrapMode.ClampForever` + `AnimationCullingType.AlwaysAnimate` during `Sample()`, and calls `ca.Stop()` once during `BindCloneComponents` to prevent stray auto-play.

* **Fixed** `NullReferenceException` in `BPNPPerfGuardAddon.Awake()` caused by passing `static` delegate methods to KSP's `GameEvents` (`EventData<T>.EvtDelegate` requires non-null `Target` instance methods).

### v2.3.0 — Deferred-Compatible Performance Expansion
* **Added (Phase 1) Flight Static Mesh Baking (`BPNPStaticMeshBaker` inside `ModuleBPNPWeld`):**
  * Automatically combines static, readable, triangle-topology `MeshRenderer`s sharing the same `(Material, ShadowCastingMode, receiveShadows, layer)` into chunked `UInt16` meshes (≤ 60,000 vertices) once during Flight `OnStartFinished` (default enabled for welds with ≥ 3 parts; toggleable via `Bake Meshes (Flight)` in VAB/SPH PAW).
  * Calls `UploadMeshData(true)` to free CPU-side mesh RAM, cuts both **G-Buffer** and **Shadow Cascade** draw calls under **Blackrack's `Deferred`**, leaves VAB/SPH renderers untouched for instant lossless `Unweld Assembly`, skips non-readable/animated/mirrored/`ModuleColorChanger` meshes, and destroys all runtime `Mesh` objects in `OnDestroy()` (0 B VRAM leak).
* **Added (Phase 2) Deployable Solar Panel & Radiator Array (`ModuleBPNPDeployableArray` + `BestPartIsNoPart_DeployableArray.cfg`):**
  * Consolidates **2×–8×** identical solar panels or deployable radiators into 1 part in **Linear Line** (with optional **Mirrored Pair** up to 16 panels total) or **Radial Ring** layouts with auto-estimated spacing, parent-axis fitting, auto-centered CoM, `TweakScale` offset compensation, collider LOD, and full-assembly highlighter refresh.
  * Synchronizes deploy/retract `Animation` states (only while animating), mirrors `panelRotationTransform` for same-orientation clones, runs exact per-slot yaw tracking for Radial Ring / Mirrored Pair clones (preserving radiator `TrackingAlignmentOffset`), and syncs `breakPanels()` across clones.
  * Performs throttled **2 Hz (0.5 s)** multi-point sun occlusion sampling with Slot-0 occlusion override (`CalculateTrackingLOS` postfix) for stock solar panels, soft-reflection scaling for `KopernicusSolarPanel` (with save-safe base rate persistence), and `ModuleActiveRadiator` / `SystemHeat` (`convectiveArea`, `temperatureCurve`, `volume`) scaling via `BPNPPassiveScaler` (with TweakScale/B9 recapture). Auto-sleeps (`enabled = false`, `0.000 ms`) whenever single, retracted, broken, or static non-solar.
* **Added (Phase 3 & 4) Stock Difficulty Settings & Deferred-Safe CPU/GC Optimizers (`BPNPPerformanceSettings`, `BPNPBackgroundSleepAddon`, `BPNPPerfGuardAddon`):**
  * **KSP Stock Settings panel** (`Difficulty Options → BestPartIsNoPart`) — independently toggle & tune every runtime optimizer with zero extra toolbar icons.
  * **Background Stationary Base Physics Sleep:** Uses KSP's native per-vessel `VesselRanges` + `GoOnRails()`/`GoOffRails()` to pack motionless `LANDED` / `PRELAUNCH` background vessels (≥ 30 parts, ≥ 3 s still) beyond `120 m` (waking at `90 m`, vessel switch, collision, save, or scene change). Checked at 2 Hz, zero-GC steady state, safe in atmospheres (`Vessel.CheckKill` skips `LandedOrSplashed`).
  * **IVA Portrait Camera Rate Limiter & Pause-When-Hidden:** Caps `Kerbal.kerbalAvatarUpdate` / `kerbalSeatCamUpdate` (default 4 FPS, vs stock ~7–10 FPS; never exceeds stock rate) and skips rendering in Map View, HUD-hidden (`F2`), or IVA mode, refreshing immediately when visible again.
  * **PAW Read-Only Label String-GC Throttler:** Throttles `UIPartActionLabel`, `UIPartActionThermalDisplay`, and `UIPartActionAeroDisplay` updates to `15 Hz` (configurable 5–30 Hz) to cut Gen-0 `string.Format` GC spikes while keeping sliders, toggles, and buttons at full framerate.

### v2.0.4
* **Fixed** missing `ModuleBPNPEngineCluster` on stack engines using non-standard top stack node names (such as all **RocketMotorMenagerie** `rmm_*` engines using `node_stack_top00` / `node_stack_top01` / `node_stack_top1875` / `node_stack_top25`, and **Benjee10_sharedAssets** `benjee10_AJ10_v2` using `NODE { name = topNode }`). Added wildcard `@NODE[top*]`, `node_stack_top00` / `node_stack_top01`, and `#attachRules[1*]` + `Engine`/`Propulsion` category fallback rules in `BestPartIsNoPart_EngineCluster.cfg`.
* **Fixed** invalid ModuleManager `:HAS[]` negation syntax (`!#node_stack_top[*]` and `!@NODE[top]`, which MM silently evaluates as always-true) in `BestPartIsNoPart_SymmetryMerge.cfg` rule 2, replacing them with valid `~attachRules[1*]`, `~node_stack_top*[*]`, and `!NODE[top*]` plus `!MODULE[ProceduralPart]` so stack engines, stack SRBs, `proceduralTankSRB`, and launchpad TSM parts no longer falsely receive `ModuleBPNPSymmetryMerge`.

### v2.0.3
* **Added** Auto-Lock on welded assemblies (`ModuleBPNPWeld`): cleanly hides `ModuleB9PartSwitch`, `ModulePartVariants`, and `TweakScale` PAW controls while welded (with a `Variants / Scale: Locked (Unweld to edit)` indicator) and restores every original control losslessly on `Unweld Assembly`.
* **Fixed** `B9PartSwitch.UpdateOnStart()` resource reset protection: snapshots and restores merged welded tank `PartResources` across `.craft` reload and Flight launch so welded B9 fuel tanks never lose absorbed fuel capacity.

### v2.0.2
* **Fixed** Z-fighting on welded `B9PartSwitch` / `ModulePartVariants` parts using `MODEL {}` (e.g. NearFutureLaunchVehicles adapters & tanks) by serializing visual diffs with integer child-index paths (immune to `/` slashes in KSP `MODEL {}` transform names) and replaying welded visual diffs if the Anchor's B9PartSwitch subtype changes.
* **Improved** independent cluster ring shutdown glow: shut-down rings now **smoothly cool down** (swift chamber tail-off + gradual metal bell orange → red → dark fade) and re-ignited rings **smoothly warm back up**, with zero-GC per-ring state that auto-sleeps back to `0.000 ms` CPU once transitions complete.

### v2.0.1
* **Fixed** shut-down cluster outer rings flashing orange/glowing when hovering or during thermal updates by isolating `ModuleColorChanger.UpdateColor` from shared `Part.mpb` (zero-GC `~0.3 ns` fast-path guard).
* **Fixed** VAB/SPH Multi-Select Part Weld picking using `EditorLogic.fetch.editorCamera` / `CameraManager.GetCurrentCamera()`, `Part.layerMask.value`, `FlightGlobals.GetPartUpwardsCached`, and `EventSystem` UI guards.
* **Fixed** VAB/SPH hover & selection highlights only coloring the original Slot 0 part by refreshing `Part.ResetModelRenderersCache`, `highlightRenderer`, `CreateRendererLists`, and `Highlighter.ReinitMaterials` across all 4 modules (`0.000 ms` per-frame).
* **Fixed** `OnPartDie` Unity `SendMessage` signature warning in `BPNPDifferentialThrustVesselModule` and allowed non-crewed structural corridor trusses with `ModuleColorChanger` in `BestPartIsNoPart_Weld.cfg`.

### v2.0.0 — The Complete Part Count Reduction Suite
* **Added** Universal Auto-Fitted RCS Array (`ModuleBPNPRcsArray`) with Radial Rings (`1x–8x`), Dual-Ring (`Top + Bottom` + Mirrored 2nd Ring), Nozzle Packs (`1x–4x`), auto-centered CoM, and TweakScale compensation.
* **Added** General Same-Parent Symmetry & Sibling Leaf-Part Merge (`ModuleBPNPSymmetryMerge`) with decouple-safe parent-symmetry broadcast, Zero-CPU Shared Material light cloning, GPU `Max Active Lights` cap, and lossless VAB `Unmerge`.
* **Added** Runtime Dynamic Multi-Select Part Weld (`ModuleBPNPWeld` + `BPNPWeldEditorAddon`) with VAB/SPH toolbar & `Alt+W` HUD, `+ Connected Safe` flood-fill, symmetric-branch auto-weld, `.craft` synthetic `AttachNode` persistence, and lossless `Unweld Assembly`.
* **Upgraded** Harmony interop to a unified `IBPNPInteropTarget` dispatch architecture.

### v1.1.1
* Fixed `ModuleColorChanger` emissive nozzle glow staying lit on disabled cluster rings.
* Fixed `VesselModule.Activation` flags (`FlightScene | LoadedVessels`) for N1 Differential Thrust Steering and added full plume/emissive visual feedback down to `0%` throttle floor.

### v1.1.0
* Added N1 KORD-style Differential Thrust Steering (`Min Throttle Floor`, Vessel-Wide + Cluster-Only scope, Smart Gimbal `Uncovered + Roll`, full Stock SAS & MechJeb2 `ITorqueProvider`).

### v1.0.0
* Initial release of Universal Engine Cluster (1–50 engines, presets + custom 3-ring builder, ring shutdown, Waterfall/TweakScale/B9/SystemHeat/Restock support).

---

## License

Released under the **[MIT License](LICENSE)** — free to use, study, fork, and bundle in modpacks.
