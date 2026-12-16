# BestPartIsNoPart — Agent Instructions

These instructions apply specifically to the **BestPartIsNoPart** KSP 1.12.5 mod repository (`D:\Game\ksp-mod-dev\projects\BestPartIsNoPart`).

## Mandatory Git Remote & Push Policy

- **Canonical Git Remote (`origin`):** `https://github.com/rafifgpt21-ai/bpinp.git`
- **Default Branch:** `main`
- **ALWAYS auto-commit & push without being asked:** Whenever you complete code edits, bug fixes, patch updates, documentation changes, or version bumps in `BestPartIsNoPart`, you MUST automatically (without waiting for the user to ask):
  1. Verify the Release build compiles cleanly with `0 Warning(s), 0 Error(s)` and passes `Mono.Cecil` PE verification.
  2. Stage and commit all relevant changes with a clear, concise commit message.
  3. Push to `origin main` (`git push origin main`) and confirm the push succeeded.
- Never commit build binaries (`src/bin/`, `src/obj/`, `*.dll`, `*.pdb`, `*.zip`) — compiled release packages belong in GitHub Releases / `D:\Game\ksp-mod-dev\dist\`.

## Build, Verification & Staging Workflow

Always invoke the portable toolchain from `D:\Game\ksp-mod-dev`:

```powershell
# 1. Build Release, run Mono.Cecil PE verification, and create release zip
& "D:\Game\ksp-mod-dev\ksp-dev.cmd" build BestPartIsNoPart -Configuration Release -Zip

# 2. Stage compiled DLL for live KSP testing inside the agent boundary
& "D:\Game\ksp-mod-dev\ksp-dev.cmd" stage BestPartIsNoPart -Target agent-plugins
```

- **Target framework:** `net472` (`<Private>false</Private>` on all KSP/Unity/Harmony references; zero hard dependencies on optional mods like Waterfall, TweakScale, B9PartSwitch, or SystemHeat).
- **ModuleManager patch sync:** Whenever any `.cfg` in `GameData/BestPartIsNoPart/Patches/` changes, mirror it to `D:\Game\KSP REAL DEAL\GameData\zzzzzz-agent-folder\patches\generated\BestPartIsNoPart\` and validate it with `ksp-graph.ps1 validate-patch`.
- **Version bumps:** Keep `src/Properties/AssemblyInfo.cs` (`AssemblyVersion`, `AssemblyFileVersion`, `[KSPAssembly]`), `GameData/BestPartIsNoPart/BestPartIsNoPart.version`, and `README.md` in sync.

## Performance & Safety Invariants

- Maintain **zero-GC hot paths** and **`0.000 ms` Flight CPU overhead** (`enabled = false`) for `ModuleBPNPRcsArray`, `ModuleBPNPWeld`, non-constrained `ModuleBPNPSymmetryMerge`, single/non-constrained `ModuleBPNPEngineCluster`, and idle `BPNPDifferentialThrustVesselModule`.
- Never allow unsafe physics modules (wings/control surfaces, wheels/landing legs, solar panels, decouplers, docking ports, parachutes, crewed parts, `ProceduralPart`, launch clamps, robotics) into `SymmetryMerge` or `Weld`.
- Preserve full reversibility (`Unmerge`, `Unweld`, `EditorLogic.fetch.SetBackup()` Undo) and lossless `.craft` / Flight quicksave-quickload compatibility.
