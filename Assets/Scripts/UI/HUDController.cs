using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Manages a toggleable HUD popup and its three mutually-exclusive overlay
/// panels (Search, AI Assistant, Credits).
///
/// Always-visible: Btn_ToggleHUD (lives outside Panel_HUDController so it
/// stays clickable when the panel is hidden).
///
/// Expected Canvas hierarchy (all under MainCanvas):
///   Btn_ToggleHUD          — toggles Panel_HUDController on/off
///   Panel_HUDController    — contains Btn_AskAI, Btn_Search, Btn_Credit (hidden by default)
///   SearchPanel            — Btn_CloseSearch lives inside
///   AIPanel                — Btn_CloseAI lives inside
///   CreditPanel            — Btn_CloseCredit lives inside
/// </summary>
public class HUDController : MonoBehaviour
{
    public static HUDController Instance { get; private set; }

    private GameObject _hudPanel;        // Panel_HUDController — the popup with the 3 buttons
    private GameObject _toggleButton;    // Btn_ToggleHUD — always-visible entry point
    private GameObject _searchPanel;
    private GameObject _aiPanel;
    private GameObject _creditPanel;

    // =========================================================================
    // Lifecycle
    // =========================================================================

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private IEnumerator Start()
    {
        yield return null; // Wait one frame for UIManager to instantiate MainCanvas.

        FindPanels();
        BindAllButtons();
        LogInitSummary();
    }

    // =========================================================================
    // Panel Discovery
    // =========================================================================

    private void FindPanels()
    {
        _hudPanel     = FindInCanvas("Panel_HUDController");
        _toggleButton = FindInCanvas("Btn_ToggleHUD");
        _searchPanel  = FindInCanvas("SearchPanel");
        _aiPanel      = FindInCanvas("AIPanel");
        _creditPanel  = FindInCanvas("CreditPanel");

        // Toggle button visible at start; panel and overlays hidden.
        if (_toggleButton != null) _toggleButton.SetActive(true);
        if (_hudPanel     != null) _hudPanel.SetActive(false);
        if (_searchPanel  != null) _searchPanel.SetActive(false);
        if (_aiPanel      != null) _aiPanel.SetActive(false);
        if (_creditPanel  != null) _creditPanel.SetActive(false);

        // Snap left-side fixed positions for the 1920×1080 layout.
        SnapToggleHUDToLeftMiddle();
        SnapSliderToLeftLower();
    }

    /// <summary>Anchors Btn_ToggleHUD to the left-middle of the canvas at a
    /// fixed offset. Btn_OpenOrder mirrors this anchor via OrderManager, so
    /// it automatically lands just below.</summary>
    private void SnapToggleHUDToLeftMiddle()
    {
        if (_toggleButton == null) return;
        if (!_toggleButton.TryGetComponent(out RectTransform rt)) return;

        rt.anchorMin        = new Vector2(0f, 0.5f);
        rt.anchorMax        = new Vector2(0f, 0.5f);
        rt.pivot            = new Vector2(0f, 0.5f);
        rt.anchoredPosition = new Vector2(ToggleLeftMargin, 0f);

        Debug.Log($"[HUDController] Snapped Btn_ToggleHUD to left-middle at {rt.anchoredPosition}.");
    }

