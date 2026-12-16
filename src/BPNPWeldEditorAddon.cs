using System;
using System.Collections.Generic;
using KSP.UI.Screens;
using UnityEngine;
using UnityEngine.EventSystems;

namespace BestPartIsNoPart
{
    /// <summary>
    /// Lightweight VAB/SPH Multi-Select Part Weld Tool & HUD for BestPartIsNoPart.
    /// Runs ONLY in EditorAny (0 bytes & 0.000 ms in Flight!).
    /// Features procedural ApplicationLauncher icon, Alt+W shortcut, click-through-safe IMGUI HUD,
    /// raycast picking with color-coded highlights, 1-click "+ Connected Safe" flood-fill,
    /// automatic symmetric-branch welding (e.g. 4 symmetric multi-tank boosters in 1 click),
    /// and 1-click Undo-safe Weld / Unweld.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    internal sealed class BPNPWeldEditorAddon : MonoBehaviour
    {
        private const string PickLockId = "BPNP_WeldPickLock";
        private const string HudLockId = "BPNP_WeldHudLock";
        private const int WindowId = 8473291;

        private static readonly Color ColorAnchor = new Color(0.15f, 0.88f, 1.0f, 1f);
        private static readonly Color ColorSelected = new Color(0.20f, 0.96f, 0.35f, 1f);
        private static readonly Color ColorHoverValid = new Color(1.0f, 0.90f, 0.20f, 1f);
        private static readonly Color ColorHoverWelded = new Color(0.95f, 0.45f, 1.0f, 1f);
        private static readonly Color ColorHoverInvalid = new Color(1.0f, 0.25f, 0.25f, 1f);

        private ApplicationLauncherButton _toolbarBtn;
        private Texture2D _iconTex;

        private bool _windowOpen;
        private bool _pickMode = true;
        private bool _autoIncludeSameParentSymmetry = true;
        private bool _pickLockActive;
        private bool _hudLockActive;

        private Rect _windowRect = new Rect(300f, 120f, 300f, 260f);

        private readonly List<Part> _selectedList = new List<Part>(32);
        private readonly HashSet<Part> _selectedSet = new HashSet<Part>();
        private readonly HashSet<Part> _highlightedParts = new HashSet<Part>();
        private Part _hoveredPart;
        private string _hoverReason = string.Empty;
        private bool _hoverEligible;
        private ModuleBPNPWeld _unweldTarget;

        // Cached validation state (recomputed ONLY when selection changes -> near-0 per-frame GC!)
        private Part _anchorPart;
        private List<Part> _absorbedBfs = new List<Part>(32);
        private bool _selectionValid;
        private string _validationMsg = "Click structural/tank parts to select.";
        private float _cachedDryMass;
        private float _cachedTotalMass;
        private int _cachedSymBranches = 1;

        // Reusable raycast buffer (zero per-frame allocations)
        private readonly RaycastHit[] _rayHits = new RaycastHit[32];

        private GUIStyle _headerStyle;
        private GUIStyle _statusOkStyle;
        private GUIStyle _statusWarnStyle;
        private GUIStyle _smallLabelStyle;
        private bool _stylesInit;

        #region Lifecycle & Toolbar

        private void Awake()
        {
            GameEvents.onGUIApplicationLauncherReady.Add(OnAppLauncherReady);
            GameEvents.onGUIApplicationLauncherDestroyed.Add(OnAppLauncherDestroyed);
            GameEvents.onEditorLoad.Add(OnEditorReset);
            GameEvents.onEditorRestart.Add(OnEditorRestart);
            GameEvents.onEditorShipModified.Add(OnShipModified);

            if (ApplicationLauncher.Ready)
                OnAppLauncherReady();
        }

        private void OnDestroy()
        {
            GameEvents.onGUIApplicationLauncherReady.Remove(OnAppLauncherReady);
            GameEvents.onGUIApplicationLauncherDestroyed.Remove(OnAppLauncherDestroyed);
            GameEvents.onEditorLoad.Remove(OnEditorReset);
            GameEvents.onEditorRestart.Remove(OnEditorRestart);
            GameEvents.onEditorShipModified.Remove(OnShipModified);

            ClearSelectionAndHighlights();
            ReleaseAllLocks();
            RemoveToolbarButton();

            if (_iconTex != null)
            {
                Destroy(_iconTex);
                _iconTex = null;
            }
        }

        private void OnAppLauncherReady()
        {
            if (_toolbarBtn != null || ApplicationLauncher.Instance == null) return;
            if (_iconTex == null) _iconTex = CreateProceduralToolbarIcon();

            _toolbarBtn = ApplicationLauncher.Instance.AddModApplication(
                OnToolbarOn,
                OnToolbarOff,
                null,
                null,
                null,
                null,
                ApplicationLauncher.AppScenes.VAB | ApplicationLauncher.AppScenes.SPH,
                _iconTex);
        }

        private void OnAppLauncherDestroyed()
        {
            RemoveToolbarButton();
        }

        private void RemoveToolbarButton()
        {
            if (_toolbarBtn != null && ApplicationLauncher.Instance != null)
                ApplicationLauncher.Instance.RemoveModApplication(_toolbarBtn);
            _toolbarBtn = null;
        }

        private void OnToolbarOn()
        {
            _windowOpen = true;
            _pickMode = true;
            RevalidateSelection();
        }

        private void OnToolbarOff()
        {
            CloseTool();
        }

        private void CloseTool()
        {
            _windowOpen = false;
            ClearSelectionAndHighlights();
            ReleaseAllLocks();
            if (_toolbarBtn != null)
                _toolbarBtn.SetFalse(false);
        }

        private void OnEditorReset(ShipConstruct sc, CraftBrowserDialog.LoadType loadType)
        {
            ClearSelectionAndHighlights();
        }

        private void OnEditorRestart()
        {
            ClearSelectionAndHighlights();
        }

        private void OnShipModified(ShipConstruct sc)
        {
            if (!_windowOpen || _selectedList.Count == 0) return;
            // Prune any deleted parts
            bool changed = false;
            for (int i = _selectedList.Count - 1; i >= 0; i--)
            {
                Part p = _selectedList[i];
                if (p == null || sc == null || !sc.Contains(p))
                {
                    _selectedSet.Remove(p);
                    _selectedList.RemoveAt(i);
                    changed = true;
                }
            }
            if (changed)
            {
                RevalidateSelection();
                RefreshAllHighlights();
            }
        }

        #endregion

        #region Update (Hotkey, Input Locks & Raycast Picking)

        private void Update()
        {
            // Alt+W shortcut toggles the Weld Tool in VAB/SPH
            if ((Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) && Input.GetKeyDown(KeyCode.W))
            {
                if (_windowOpen)
                    CloseTool();
                else
                {
                    _windowOpen = true;
                    _pickMode = true;
                    if (_toolbarBtn != null) _toolbarBtn.SetTrue(false);
                    RevalidateSelection();
                }
            }

            if (!_windowOpen)
            {
                if (_pickLockActive || _hudLockActive) ReleaseAllLocks();
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (_selectedList.Count > 0 || _unweldTarget != null)
                    ClearSelectionAndHighlights();
                else
                    CloseTool();
                return;
            }

            // Mouse position in IMGUI screen space (top-left origin)
            Vector2 guiMouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            bool mouseOverHud = _windowRect.Contains(guiMouse);

            UpdateInputLocks(mouseOverHud);

            // Disable picking while user is dragging a part, mouse is over our HUD, or over a stock KSP uGUI panel
            bool pointerOverKspUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            bool canPick = _pickMode && !mouseOverHud && !pointerOverKspUi && EditorLogic.SelectedPart == null;
            if (!canPick)
            {
                SetHoveredPart(null);
                return;
            }

            Part hitPart = RaycastShipPart();
            SetHoveredPart(hitPart);

            if (hitPart != null && Input.GetMouseButtonDown(0))
            {
                HandlePartClicked(hitPart);
            }
        }

        private void UpdateInputLocks(bool mouseOverHud)
        {
            bool wantHudLock = _windowOpen && mouseOverHud;
            if (wantHudLock && !_hudLockActive)
            {
                InputLockManager.SetControlLock(ControlTypes.EDITOR_LOCK, HudLockId);
                _hudLockActive = true;
            }
            else if (!wantHudLock && _hudLockActive)
            {
                InputLockManager.RemoveControlLock(HudLockId);
                _hudLockActive = false;
            }

            bool wantPickLock = _windowOpen && _pickMode && EditorLogic.SelectedPart == null;
            if (wantPickLock && !_pickLockActive)
            {
                InputLockManager.SetControlLock(
                    ControlTypes.EDITOR_PAD_PICK_PLACE | ControlTypes.EDITOR_PAD_PICK_COPY | ControlTypes.EDITOR_GIZMO_TOOLS,
                    PickLockId);
                _pickLockActive = true;
            }
            else if (!wantPickLock && _pickLockActive)
            {
                InputLockManager.RemoveControlLock(PickLockId);
                _pickLockActive = false;
            }
        }

        private void ReleaseAllLocks()
        {
            if (_pickLockActive)
            {
                InputLockManager.RemoveControlLock(PickLockId);
                _pickLockActive = false;
            }
            if (_hudLockActive)
            {
                InputLockManager.RemoveControlLock(HudLockId);
                _hudLockActive = false;
            }
        }

        private Part RaycastShipPart()
        {
            if (EditorLogic.fetch == null || EditorLogic.fetch.ship == null) return null;
            var shipParts = EditorLogic.fetch.ship.Parts;
            if (shipParts == null || shipParts.Count == 0) return null;

            // KSP VAB/SPH uses EditorLogic.fetch.editorCamera / CameraManager.GetCurrentCamera() (NOT Camera.main!)
            Camera cam = EditorLogic.fetch.editorCamera != null
                ? EditorLogic.fetch.editorCamera
                : CameraManager.GetCurrentCamera();
            if (cam == null) cam = Camera.main;

            if (cam != null)
            {
                Ray ray = cam.ScreenPointToRay(Input.mousePosition);
                int mask = Part.layerMask.value;
                if (mask == 0) mask = LayerUtil.DefaultEquivalent;

                int hitCount = Physics.RaycastNonAlloc(ray, _rayHits, 1000f, mask, QueryTriggerInteraction.Ignore);
                Part best = null;
                float bestDist = float.MaxValue;

                for (int i = 0; i < hitCount; i++)
                {
                    RaycastHit h = _rayHits[i];
                    if (h.collider == null || h.distance >= bestDist) continue;
                    Part p = FlightGlobals.GetPartUpwardsCached(h.collider.gameObject);
                    if (p == null) p = h.collider.GetComponentInParent<Part>();
                    if (p == null || !shipParts.Contains(p)) continue;

                    bestDist = h.distance;
                    best = p;
                }

                if (best != null) return best;
            }

            // Secondary fallback: KSP's own Mouse.HoveredPart
            Part hovered = Mouse.HoveredPart;
            if (hovered != null && shipParts.Contains(hovered))
                return hovered;

            return null;
        }

        private void SetHoveredPart(Part p)
        {
            if (p == _hoveredPart) return;

            Part prev = _hoveredPart;
            _hoveredPart = p;

            if (prev != null)
                ApplyPartHighlight(prev);

            if (p == null)
            {
                _hoverEligible = false;
                _hoverReason = string.Empty;
                return;
            }

            var w = p.FindModuleImplementing<ModuleBPNPWeld>();
            if (w != null && w.IsWelded)
            {
                _hoverEligible = false;
                _hoverReason = $"Already welded ({w.WeldedPartCount} parts) — click to Unweld";
            }
            else
            {
                _hoverEligible = BPNPPartSafety.IsWeldEligiblePart(p, out _hoverReason);
                if (_hoverEligible && p.FindModuleImplementing<ModuleBPNPWeld>() == null)
                {
                    _hoverEligible = false;
                    _hoverReason = "Part lacks ModuleBPNPWeld";
                }
            }

            ApplyPartHighlight(p);
        }

        private void HandlePartClicked(Part clicked)
        {
            if (clicked == null) return;

            var weldMod = clicked.FindModuleImplementing<ModuleBPNPWeld>();
            if (weldMod != null && weldMod.IsWelded)
            {
                _unweldTarget = weldMod;
                return;
            }

            if (!BPNPPartSafety.IsWeldEligiblePart(clicked, out string reason) || weldMod == null)
            {
                ScreenMessages.PostScreenMessage("[BPNP Weld] Cannot select: " + (reason ?? "Part not weldable"), 2.5f, ScreenMessageStyle.UPPER_CENTER);
                return;
            }

            _unweldTarget = null;
            bool removing = _selectedSet.Contains(clicked);

            if (removing)
            {
                RemoveSelected(clicked);
                if (_autoIncludeSameParentSymmetry && clicked.symmetryCounterparts != null)
                {
                    for (int i = 0; i < clicked.symmetryCounterparts.Count; i++)
                    {
                        Part cp = clicked.symmetryCounterparts[i];
                        if (cp != null && cp.parent == clicked.parent)
                            RemoveSelected(cp);
                    }
                }
            }
            else
            {
                AddSelected(clicked);
                if (_autoIncludeSameParentSymmetry && clicked.symmetryCounterparts != null)
                {
                    for (int i = 0; i < clicked.symmetryCounterparts.Count; i++)
                    {
                        Part cp = clicked.symmetryCounterparts[i];
                        if (cp != null && cp.parent == clicked.parent &&
                            BPNPPartSafety.IsWeldEligiblePart(cp, out _) &&
                            cp.FindModuleImplementing<ModuleBPNPWeld>() != null)
                        {
                            AddSelected(cp);
                        }
                    }
                }
            }

            RevalidateSelection();
            RefreshAllHighlights();
        }

        private void AddSelected(Part p)
        {
            if (p == null || !_selectedSet.Add(p)) return;
            _selectedList.Add(p);
        }

        private void RemoveSelected(Part p)
        {
            if (p == null || !_selectedSet.Remove(p)) return;
            _selectedList.Remove(p);
            ResetPartHighlight(p);
        }

        #endregion

        #region Flood-Fill, Validation & Symmetric-Branch Weld Execution

        private void SelectConnectedSafeNeighbors()
        {
            if (_selectedList.Count == 0) return;

            var queue = new Queue<Part>(_selectedList);
            int added = 0;

            while (queue.Count > 0 && _selectedList.Count < 120)
            {
                Part cur = queue.Dequeue();
                if (cur == null) continue;

                // Check parent
                if (cur.parent != null && !_selectedSet.Contains(cur.parent) && IsFloodFillCandidate(cur.parent))
                {
                    AddSelected(cur.parent);
                    queue.Enqueue(cur.parent);
                    added++;
                }

                // Check children
                if (cur.children != null)
                {
                    for (int i = 0; i < cur.children.Count; i++)
                    {
                        Part ch = cur.children[i];
                        if (ch == null || _selectedSet.Contains(ch)) continue;
                        if (IsFloodFillCandidate(ch))
                        {
                            AddSelected(ch);
                            queue.Enqueue(ch);
                            added++;
                        }
                    }
                }
            }

            if (added > 0)
            {
                RevalidateSelection();
                RefreshAllHighlights();
            }
        }

        private static bool IsFloodFillCandidate(Part p)
        {
            return p != null &&
                   BPNPPartSafety.IsWeldEligiblePart(p, out _) &&
                   p.FindModuleImplementing<ModuleBPNPWeld>() != null;
        }

        private void RevalidateSelection()
        {
            _anchorPart = null;
            _absorbedBfs.Clear();
            _selectionValid = false;
            _cachedDryMass = 0f;
            _cachedTotalMass = 0f;
            _cachedSymBranches = 1;

            if (_selectedList.Count == 0)
            {
                _validationMsg = "Click structural/tank parts to select.";
                return;
            }

            if (_selectedList.Count < 2)
            {
                _anchorPart = _selectedList[0];
                ComputeMassPreview();
                _validationMsg = "Select at least 2 connected parts.";
                return;
            }

            // Find all roots of the induced subgraph (parts whose parent is NOT in _selectedSet)
            int rootCount = 0;
            Part uniqueRoot = null;
            for (int i = 0; i < _selectedList.Count; i++)
            {
                Part p = _selectedList[i];
                if (p == null) continue;
                if (p.parent == null || !_selectedSet.Contains(p.parent))
                {
                    rootCount++;
                    uniqueRoot = p;
                }
            }

            if (rootCount != 1 || uniqueRoot == null)
            {
                _validationMsg = $"Disconnected selection ({rootCount} separate groups).";
                ComputeMassPreview();
                return;
            }

            // Build BFS order starting from uniqueRoot
            _anchorPart = uniqueRoot;
            var queue = new Queue<Part>();
            queue.Enqueue(uniqueRoot);

            while (queue.Count > 0)
            {
                Part cur = queue.Dequeue();
                if (cur.children == null) continue;
                for (int i = 0; i < cur.children.Count; i++)
                {
                    Part ch = cur.children[i];
                    if (ch != null && _selectedSet.Contains(ch))
                    {
                        _absorbedBfs.Add(ch);
                        queue.Enqueue(ch);
                    }
                }
            }

            if (_absorbedBfs.Count + 1 != _selectedList.Count)
            {
                _validationMsg = "Selection is not a single connected tree.";
                ComputeMassPreview();
                return;
            }

            // Check symmetry consistency:
            // Case A: Anchor has no symmetry counterparts -> valid as single branch (if any absorbed part has external symmetry, warn or auto-check)
            // Case B: Anchor has symmetry counterparts -> verify if all absorbed parts have matching counterparts on symmetric branches!
            if (_anchorPart.symmetryCounterparts != null && _anchorPart.symmetryCounterparts.Count > 0)
            {
                var branches = TryBuildSymmetricBranches(_anchorPart, _absorbedBfs);
                if (branches != null)
                {
                    _cachedSymBranches = branches.Count;
                }
                else
                {
                    _validationMsg = "Partial symmetry mismatch: select whole symmetric group or strip symmetry.";
                    ComputeMassPreview();
                    return;
                }
            }
            else
            {
                // Anchor is non-symmetric; check that no absorbed part leaves dangling external symmetry counterparts
                for (int i = 0; i < _absorbedBfs.Count; i++)
                {
                    Part ap = _absorbedBfs[i];
                    if (ap.symmetryCounterparts == null) continue;
                    for (int c = 0; c < ap.symmetryCounterparts.Count; c++)
                    {
                        Part cp = ap.symmetryCounterparts[c];
                        if (cp != null && !_selectedSet.Contains(cp))
                        {
                            _validationMsg = $"Include all symmetry counterparts of {ap.partInfo.title}.";
                            ComputeMassPreview();
                            return;
                        }
                    }
                }
            }

            ComputeMassPreview();
            _selectionValid = true;
            int totalSaved = _absorbedBfs.Count * _cachedSymBranches;
            _validationMsg = _cachedSymBranches > 1
                ? $"Ready! {_cachedSymBranches}x symmetric branches (-{totalSaved} parts)"
                : $"Ready! {_selectedList.Count} -> 1 part (-{_absorbedBfs.Count} parts & joints)";
        }

        private void ComputeMassPreview()
        {
            float dry = 0f, tot = 0f;
            for (int i = 0; i < _selectedList.Count; i++)
            {
                Part p = _selectedList[i];
                if (p == null) continue;
                float bm = p.partInfo != null && p.partInfo.partPrefab != null ? p.partInfo.partPrefab.mass : p.mass;
                float dm = Mathf.Max(0f, bm + p.GetModuleMass(bm));
                dry += dm;
                tot += dm + p.GetResourceMass();
            }
            _cachedDryMass = dry;
            _cachedTotalMass = tot;
        }

        /// <summary>
        /// If Anchor has symmetry counterparts (e.g. 4 symmetric radial boosters), maps each absorbed part
        /// to its matching symmetry counterpart descending from each symmetric anchor so all branches weld identically!
        /// </summary>
        private List<Tuple<Part, List<Part>>> TryBuildSymmetricBranches(Part primaryAnchor, List<Part> primaryAbsorbed)
        {
            var anchors = new List<Part> { primaryAnchor };
            for (int i = 0; i < primaryAnchor.symmetryCounterparts.Count; i++)
            {
                Part cp = primaryAnchor.symmetryCounterparts[i];
                if (cp != null && cp != primaryAnchor && !_selectedSet.Contains(cp) && !anchors.Contains(cp))
                    anchors.Add(cp);
            }

            var result = new List<Tuple<Part, List<Part>>>(anchors.Count)
            {
                new Tuple<Part, List<Part>>(primaryAnchor, new List<Part>(primaryAbsorbed))
            };

            for (int b = 1; b < anchors.Count; b++)
            {
                Part branchAnchor = anchors[b];
                if (branchAnchor.FindModuleImplementing<ModuleBPNPWeld>() == null) return null;

                var branchParts = new List<Part>(primaryAbsorbed.Count);
                var branchSet = new HashSet<Part> { branchAnchor };

                for (int i = 0; i < primaryAbsorbed.Count; i++)
                {
                    Part src = primaryAbsorbed[i];
                    Part match = null;
                    if (src.symmetryCounterparts != null)
                    {
                        for (int c = 0; c < src.symmetryCounterparts.Count; c++)
                        {
                            Part cand = src.symmetryCounterparts[c];
                            if (cand != null && cand.parent != null && branchSet.Contains(cand.parent) &&
                                cand.partInfo.name == src.partInfo.name &&
                                BPNPPartSafety.IsWeldEligiblePart(cand, out _))
                            {
                                match = cand;
                                break;
                            }
                        }
                    }

                    if (match == null) return null;
                    branchParts.Add(match);
                    branchSet.Add(match);
                }

                result.Add(new Tuple<Part, List<Part>>(branchAnchor, branchParts));
            }

            return result;
        }

        private void ExecuteSelectedWeld()
        {
            if (!_selectionValid || _anchorPart == null || _absorbedBfs.Count == 0) return;
            if (EditorLogic.fetch == null || EditorLogic.fetch.ship == null) return;

            ShipConstruct ship = EditorLogic.fetch.ship;
            List<Tuple<Part, List<Part>>> branches = null;
            if (_anchorPart.symmetryCounterparts != null && _anchorPart.symmetryCounterparts.Count > 0)
            {
                branches = TryBuildSymmetricBranches(_anchorPart, _absorbedBfs);
                if (branches == null) return;
            }
            else
            {
                branches = new List<Tuple<Part, List<Part>>>
                {
                    new Tuple<Part, List<Part>>(_anchorPart, new List<Part>(_absorbedBfs))
                };
            }

            // Clear visual highlights BEFORE saving Undo backup so highlights aren't baked in!
            ClearSelectionAndHighlights();
            EditorLogic.fetch.SetBackup();

            int totalAbsorbed = 0;
            for (int b = 0; b < branches.Count; b++)
            {
                Part anchor = branches[b].Item1;
                List<Part> absorbed = branches[b].Item2;
                var weldMod = anchor.FindModuleImplementing<ModuleBPNPWeld>();
                if (weldMod == null) continue;

                if (weldMod.ExecuteWeld(absorbed, ship, out string err))
                    totalAbsorbed += absorbed.Count;
                else
                    Debug.LogWarning("[BestPartIsNoPart] Weld branch failed: " + err);
            }

            GameEvents.onEditorShipModified.Fire(ship);
            if (totalAbsorbed > 0)
            {
                ScreenMessages.PostScreenMessage(
                    $"[BPNP] Welded assembly! Eliminated {totalAbsorbed} part{(totalAbsorbed == 1 ? "" : "s")} & physics joint{(totalAbsorbed == 1 ? "" : "s")}.",
                    3.5f,
                    ScreenMessageStyle.UPPER_CENTER);
            }
        }

        #endregion

        #region Highlights

        private void RefreshAllHighlights()
        {
            foreach (Part p in _highlightedParts)
            {
                if (p != null) ApplyPartHighlight(p);
            }
            for (int i = 0; i < _selectedList.Count; i++)
            {
                if (_selectedList[i] != null) ApplyPartHighlight(_selectedList[i]);
            }
            if (_hoveredPart != null)
                ApplyPartHighlight(_hoveredPart);
        }

        private void ApplyPartHighlight(Part p)
        {
            if (p == null) return;

            if (_selectedSet.Contains(p))
            {
                Color c = (p == _anchorPart) ? ColorAnchor : ColorSelected;
                p.SetHighlightType(Part.HighlightType.AlwaysOn);
                p.SetHighlight(true, false);
                p.SetHighlightColor(c);
                _highlightedParts.Add(p);
                return;
            }

            if (p == _hoveredPart)
            {
                Color c;
                var w = p.FindModuleImplementing<ModuleBPNPWeld>();
                if (w != null && w.IsWelded) c = ColorHoverWelded;
                else c = _hoverEligible ? ColorHoverValid : ColorHoverInvalid;

                p.SetHighlightType(Part.HighlightType.AlwaysOn);
                p.SetHighlight(true, false);
                p.SetHighlightColor(c);
                _highlightedParts.Add(p);
                return;
            }

            ResetPartHighlight(p);
        }

        private void ResetPartHighlight(Part p)
        {
            if (p == null) return;
            p.SetHighlightDefault();
            _highlightedParts.Remove(p);
        }

        private void ClearSelectionAndHighlights()
        {
            foreach (Part p in _highlightedParts)
            {
                if (p != null) p.SetHighlightDefault();
            }
            _highlightedParts.Clear();
            _selectedList.Clear();
            _selectedSet.Clear();
            _hoveredPart = null;
            _unweldTarget = null;
            _anchorPart = null;
            _absorbedBfs.Clear();
            _selectionValid = false;
            _validationMsg = "Click structural/tank parts to select.";
            _cachedDryMass = 0f;
            _cachedTotalMass = 0f;
            _cachedSymBranches = 1;
        }

        #endregion

        #region Compact IMGUI HUD

        private void OnGUI()
        {
            if (!_windowOpen) return;

            EnsureStyles();
            GUI.skin = HighLogic.Skin;
            _windowRect = GUILayout.Window(WindowId, _windowRect, DrawWindow, "BestPartIsNoPart — Part Weld", GUILayout.Width(300f));

            // Keep window within screen bounds
            _windowRect.x = Mathf.Clamp(_windowRect.x, 0f, Mathf.Max(0f, Screen.width - _windowRect.width));
            _windowRect.y = Mathf.Clamp(_windowRect.y, 0f, Mathf.Max(0f, Screen.height - _windowRect.height));
        }

        private void EnsureStyles()
        {
            if (_stylesInit) return;
            _stylesInit = true;

            _headerStyle = new GUIStyle(HighLogic.Skin.label)
            {
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.75f, 0.94f, 1f) }
            };
            _statusOkStyle = new GUIStyle(HighLogic.Skin.label)
            {
                wordWrap = true,
                normal = { textColor = new Color(0.45f, 1f, 0.55f) }
            };
            _statusWarnStyle = new GUIStyle(HighLogic.Skin.label)
            {
                wordWrap = true,
                normal = { textColor = new Color(1f, 0.78f, 0.35f) }
            };
            _smallLabelStyle = new GUIStyle(HighLogic.Skin.label)
            {
                fontSize = 11,
                wordWrap = true,
                normal = { textColor = new Color(0.85f, 0.85f, 0.88f) }
            };
        }

        private void DrawWindow(int id)
        {
            GUILayout.BeginVertical();

            // Top mode toggles
            GUILayout.BeginHorizontal();
            bool newPick = GUILayout.Toggle(_pickMode, _pickMode ? "Pick Mode: ON" : "Pick Mode: OFF", GUI.skin.button);
            if (newPick != _pickMode)
            {
                _pickMode = newPick;
                if (!_pickMode) SetHoveredPart(null);
            }
            if (GUILayout.Button("Close", GUILayout.Width(58f)))
            {
                CloseTool();
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
                return;
            }
            GUILayout.EndHorizontal();

            _autoIncludeSameParentSymmetry = GUILayout.Toggle(_autoIncludeSameParentSymmetry, " Auto-include same-parent symmetry");

            GUILayout.Space(4f);

            // Selection & Anchor stats
            GUILayout.Label($"Selected: {_selectedList.Count} part{(_selectedList.Count == 1 ? "" : "s")}", _headerStyle);
            if (_anchorPart != null && _anchorPart.partInfo != null)
            {
                GUILayout.Label($"Anchor (Cyan): {_anchorPart.partInfo.title}", _smallLabelStyle);
                GUILayout.Label($"Mass: {_cachedDryMass:F2} t dry / {_cachedTotalMass:F2} t wet", _smallLabelStyle);
            }

            GUILayout.Label(_validationMsg, _selectionValid ? _statusOkStyle : _statusWarnStyle);

            if (_hoveredPart != null && _hoveredPart.partInfo != null)
            {
                if (_hoverEligible)
                    GUILayout.Label($"Hover: {_hoveredPart.partInfo.title} (Click to toggle)", _statusOkStyle);
                else if (!string.IsNullOrEmpty(_hoverReason))
                    GUILayout.Label($"Hover: {_hoveredPart.partInfo.title} — {_hoverReason}", _statusWarnStyle);
            }

            GUILayout.Space(6f);

            // Helper selection row
            GUILayout.BeginHorizontal();
            GUI.enabled = _selectedList.Count > 0;
            if (GUILayout.Button("+ Connected Safe"))
                SelectConnectedSafeNeighbors();
            if (GUILayout.Button("Clear", GUILayout.Width(64f)))
                ClearSelectionAndHighlights();
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            // Execute Weld button
            GUI.enabled = _selectionValid;
            string weldLabel = _selectionValid
                ? (_cachedSymBranches > 1
                    ? $"Weld {_selectedList.Count} -> 1 (x{_cachedSymBranches} branches)"
                    : $"Weld {_selectedList.Count} Parts -> 1 Part")
                : "Weld Selected";
            if (GUILayout.Button(weldLabel, GUILayout.Height(28f)))
                ExecuteSelectedWeld();
            GUI.enabled = true;

            // Quick Unweld section when user clicks an already-welded part
            if (_unweldTarget != null && _unweldTarget.IsWelded)
            {
                GUILayout.Space(6f);
                GUILayout.Label($"Welded target: {_unweldTarget.part.partInfo.title} ({_unweldTarget.WeldedPartCount} parts)", _headerStyle);
                if (GUILayout.Button($"Unweld Assembly ({_unweldTarget.WeldedPartCount} parts)"))
                {
                    ModuleBPNPWeld target = _unweldTarget;
                    _unweldTarget = null;
                    target.UnweldEvent();
                }
            }

            GUILayout.Space(4f);
            GUILayout.Label("Shortcut: Alt+W | Cyan=Anchor, Green=Selected\nAllowed: Structural, Fuel Tanks, Batteries", _smallLabelStyle);

            GUILayout.EndVertical();
            GUI.DragWindow(new Rect(0f, 0f, 10000f, 24f));
        }

        private static Texture2D CreateProceduralToolbarIcon()
        {
            const int size = 38;
            var tex = new Texture2D(size, size, TextureFormat.ARGB32, false);
            var clear = new Color32(0, 0, 0, 0);
            var bg = new Color32(22, 34, 46, 225);
            var border = new Color32(85, 215, 255, 255);
            var solid = new Color32(235, 248, 255, 255);
            var spark = new Color32(90, 255, 165, 255);

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool inBox = x >= 2 && x <= size - 3 && y >= 2 && y <= size - 3;
                    bool isBorder = inBox && (x == 2 || x == size - 3 || y == 2 || y == size - 3);
                    if (!inBox)
                    {
                        pixels[y * size + x] = clear;
                    }
                    else if (isBorder)
                    {
                        pixels[y * size + x] = border;
                    }
                    else
                    {
                        pixels[y * size + x] = bg;
                    }
                }
            }

            // Draw two blocks merging into one solid welded bar in the center (symbolic Weld icon)
            DrawRect(pixels, size, 7, 10, 14, 27, solid);
            DrawRect(pixels, size, 23, 10, 30, 27, solid);
            // Fusion seam / spark in center
            DrawRect(pixels, size, 15, 15, 22, 22, spark);
            DrawRect(pixels, size, 17, 8, 20, 29, border);

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }

        private static void DrawRect(Color32[] px, int size, int x0, int y0, int x1, int y1, Color32 col)
        {
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if (x >= 0 && x < size && y >= 0 && y < size)
                        px[y * size + x] = col;
                }
            }
        }

        #endregion
    }
}
