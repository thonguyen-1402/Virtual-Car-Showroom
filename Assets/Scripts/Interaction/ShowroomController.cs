using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Owns all Showroom interaction: raycasting, panel navigation, colour palette,
/// door animation, turntable view, and seat entry.
/// Attach to an empty GameObject named "ShowroomController".
///
/// Expected Canvas hierarchy (ShowroomPanel children):
///   MainButtonsPanel  — Btn_ChangeColor, Btn_View, Btn_Info, Btn_TestDrive, Btn_CloseShowroom
///   ColorMenuPanel    — Btn_Red, Btn_Cyan, Btn_Blue, Btn_Grey, Btn_Black, Btn_CloseColorMenu
///   ViewModePanel     — Btn_CloseView
///   InfoPanel         — Btn_CloseInfo
/// </summary>
public class ShowroomController : MonoBehaviour
{
    public static ShowroomController Instance { get; private set; }

    // ─── Inspector assignments ────────────────────────────────────────────────
    // Per-car body Transform / Renderer now live on each car's InteractableCar component.
    // Assign your 'Interactable' layer here in the Inspector.
    public LayerMask  interactableLayerMask;

    // ─── Info panel text targets (cached at runtime — no Inspector slots) ─────
    // The MainCanvas is instantiated at runtime, so dragging-in won't work.
    // FindInfoTexts() locates these by name on the spawned Canvas using
    // GetComponentsInChildren<TextMeshProUGUI>(true) — the 'true' includes
    // inactive children, which matters because InfoPanel starts hidden.
    private TextMeshProUGUI _infoCarNameText;
    private TextMeshProUGUI _infoCarPriceText;
    private TextMeshProUGUI _infoCarDescriptionText;
    private Image           _infoCarDisplayImage;

    // ─── Double-click detection ───────────────────────────────────────────────
    private float       _lastClickTime;
    private const float DoubleClickThreshold = 0.3f;

    // ─── Panels ───────────────────────────────────────────────────────────────
    private GameObject _showroomPanelRoot;
    private GameObject _mainButtonsPanel;
    private GameObject _colorMenuPanel;
    private GameObject _viewModePanel;
    private GameObject _infoPanel;
    private GameObject _interiorPanel;

    // ─── Door animation ───────────────────────────────────────────────────────
    private readonly Dictionary<Transform, float> _doorBaseAngle  = new();
    private readonly Dictionary<Transform, bool>  _doorIsOpen     = new();
    private readonly HashSet<Transform>            _animatingDoors = new();
    private const float DoorOpenAngle = 60f;
    private const float DoorAnimTime  = 0.35f;

    // ─── Turntable ────────────────────────────────────────────────────────────
    private bool             _isRotating;            // auto-spin (after double-click zoom)
    private bool             _isManualRotateMode;    // user LMB-drag rotates the car (View button)
    private InteractableCar  _viewingCar;            // the car the user double-clicked
    private const float      TurntableSpeed           = 35f;
    private const float      ManualRotateSensitivity  = 8f;

    // ─── Cached yield instructions ────────────────────────────────────────────
    private static readonly WaitForSeconds WaitZoomDuration = new(0.75f);