    /// <summary>Snaps the first top-level Slider (direct child of any Canvas)
    /// to the lower-left of the screen. Nested sliders inside other panels
    /// (OrderPanel etc.) are intentionally NOT touched.</summary>
    private void SnapSliderToLeftLower()
    {
        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include))
        {
            foreach (Transform child in canvas.transform)
            {
                if (!child.TryGetComponent(out Slider slider)) continue;
                if (!slider.TryGetComponent(out RectTransform rt)) continue;

                rt.anchorMin        = new Vector2(0f, 0f);
                rt.anchorMax        = new Vector2(0f, 0f);
                rt.pivot            = new Vector2(0f, 0f);
                rt.anchoredPosition = new Vector2(SliderLeftMargin, SliderBottomMargin);

                Debug.Log($"[HUDController] Snapped Slider '{slider.name}' to left-lower at {rt.anchoredPosition}.");
                return;
            }
        }
        Debug.LogWarning("[HUDController] No top-level Slider found under any Canvas — nothing to snap.");
    }

    // Pixel offsets for the 1920×1080 layout. Tweak these to nudge the elements.
    private const float ToggleLeftMargin   = 60f;   // px from the left edge
    private const float SliderLeftMargin   = 60f;   // px from the left edge
    private const float SliderBottomMargin = 100f;  // px from the bottom edge

    private void LogInitSummary()
    {
        Debug.Log("[HUDController] Init summary:\n" +
                  $"  Panel_HUDController → {Describe(_hudPanel)}\n" +
                  $"  Btn_ToggleHUD       → {Describe(_toggleButton)}\n" +
                  $"  SearchPanel         → {Describe(_searchPanel)}\n" +
                  $"  AIPanel             → {Describe(_aiPanel)}\n" +
                  $"  CreditPanel         → {Describe(_creditPanel)}");
    }

    private string Describe(GameObject go) =>
        go != null ? $"FOUND ({go.name})" : "NULL — element missing from Canvas prefab!";

    // =========================================================================
    // Button Binding
    // =========================================================================

    private void BindAllButtons()
    {
        // Always-visible toggle (outside the panel)
        BindBtn("Btn_ToggleHUD",   OnToggleHUDClicked);

        // Inside Panel_HUDController — each option both runs its action AND hides the popup
        BindBtn("Btn_AskAI",       OnAIAssistClicked);
        BindBtn("Btn_Search",      OnSearchClicked);
        BindBtn("Btn_Credit",      OnCreditClicked);

        // Overlay close buttons
        BindBtn("Btn_CloseSearch", OnCloseSearchClicked);
        BindBtn("Btn_CloseAI",     OnCloseAIClicked);
        BindBtn("Btn_CloseCredit", OnCloseCreditClicked);
    }

    private void BindBtn(string btnName, UnityEngine.Events.UnityAction callback)
    {
        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include))
        {
            Transform t = DeepFind(canvas.transform, btnName);
            if (t == null) continue;

            if (!t.TryGetComponent(out Button btn))
            {
                Debug.LogError($"[HUDController] '{btnName}' found but has no Button component.");
                return;
            }

            btn.onClick.AddListener(callback);
            Debug.Log($"[HUDController] Bound '{btnName}' ✓");
            return;
        }

        Debug.LogError($"[HUDController] '{btnName}' not found in any Canvas. " +
                       "Check the name is exact (case-sensitive) and it exists in MainCanvas.");
    }

    // =========================================================================
    // Toggle
    // =========================================================================

    private void OnToggleHUDClicked()
    {
        if (_hudPanel == null)
        {
            Debug.LogError("[HUDController] Panel_HUDController is null — cannot toggle.");
            return;
        }

        bool willShow = !_hudPanel.activeSelf;
        _hudPanel.SetActive(willShow);
        Debug.Log($"[HUDController] Toggled Panel_HUDController → {(willShow ? "SHOWN" : "HIDDEN")}.");
    }

    // =========================================================================
    // Option Button Callbacks — each runs its action AND hides the HUD popup
    // =========================================================================

    private void OnSearchClicked()
    {
        Debug.Log("[HUDController] Btn_Search clicked.");
        if (_searchPanel == null) { Debug.LogError("[HUDController] _searchPanel is null — add 'SearchPanel' to the Canvas."); return; }
        SetOverlay(_searchPanel);
        HidePopup();
    }

    private void OnAIAssistClicked()
    {
        Debug.Log("[HUDController] Btn_AskAI clicked.");
        if (_aiPanel == null) { Debug.LogError("[HUDController] _aiPanel is null — add 'AIPanel' to the Canvas."); return; }
        SetOverlay(_aiPanel);
        HidePopup();
    }

    private void OnCreditClicked()
    {
        Debug.Log("[HUDController] Btn_Credit clicked.");
        if (_creditPanel == null) { Debug.LogError("[HUDController] _creditPanel is null — add 'CreditPanel' to the Canvas."); return; }
        SetOverlay(_creditPanel);
        HidePopup();
    }

    // Hides Panel_HUDController. Used right after an option is chosen so the
    // popup disappears the moment the user makes a selection.
    private void HidePopup()
    {
        if (_hudPanel != null) _hudPanel.SetActive(false);
    }

    // =========================================================================
    // Overlay Close Callbacks
    // =========================================================================

    private void OnCloseSearchClicked()
    {
        Debug.Log("[HUDController] Btn_CloseSearch clicked.");
        SetOverlay(null);
    }

    private void OnCloseAIClicked()
    {
        Debug.Log("[HUDController] Btn_CloseAI clicked.");
        if (AIAssistantController.Instance != null) AIAssistantController.Instance.ResetToStartScreen();
        SetOverlay(null);
    }

    private void OnCloseCreditClicked()
    {
        Debug.Log("[HUDController] Btn_CloseCredit clicked.");
        SetOverlay(null);
    }

    // =========================================================================
    // Overlay Management
    // =========================================================================

    private void SetOverlay(GameObject target)
    {
        if (_searchPanel != null) _searchPanel.SetActive(_searchPanel == target);
        if (_aiPanel     != null) _aiPanel.SetActive(_aiPanel         == target);
        if (_creditPanel != null) _creditPanel.SetActive(_creditPanel == target);

        // Snap the newly-shown panel to screen-centre so prefab-authored anchors
        // can't park it off-screen.
        if (target != null) CenterPanelOnScreen(target);

        Debug.Log(target != null
            ? $"[HUDController] Overlay → '{target.name}' shown (centred on screen)."
            : "[HUDController] All overlays hidden.");
    }

    private void CenterPanelOnScreen(GameObject panel)
    {
        if (!panel.TryGetComponent(out RectTransform rt)) return;

        rt.anchorMin        = new Vector2(0.5f, 0.5f);
        rt.anchorMax        = new Vector2(0.5f, 0.5f);
        rt.pivot            = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
    }

    // =========================================================================
    // Public API  (called by DrivingController on driving entry/exit)
    // =========================================================================

    /// <summary>
    /// Restores the always-visible toggle button so the player can re-open the
    /// HUD. The popup itself stays hidden — it's toggle-controlled now.
    /// </summary>
    public void ShowHUD()
    {
        if (_toggleButton != null) _toggleButton.SetActive(true);
    }

    /// <summary>
    /// Hides EVERYTHING HUD-related (toggle button, popup, all overlays) so
    /// nothing intrudes during driving.
    /// </summary>
    public void HideHUD()
    {
        SetOverlay(null);
        if (_hudPanel     != null) _hudPanel.SetActive(false);
        if (_toggleButton != null) _toggleButton.SetActive(false);
    }

    // =========================================================================
    // Utilities
    // =========================================================================

    private GameObject FindInCanvas(string goName)
    {
        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include))
        {
            Transform t = DeepFind(canvas.transform, goName);
            if (t != null) return t.gameObject;
        }
        return null;
    }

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