    // =========================================================================
    // Lifecycle
    // =========================================================================

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        if (interactableLayerMask.value == 0)
            Debug.LogWarning("[ShowroomController] interactableLayerMask is empty — " +
                             "assign the 'Interactable' layer in the Inspector.");
    }

    private IEnumerator Start()
    {
        yield return null; // Wait one frame for UIManager.Start() to spawn the Canvas.

        FindAndHidePanels();
        FindInfoTexts();
        BindAllButtons();
    }

    // Hunts down the InfoPanel TMP text boxes AND Image_CarDisplay by name.
    // Runs once at startup (after the runtime-instantiated MainCanvas exists)
    // so PopulateInfoPanel can just assign values without re-searching every click.
    private void FindInfoTexts()
    {
        if (_showroomPanelRoot == null) return;

        Canvas canvas = _showroomPanelRoot.GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            Debug.LogWarning("[ShowroomController] No parent Canvas found for ShowroomPanel — " +
                             "info texts/images cannot be located.");
            return;
        }

        // 'true' MUST be passed so inactive children are included — InfoPanel starts
        // hidden until the user clicks the Info button, so its TMP/Image children are inactive.
        TextMeshProUGUI[] allTexts = canvas.GetComponentsInChildren<TextMeshProUGUI>(true);
        foreach (TextMeshProUGUI t in allTexts)
        {
            switch (t.name)
            {
                case "Text_Carname":     _infoCarNameText        = t; break;
                case "Text_Price":       _infoCarPriceText       = t; break;
                case "Text_Description": _infoCarDescriptionText = t; break;
            }
        }

        Image[] allImages = canvas.GetComponentsInChildren<Image>(true);
        foreach (Image img in allImages)
        {
            if (img.name == "Image_CarDisplay")
            {
                _infoCarDisplayImage = img;
                break;
            }
        }

        Debug.Log("[ShowroomController] Info UI found — " +
                  $"Carname:{(_infoCarNameText != null ? "OK" : "MISSING")}, " +
                  $"Price:{(_infoCarPriceText != null ? "OK" : "MISSING")}, " +
                  $"Description:{(_infoCarDescriptionText != null ? "OK" : "MISSING")}, " +
                  $"CarDisplay:{(_infoCarDisplayImage != null ? "OK" : "MISSING")}");
    }

    // =========================================================================
    // Panel Discovery & Initialization
    // =========================================================================

    private void FindAndHidePanels()
    {
        // Locate ShowroomPanel anywhere in any active Canvas (including inactive children).
        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include))
        {
            Transform t = DeepFind(canvas.transform, "ShowroomPanel");
            if (t != null) { _showroomPanelRoot = t.gameObject; break; }
        }

        if (_showroomPanelRoot == null)
        {
            Debug.LogError("[ShowroomController] 'ShowroomPanel' not found. " +
                           "Ensure it is a direct child of MainCanvas.");
            return;
        }

        // Locate sub-panels within ShowroomPanel.
        _mainButtonsPanel = Require(_showroomPanelRoot.transform, "MainButtonsPanel");
        _colorMenuPanel   = Require(_showroomPanelRoot.transform, "ColorMenuPanel");
        _viewModePanel    = Require(_showroomPanelRoot.transform, "ViewModePanel");
        _infoPanel        = Require(_showroomPanelRoot.transform, "InfoPanel");
        _interiorPanel    = Require(_showroomPanelRoot.transform, "InteriorPanel");

        // ShowroomPanel is a transparent container — the root must stay active so its
        // children (sub-panels) can be toggled independently. Any Image on the root
        // would bleed through as a permanent background whenever any sub-panel is
        // visible. Disabling it here makes each sub-panel fully own its own visual.
        Image rootImage = _showroomPanelRoot.GetComponent<Image>();
        if (rootImage != null) rootImage.enabled = false;

        // Sub-panels are individually forced hidden so ShowSubPanel can activate
        // exactly one at a time without leftover state from the prefab.
        _showroomPanelRoot.SetActive(false);
        if (_mainButtonsPanel != null) _mainButtonsPanel.SetActive(false);
        if (_colorMenuPanel   != null) _colorMenuPanel.SetActive(false);
        if (_viewModePanel    != null) _viewModePanel.SetActive(false);
        if (_infoPanel        != null) _infoPanel.SetActive(false);
        if (_interiorPanel    != null) _interiorPanel.SetActive(false);

        Debug.Log("[ShowroomController] All panels cached and hidden.");
    }

    // =========================================================================
    // Button Binding
    // =========================================================================

    private void BindAllButtons()
    {
        // ── Main panel ──────────────────────────────────────────────────────
        BindBtn("Btn_ChangeColor",   OnChangeColorClicked);
        BindBtn("Btn_View",          OnViewClicked);
        BindBtn("Btn_Info",          OnInfoClicked);
        BindBtn("Btn_TestDrive",     OnTestDriveClicked);
        BindBtn("Btn_CloseShowroom", OnCloseShowroomClicked);

        // ── Colour menu ─────────────────────────────────────────────────────
        BindBtn("Btn_Red",           () => ApplyColor(Color.red));
        BindBtn("Btn_Cyan",          () => ApplyColor(Color.cyan));
        BindBtn("Btn_Blue",          () => ApplyColor(Color.blue));
        BindBtn("Btn_Grey",          () => ApplyColor(Color.grey));
        BindBtn("Btn_Black",         () => ApplyColor(Color.black));
        BindBtn("Btn_Original",      OnResetColorClicked);
        BindBtn("Btn_CloseColorMenu",OnCloseColorMenuClicked);

        // ── View mode ────────────────────────────────────────────────────────
        BindBtn("Btn_CloseView",     OnCloseViewClicked);

        // ── Info panel ───────────────────────────────────────────────────────
        BindBtn("Btn_CloseInfo",     OnCloseInfoClicked);

        // ── Interior view ────────────────────────────────────────────────────
        BindBtn("Btn_ViewInterior",  OnViewInteriorClicked);
        BindBtn("Btn_CloseInterior", OnCloseInteriorClicked);
    }

    private void BindBtn(string btnName, UnityEngine.Events.UnityAction callback)
    {
        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include))
        {
            Transform t = DeepFind(canvas.transform, btnName);
            if (t == null) continue;

            Button btn = t.GetComponent<Button>();
            if (btn == null)
            {
                Debug.LogError($"[ShowroomController] '{btnName}' found but has no Button component.");
                return;
            }

            btn.onClick.AddListener(callback);
            return; // Found and bound — stop searching.
        }
        Debug.LogError($"[ShowroomController] Button '{btnName}' not found in any Canvas. " +
                       "Check the name matches exactly (case-sensitive).");
    }

    // =========================================================================
    // Update — State-Gated
    // =========================================================================

    private void Update()
    {
        if (GameManager.Instance == null ||
            GameManager.Instance.CurrentState != AppState.Showroom) return;

        // Manual rotate mode (View button) hijacks the mouse so LMB-drag spins the car
        // instead of triggering raycasts / double-clicks on the same car.
        if (_isManualRotateMode)
            HandleManualRotation();
        else
            HandleMouseInput();

        if (Input.GetKeyDown(KeyCode.F))
            TrySitInCar();

        // Auto-rotation (double-click flow) — rotates whatever Transform the car's
        // InteractableCar component points at (root for whole-car spin, child for body-only).
        if (_isRotating && _viewingCar != null && _viewingCar.carBodyVisuals != null)
            _viewingCar.carBodyVisuals.Rotate(Vector3.up, TurntableSpeed * Time.deltaTime, Space.World);
    }

    private void HandleManualRotation()
    {
        if (_viewingCar == null || _viewingCar.carBodyVisuals == null) return;
        if (!Input.GetMouseButton(0)) return;

        // Drag right → spin car counter-clockwise (visually feels like dragging the model).
        float deltaX = Input.GetAxis("Mouse X");
        _viewingCar.carBodyVisuals.Rotate(Vector3.up, -deltaX * ManualRotateSensitivity, Space.World);
    }

    // =========================================================================
    // Input Handling
    // =========================================================================

    private void HandleMouseInput()
    {
        if (!Input.GetMouseButtonDown(0)) return;

        bool isDoubleClick = (Time.time - _lastClickTime) < DoubleClickThreshold;
        _lastClickTime = Time.time;

        // Mouse-pick ray: shoots from the camera through whatever the cursor is over.
        // The user clicks on objects with the mouse, not whatever the camera is aimed at.
        Ray ray = CameraController.Instance.Cam.ScreenPointToRay(Input.mousePosition);

        int mask = interactableLayerMask.value != 0
            ? interactableLayerMask.value
            : Physics.DefaultRaycastLayers;

        // Red laser visible in Scene view for 2 s — exactly mirrors the cast above.
        Debug.DrawRay(ray.origin, ray.direction * 100f, Color.red, 2f);

        if (!Physics.Raycast(ray, out RaycastHit hit, 100f, mask))
        {
            Debug.Log("[ShowroomController] Raycast hit nothing.");
            return;
        }

        GameObject hitObj = hit.collider.gameObject;
        Debug.Log($"[ShowroomController] Raycast hit: '{hitObj.name}' (layer {hitObj.layer})");

        // Doors are detected by name on any child collider.
        bool isDoor = hitObj.name == "Door_Left" || hitObj.name == "Door_Right";
        if (isDoor)
        {
            ToggleDoor(hitObj.transform);
            return;
        }

        // Identify the car by component — works for any car carrying an InteractableCar
        // marker. GetComponentInParent walks up the hierarchy so it still resolves when
        // the ray hits a child mesh that has its own collider.
        InteractableCar car = hit.collider.GetComponentInParent<InteractableCar>();
        if (car != null)
        {
            Debug.Log($"[ShowroomController] Car selected ('{car.name}') — isDoubleClick={isDoubleClick}");
            if (isDoubleClick)
                StartCoroutine(ZoomThenShowMenu(car));
        }
    }

    private IEnumerator ZoomThenShowMenu(InteractableCar car)
    {
        Debug.Log("[ShowroomController] Double-click confirmed — starting zoom.");
        _viewingCar = car;

        // Snapshot the player's pre-click pose BEFORE any zoom happens so the
        // close button returns them to exactly where they were standing.
        if (CameraController.Instance != null) CameraController.Instance.CapturePlayerPose();

        // Load this car's info strings into the Info panel text up front, so when
        // the user later clicks 'Info' the panel reveals already-populated content.
        PopulateInfoPanel(car);

        // First zoom: approach from the SAFE side of the car based on its parkedLocation.
        // RightWall cars get approached from the left; everything else uses the right side.
        Vector3 approachDir = car.parkedLocation == ParkedLocation.RightWall
                              ? -car.transform.right
                              :  car.transform.right;

        if (CameraController.Instance != null)
        {
            CameraController.Instance.ZoomToTarget(car.transform, car.zoomDistance, approachDir);
            yield return WaitZoomDuration;
        }

        Debug.Log("[ShowroomController] Showing main menu panel.");
        ShowSubPanel(_mainButtonsPanel);

        _isRotating         = true;
        _isManualRotateMode = false;
    }

    // =========================================================================
    // Panel Navigation
    // =========================================================================

    /// <summary>
    /// Activates the ShowroomPanel root and switches to exactly one sub-panel.
    /// All other sub-panels are explicitly hidden so none bleed through.
    /// </summary>
    private void ShowSubPanel(GameObject target)
    {
        if (_showroomPanelRoot == null) return;

        _showroomPanelRoot.SetActive(true);

        if (_mainButtonsPanel != null) _mainButtonsPanel.SetActive(_mainButtonsPanel == target);
        if (_colorMenuPanel   != null) _colorMenuPanel.SetActive(_colorMenuPanel   == target);
        if (_viewModePanel    != null) _viewModePanel.SetActive(_viewModePanel     == target);
        if (_infoPanel        != null) _infoPanel.SetActive(_infoPanel             == target);
        if (_interiorPanel    != null) _interiorPanel.SetActive(_interiorPanel     == target);

        Debug.Log($"[ShowroomController] Showing sub-panel: '{(target != null ? target.name : "null")}'.");
    }

    private void HideAll()
    {
        if (_showroomPanelRoot != null) _showroomPanelRoot.SetActive(false);
        Debug.Log("[ShowroomController] All panels hidden.");
    }

    // =========================================================================
    // Main Panel Callbacks
    // =========================================================================

    private void OnChangeColorClicked()   => ShowSubPanel(_colorMenuPanel);

    private void OnViewClicked()
    {
        // View mode: STOP auto-spin, ENABLE manual LMB-drag rotation.
        _isRotating         = false;
        _isManualRotateMode = true;

        // Second zoom only happens when the car explicitly allows it. Wall-adjacent
        // cars tick skipViewButtonCameraMove so the camera stays in its safe-side
        // position from the first zoom — UI + manual spin still work.
        if (_viewingCar != null
            && !_viewingCar.skipViewButtonCameraMove
            && CameraController.Instance != null)
        {
            CameraController.Instance.ZoomToTarget(_viewingCar.transform, _viewingCar.zoomDistance);
        }

        ShowSubPanel(_viewModePanel);
    }

    private void OnTestDriveClicked()
    {
        _isRotating         = false;
        _isManualRotateMode = false;
        if (_viewingCar != null) _viewingCar.ResetRotation();
        HideAll();
        GameManager.Instance.TransitionTo(AppState.Driving);
    }

    private void OnCloseShowroomClicked()
    {
        _isRotating         = false;
        _isManualRotateMode = false;

        // Snap the car back to its scene-placed rotation so the showroom
        // looks identical to its initial state for the next visitor.
        if (_viewingCar != null) _viewingCar.ResetRotation();

        HideAll();

        // Hand camera control back to the player. Only reset if the camera was
        // actually moved (skipCameraMove cars never left FreeRoam, so no reset needed).
        if (CameraController.Instance != null && CameraController.Instance.Mode != CameraMode.FreeRoam)
            CameraController.Instance.ResetToFreeRoam();

        _viewingCar = null;
    }

    // Copies the selected car's info strings into the Info panel TMP fields.
    // Called immediately on car select so the panel content is ready before
    // the user opens it.
    private void PopulateInfoPanel(InteractableCar car)
    {
        if (car == null) return;
        if (_infoCarNameText        != null) _infoCarNameText.text        = car.carName;
        if (_infoCarPriceText       != null) _infoCarPriceText.text       = car.carPrice;
        if (_infoCarDescriptionText != null) _infoCarDescriptionText.text = car.carDescription;
        if (_infoCarDisplayImage    != null) _infoCarDisplayImage.sprite  = car.carDisplayImage;
    }

    /// <summary>
    /// Called by SearchController when a search result is clicked. Sets the car
    /// as currently selected, populates the Info Panel content, opens the Info
    /// sub-panel, and snaps it to screen centre so it's always visible.
    /// No camera movement — the user used Search to look up info, not to drive over.
    /// </summary>
    public void ShowInfoForCar(InteractableCar car)
    {
        if (car == null) return;
        Debug.Log($"[ShowroomController] ShowInfoForCar → '{car.carName}'.");

        _viewingCar = car;
        PopulateInfoPanel(car);
        ShowSubPanel(_infoPanel);

        // Same screen-snap as HUDController uses on its overlays — guarantees the
        // panel lands in the camera view regardless of prefab-authored anchors.
        if (_infoPanel != null && _infoPanel.TryGetComponent(out RectTransform rt))
        {
            rt.anchorMin        = new Vector2(0.5f, 0.5f);
            rt.anchorMax        = new Vector2(0.5f, 0.5f);
            rt.pivot            = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
        }
    }

    // =========================================================================
    // Colour Palette Callbacks
    // =========================================================================

    private void ApplyColor(Color color)
    {
        if (_viewingCar == null || _viewingCar.carBodyRenderer == null)
        {
            Debug.LogWarning("[ShowroomController] No car selected or its InteractableCar " +
                             "has no carBodyRenderer assigned.");
            return;
        }

        _viewingCar.carBodyRenderer.material.color = color;
        Debug.Log($"[ShowroomController] Applied {color} to '{_viewingCar.carBodyRenderer.gameObject.name}'.");
    }

    private void OnCloseColorMenuClicked() => ShowSubPanel(_mainButtonsPanel);

    // Resets the currently-viewed car's body back to the colour it was authored with.
    // The original colour is cached on the InteractableCar component at Awake.
    private void OnResetColorClicked()
    {
        if (_viewingCar == null)
        {
            Debug.LogWarning("[ShowroomController] OnResetColorClicked: no car selected.");
            return;
        }

        _viewingCar.ResetColor();
        Debug.Log($"[ShowroomController] Reset '{_viewingCar.name}' body to original colour.");
    }

    // =========================================================================
    // View Mode Callbacks
    // =========================================================================

    private void OnCloseViewClicked()
    {
        // Back to main menu: stop manual drag, resume auto-spin showcase.
        _isManualRotateMode = false;
        _isRotating         = true;
        ShowSubPanel(_mainButtonsPanel);
    }

    // =========================================================================
    // Info Panel Callbacks
    // =========================================================================

    private void OnInfoClicked()      => ShowSubPanel(_infoPanel);
    private void OnCloseInfoClicked() => ShowSubPanel(_mainButtonsPanel);

    // =========================================================================
    // Interior View Callbacks  (public — wired via UI Button OnClick events)
    // =========================================================================

    public void OnViewInteriorClicked()
    {
        Debug.Log("[ShowroomController] Btn_ViewInterior clicked.");

        if (_viewingCar == null)
        {
            Debug.LogWarning("[ShowroomController] OnViewInteriorClicked: no car selected.");
            return;
        }
        if (_viewingCar.interiorCameraNode == null)
        {
            Debug.LogWarning($"[ShowroomController] '{_viewingCar.name}' has no interiorCameraNode assigned in its InteractableCar component.");
            return;
        }

        Debug.Log($"[ShowroomController] Moving to interior of '{_viewingCar.name}' at node '{_viewingCar.interiorCameraNode.name}'.");

        // Stop both rotation modes — the player is now sitting inside the car.
        _isRotating         = false;
        _isManualRotateMode = false;

        if (CameraController.Instance != null)
            CameraController.Instance.MoveToInterior(_viewingCar.interiorCameraNode);

        ShowSubPanel(_interiorPanel);
    }

    public void OnCloseInteriorClicked()
    {
        Debug.Log("[ShowroomController] Btn_CloseInterior clicked.");

        if (CameraController.Instance != null)
            CameraController.Instance.ReturnFromInterior();

        // Back to main menu — resume the auto-spin showcase.
        _isRotating         = true;
        _isManualRotateMode = false;
        ShowSubPanel(_mainButtonsPanel);
    }

    // =========================================================================
    // Door Animation
    // =========================================================================

    private void ToggleDoor(Transform door)
    {
        if (_animatingDoors.Contains(door)) return;

        if (!_doorBaseAngle.ContainsKey(door))
            _doorBaseAngle[door] = door.localEulerAngles.y;

        _doorIsOpen.TryGetValue(door, out bool isOpen);
        _doorIsOpen[door] = !isOpen;

        float targetY = _doorBaseAngle[door] + (isOpen ? 0f : DoorOpenAngle);
        StartCoroutine(AnimateDoor(door, targetY));
    }

    private IEnumerator AnimateDoor(Transform door, float targetAngleY)
    {
        _animatingDoors.Add(door);

        float fromY   = door.localEulerAngles.y;
        float elapsed = 0f;

        while (elapsed < DoorAnimTime)
        {
            elapsed += Time.deltaTime;
            float t  = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / DoorAnimTime));
            Vector3 e = door.localEulerAngles;
            e.y = Mathf.LerpAngle(fromY, targetAngleY, t);
            door.localEulerAngles = e;
            yield return null;
        }

        Vector3 final = door.localEulerAngles;
        final.y = targetAngleY;
        door.localEulerAngles = final;

        _animatingDoors.Remove(door);
    }

    // =========================================================================
    // Seat Entry (F Key)
    // =========================================================================

    private void TrySitInCar()
    {
        GameObject car = GameManager.Instance.GetActiveCar();
        if (car == null) return;

        Transform seat = car.transform.Find("Seat_Target");
        if (seat == null)
        {
            Debug.LogError("[ShowroomController] 'Seat_Target' child not found in ActiveCar.");
            return;
        }

        if (CameraController.Instance != null) CameraController.Instance.SitInCar(seat);
    }

    // =========================================================================
    // Public API  (called by GameManager.OnStateEnter)
    // =========================================================================

    public void Activate()
    {
        _isRotating         = false;
        _isManualRotateMode = false;
        _viewingCar         = null;
        HideAll();
        EnsureCarCollider();
        if (CameraController.Instance != null) CameraController.Instance.ResetToFreeRoam();
        Debug.Log("[ShowroomController] Activated.");
    }

    // Fits a BoxCollider on the car root if it has no colliders at all.
    // Needed because art assets are often delivered as pure mesh renderers.
    private void EnsureCarCollider()
    {
        GameObject car = GameManager.Instance != null ? GameManager.Instance.GetActiveCar() : null;
        if (car == null) return;

        // Already has at least one collider somewhere in the hierarchy — nothing to do.
        if (car.GetComponentInChildren<Collider>() != null) return;

        Renderer[] renderers = car.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            Debug.LogWarning("[ShowroomController] Car has no Renderers — cannot auto-fit collider.");
            return;
        }

        // Encapsulate all renderer bounds into one world-space AABB.
        Bounds worldBounds = renderers[0].bounds;
        foreach (Renderer r in renderers) worldBounds.Encapsulate(r.bounds);

        BoxCollider col    = car.AddComponent<BoxCollider>();
        col.center         = car.transform.InverseTransformPoint(worldBounds.center);
        // InverseTransformVector handles non-uniform scale correctly.
        col.size           = car.transform.InverseTransformVector(worldBounds.size);

        Debug.Log($"[ShowroomController] Auto-fitted BoxCollider — centre={col.center}, size={col.size}.");
    }

    // =========================================================================
    // Utilities
    // =========================================================================

    // Returns the child GameObject or logs an error if missing.
    private GameObject Require(Transform root, string name)
    {
        Transform t = DeepFind(root, name);
        if (t == null)
            Debug.LogError($"[ShowroomController] '{name}' not found under '{root.name}'. " +
                           "Check the Canvas prefab hierarchy.");
        return t != null ? t.gameObject : null;
    }

    // Recursive depth-first search that visits inactive children.
    private Transform DeepFind(Transform parent, string targetName)
    {
        foreach (Transform child in parent)
        {
            if (child.name == targetName) return child;
            Transform found = DeepFind(child, targetName);
            if (found != null) return found;
        }
        return null;
    }

}
