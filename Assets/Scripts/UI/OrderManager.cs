using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Networking;
using TMPro;

/// <summary>
/// Booking form manager. Same runtime-discovery pattern as HUDController and
/// ShowroomController: the MainCanvas is instantiated by UIManager at runtime,
/// so every UI reference is looked up by name (DeepFind / BindBtn) rather than
/// dragged into Inspector slots.
///
/// The only Inspector field is the Google Apps Script URL.
///
/// Expected Canvas hierarchy (names matched exactly, case-sensitive):
///   Btn_OpenOrder         — opens the form (lives outside OrderPanel — always visible)
///   OrderPanel            — the form container (starts hidden)
///     Input_Name          — TMP_InputField
///     Input_Address       — TMP_InputField
///     Input_Phone         — TMP_InputField
///     Input_Email         — TMP_InputField
///     Input_Product       — TMP_InputField
///     Input_BookingDate   — TMP_InputField
///     Btn_Confirm         — submits the form
///     Btn_CloseOrder      — closes the form (optional)
///     Text_Status         — TextMeshProUGUI feedback line
/// </summary>
public class OrderManager : MonoBehaviour
{
    public static OrderManager Instance { get; private set; }

    // ── The ONLY Inspector slot — everything else is runtime-discovered ───────
    [Header("Web App URL")]
    [Tooltip("Paste the URL from your Google Apps Script 'Deploy → Web App' here.")]
    public string googleAppsScriptUrl = "PASTE_YOUR_WEB_APP_URL_HERE";

    [Header("Testing")]
    [Tooltip("Email used by the 'Send Test Email' context menu. Change to a real " +
             "inbox you control — 'test@example.com' is a black hole and no mail will arrive.")]
    public string testRecipientEmail = "your.real.email@gmail.com";

    // ── Runtime-discovered UI ─────────────────────────────────────────────────
    private GameObject     _orderPanel;
    private TMP_InputField _inputName;
    private TMP_InputField _inputAddress;
    private TMP_InputField _inputPhone;
    private TMP_InputField _inputEmail;
    private TMP_InputField _inputProduct;
    private TMP_InputField _inputBookingDate;
    private Button         _btnConfirm;
    private Button         _btnClose;
    private TextMeshProUGUI _textStatus;

    // =========================================================================
    // JSON payload  (JsonUtility requires [System.Serializable] — field names
    // must match exactly what the Apps Script reads from the body)
    // =========================================================================

    [System.Serializable]
    private class OrderPayload
    {
        public string name;
        public string address;
        public string phone;
        public string email;
        public string product;
        public string bookingDate;
    }

    // =========================================================================
    // Lifecycle
    // =========================================================================

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    /// <summary>Waits one frame for UIManager to instantiate MainCanvas, then
    /// discovers every UI element by name and wires up the buttons.</summary>
    private IEnumerator Start()
    {
        yield return null;

        FindUI();
        BindButtons();

        // Force hidden state — only Btn_OpenOrder may reveal it during play.
        if (_orderPanel != null) _orderPanel.SetActive(false);
        if (_textStatus != null) _textStatus.text = string.Empty;

        Debug.Log("[OrderManager] Init done — " +
                  $"OrderPanel:{(_orderPanel        != null ? "OK" : "MISSING")}, " +
                  $"Name:{(_inputName               != null ? "OK" : "MISSING")}, " +
                  $"Address:{(_inputAddress        != null ? "OK" : "MISSING")}, " +
                  $"Phone:{(_inputPhone            != null ? "OK" : "MISSING")}, " +
                  $"Email:{(_inputEmail            != null ? "OK" : "MISSING")}, " +
                  $"Product:{(_inputProduct        != null ? "OK" : "MISSING")}, " +
                  $"BookingDate:{(_inputBookingDate != null ? "OK" : "MISSING")}, " +
                  $"Confirm:{(_btnConfirm          != null ? "OK" : "MISSING")}, " +
                  $"Status:{(_textStatus           != null ? "OK" : "(none)")}");
    }

    // =========================================================================
    // UI Discovery
    // =========================================================================

    /// <summary>Searches every Canvas (including inactive children) for the
    /// GameObjects listed in the class summary and caches their components.</summary>
    private void FindUI()
    {
        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include))
        {
            if (_orderPanel == null)
            {
                Transform t = DeepFind(canvas.transform, "OrderPanel");
                if (t != null) _orderPanel = t.gameObject;
            }
        }

        if (_orderPanel == null) return;

        _inputName        = FindInput(_orderPanel.transform, "Input_Name");
        _inputAddress     = FindInput(_orderPanel.transform, "Input_Address");
        _inputPhone       = FindInput(_orderPanel.transform, "Input_Phone");
        _inputEmail       = FindInput(_orderPanel.transform, "Input_Email");
        _inputProduct     = FindInput(_orderPanel.transform, "Input_Product");
        _inputBookingDate = FindInput(_orderPanel.transform, "Input_BookingDate");

        Transform confirmT = DeepFind(_orderPanel.transform, "Btn_Confirm");
        if (confirmT != null) confirmT.TryGetComponent(out _btnConfirm);

        Transform closeT = DeepFind(_orderPanel.transform, "Btn_CloseOrder");
        if (closeT != null) closeT.TryGetComponent(out _btnClose);

        Transform statusT = DeepFind(_orderPanel.transform, "Text_Status");
        if (statusT != null) statusT.TryGetComponent(out _textStatus);
    }

    /// <summary>Guarantees the button can receive clicks by checking for any
    /// raycast-target Graphic in its hierarchy. If none exists, adds an
    /// invisible Image with raycastTarget enabled. This catches the common
    /// case where someone creates a Button with just a non-raycastable text
    /// label, leaving nothing for the GraphicRaycaster to hit.</summary>
    private void EnsureRaycastable(Button btn)
    {
        if (btn == null) return;

        Graphic[] graphics = btn.GetComponentsInChildren<Graphic>(true);
        foreach (Graphic g in graphics)
        {
            if (g.raycastTarget) return; // already clickable — nothing to do
        }

        Image img = btn.gameObject.AddComponent<Image>();
        img.color = new Color(1f, 1f, 1f, 0f); // fully transparent
        img.raycastTarget = true;
        Debug.LogWarning($"[OrderManager] '{btn.name}' had no raycastable Graphic in its hierarchy — " +
                         "added a transparent Image so it can be clicked. " +
                         "For proper visuals, give the button its own Image component in the prefab.");
    }

    private TMP_InputField FindInput(Transform root, string goName)
    {
        Transform t = DeepFind(root, goName);
        if (t == null) return null;
        t.TryGetComponent(out TMP_InputField field);
        return field;
    }

    // =========================================================================
    // Button Binding
    // =========================================================================

    /// <summary>Wires Btn_OpenOrder (outside the panel), Btn_Confirm and
    /// Btn_CloseOrder (inside the panel). Each button is also passed through
    /// EnsureRaycastable so missing Image components don't make them unclickable.</summary>
    private void BindButtons()
    {
        // Btn_OpenOrder lives outside OrderPanel — find it, snap it under
        // Btn_ToggleHUD, then bind its click.
        FindAndSetupOpenButton();

        if (_btnConfirm != null)
        {
            EnsureRaycastable(_btnConfirm);
            _btnConfirm.onClick.AddListener(OnConfirmClicked);
            Debug.Log("[OrderManager] Bound 'Btn_Confirm' ✓");
        }
        else
        {
            Debug.LogError("[OrderManager] 'Btn_Confirm' not found inside OrderPanel.");
        }

        if (_btnClose != null)
        {
            EnsureRaycastable(_btnClose);
            _btnClose.onClick.AddListener(CloseOrderPanel);
            Debug.Log("[OrderManager] Bound 'Btn_CloseOrder' ✓");
        }
        else
        {
            Debug.LogWarning("[OrderManager] 'Btn_CloseOrder' not found inside OrderPanel (optional).");
        }
    }

    /// <summary>Locates Btn_OpenOrder and Btn_ToggleHUD in the canvas, mirrors
    /// ToggleHUD's anchor/pivot onto OpenOrder, then offsets straight down so
    /// OpenOrder sits just below ToggleHUD wherever ToggleHUD lives. Falls back
    /// to a hardcoded left-side position if ToggleHUD can't be found.</summary>
    private void FindAndSetupOpenButton()
    {
        Transform openT   = null;
        Transform toggleT = null;
        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include))
        {
            if (openT   == null) openT   = DeepFind(canvas.transform, "Btn_OpenOrder");
            if (toggleT == null) toggleT = DeepFind(canvas.transform, "Btn_ToggleHUD");
            if (openT != null && toggleT != null) break;
        }

        if (openT == null)
        {
            Debug.LogError("[OrderManager] 'Btn_OpenOrder' not found in any Canvas.");
            return;
        }

        if (openT.TryGetComponent(out RectTransform openRT))
        {
            if (toggleT != null && toggleT.TryGetComponent(out RectTransform toggleRT))
            {
                // Mirror ToggleHUD's anchor and pivot so OpenOrder aligns the same way.
                openRT.anchorMin = toggleRT.anchorMin;
                openRT.anchorMax = toggleRT.anchorMax;
                openRT.pivot     = toggleRT.pivot;

                // Place OpenOrder directly below ToggleHUD: same X, Y offset by
                // (ToggleHUD's height + small gap) so they don't overlap.
                float verticalGap = toggleRT.rect.height + OpenButtonGapBelowToggle;
                openRT.anchoredPosition = toggleRT.anchoredPosition + new Vector2(0f, -verticalGap);

                Debug.Log($"[OrderManager] Snapped Btn_OpenOrder below Btn_ToggleHUD at {openRT.anchoredPosition}.");
            }
            else
            {
                // Fallback: anchor to the left-middle of the canvas if ToggleHUD is missing.
                openRT.anchorMin        = new Vector2(0f, 0.5f);
                openRT.anchorMax        = new Vector2(0f, 0.5f);
                openRT.pivot            = new Vector2(0f, 0.5f);
                openRT.anchoredPosition = new Vector2(60f, -100f);
                Debug.LogWarning("[OrderManager] Btn_ToggleHUD not found — used left-side fallback position.");
            }
        }

        if (!openT.TryGetComponent(out Button btn))
        {
            Debug.LogError("[OrderManager] 'Btn_OpenOrder' found but has no Button component.");
            return;
        }

        EnsureRaycastable(btn);
        btn.onClick.AddListener(OpenOrderPanel);
        Debug.Log("[OrderManager] Bound 'Btn_OpenOrder' ✓.");
    }

    // Vertical spacing between Btn_ToggleHUD and Btn_OpenOrder. Increase for
    // more breathing room, decrease to bring them closer together.
    private const float OpenButtonGapBelowToggle = 20f;

    /// <summary>Finds a Button anywhere in any Canvas by name and attaches the callback.</summary>
    private void BindBtn(string btnName, UnityEngine.Events.UnityAction callback)
    {
        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include))
        {
            Transform t = DeepFind(canvas.transform, btnName);
            if (t == null) continue;

            if (!t.TryGetComponent(out Button btn))
            {
                Debug.LogError($"[OrderManager] '{btnName}' found but has no Button component.");
                return;
            }

            btn.onClick.AddListener(callback);
            Debug.Log($"[OrderManager] Bound '{btnName}' ✓");
            return;
        }
        Debug.LogError($"[OrderManager] Button '{btnName}' not found in any Canvas.");
    }

    // =========================================================================
    // Public API
    // =========================================================================

    /// <summary>Explicitly shows the order form. Wired automatically to
    /// Btn_OpenOrder.onClick by BindButtons.</summary>
    public void OpenOrderPanel()
    {
        Debug.Log("[OrderManager] Btn_OpenOrder clicked — opening order panel.");
        if (_orderPanel == null)
        {
            Debug.LogError("[OrderManager] _orderPanel is null — 'OrderPanel' was not found in the Canvas.");
            return;
        }
        _orderPanel.SetActive(true);
        if (_textStatus != null) _textStatus.text = string.Empty;
    }

    /// <summary>Hides the order form. Available for any close button you want to add.</summary>
    public void CloseOrderPanel()
    {
        if (_orderPanel != null) _orderPanel.SetActive(false);
        Debug.Log("[OrderManager] OrderPanel hidden.");
    }

    // =========================================================================
    // Confirm Flow
    // =========================================================================

    /// <summary>Validates Name + Phone, builds the JSON payload, kicks off the POST.</summary>
    private void OnConfirmClicked()
    {
        Debug.Log("[OrderManager] Btn_Confirm clicked — validating inputs.");

        if (IsEmpty(_inputName))
        {
            Debug.LogWarning("[OrderManager] Validation failed: Name is empty.");
            SetStatus("Please enter your name.", isError: true);
            return;
        }
        if (IsEmpty(_inputPhone))
        {
            Debug.LogWarning("[OrderManager] Validation failed: Phone is empty.");
            SetStatus("Please enter your phone number.", isError: true);
            return;
        }
        if (IsEmpty(_inputEmail))
        {
            Debug.LogWarning("[OrderManager] Validation failed: Email is empty.");
            SetStatus("Please enter your email address.", isError: true);
            return;
        }

        OrderPayload payload = new OrderPayload
        {
            name        = _inputName.text.Trim(),
            address     = _inputAddress     != null ? _inputAddress.text.Trim()     : string.Empty,
            phone       = _inputPhone.text.Trim(),
            email       = _inputEmail.text.Trim(),
            product     = _inputProduct     != null ? _inputProduct.text.Trim()     : string.Empty,
            bookingDate = _inputBookingDate != null ? _inputBookingDate.text.Trim() : string.Empty,
        };

        Debug.Log($"[OrderManager] Validation passed. Payload → name='{payload.name}', " +
                  $"phone='{payload.phone}', email='{payload.email}', address='{payload.address}', " +
                  $"product='{payload.product}', bookingDate='{payload.bookingDate}'.");

        StartCoroutine(SendOrderCoroutine(payload));
    }

    // =========================================================================
    // Web Request
    // =========================================================================

    // =========================================================================
    // Editor Testing — right-click the OrderManager component in the Inspector
    // to trigger these without going through the UI.
    // =========================================================================

    /// <summary>Sends a hardcoded test payload to the configured Apps Script
    /// URL. Press Play, then right-click the OrderManager component in the
    /// Inspector → 'Send Test Email' to verify the round-trip works before
    /// building or wiring up the UI.</summary>
    [ContextMenu("Send Test Email")]
    private void SendTestEmail()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("[OrderManager] Enter Play mode first — coroutines need a running scene.");
            return;
        }

        OrderPayload testPayload = new OrderPayload
        {
            name        = "TEST — John Doe",
            address     = "123 Test Street, Demo City",
            phone       = "+84 000 000 000",
            email       = testRecipientEmail,
            product     = "Alpine A110",
            bookingDate = System.DateTime.Now.ToString("yyyy-MM-dd"),
        };

        Debug.Log("[OrderManager] Sending TEST email with hardcoded payload …");
        StartCoroutine(SendOrderCoroutine(testPayload));
    }

    /// <summary>Logs the current Apps Script URL and what the JSON body for the
    /// test payload would look like, WITHOUT actually sending. Useful for
    /// double-checking the URL was pasted correctly.</summary>
    [ContextMenu("Preview Test JSON (no send)")]
    private void PreviewTestJson()
    {
        OrderPayload testPayload = new OrderPayload
        {
            name        = "TEST — John Doe",
            address     = "123 Test Street, Demo City",
            phone       = "+84 000 000 000",
            email       = testRecipientEmail,
            product     = "Alpine A110",
            bookingDate = System.DateTime.Now.ToString("yyyy-MM-dd"),
        };
        Debug.Log($"[OrderManager] Would POST → {googleAppsScriptUrl}");
        Debug.Log($"[OrderManager] JSON body: {JsonUtility.ToJson(testPayload)}");
    }

    private IEnumerator SendOrderCoroutine(OrderPayload payload)
    {
        SetStatus("Sending...", isError: false);
        if (_btnConfirm != null) _btnConfirm.interactable = false;

        string json = JsonUtility.ToJson(payload);
        byte[] body = System.Text.Encoding.UTF8.GetBytes(json);

        Debug.Log($"[OrderManager] POST → {googleAppsScriptUrl}");
        Debug.Log($"[OrderManager] JSON body ({body.Length} bytes): {json}");

        using UnityWebRequest req = new UnityWebRequest(googleAppsScriptUrl, UnityWebRequest.kHttpVerbPOST);
        req.uploadHandler   = new UploadHandlerRaw(body);
        req.downloadHandler = new DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");

        yield return req.SendWebRequest();

        if (req.result == UnityWebRequest.Result.Success)
        {
            Debug.Log($"[OrderManager] ✅ Email sent successfully. " +
                      $"HTTP {req.responseCode}. Server response: {req.downloadHandler.text}");
            SetStatus("Success! Your booking has been confirmed.", isError: false);
            ClearInputs();
        }
        else
        {
            Debug.LogError($"[OrderManager] ❌ Email send FAILED. " +
                           $"Result={req.result}, HTTP {req.responseCode}, error='{req.error}'. " +
                           $"Server response: {req.downloadHandler.text}");
            SetStatus($"Failed to send: {req.error}", isError: true);
        }

        if (_btnConfirm != null) _btnConfirm.interactable = true;
    }

    // =========================================================================
    // Helpers
    // =========================================================================

    private bool IsEmpty(TMP_InputField f) =>
        f == null || string.IsNullOrWhiteSpace(f.text);

    private void SetStatus(string message, bool isError)
    {
        if (_textStatus == null) return;
        _textStatus.text  = message;
        _textStatus.color = isError ? Color.red : Color.white;
    }

    private void ClearInputs()
    {
        if (_inputName        != null) _inputName.text        = string.Empty;
        if (_inputAddress     != null) _inputAddress.text     = string.Empty;
        if (_inputPhone       != null) _inputPhone.text       = string.Empty;
        if (_inputEmail       != null) _inputEmail.text       = string.Empty;
        if (_inputProduct     != null) _inputProduct.text     = string.Empty;
        if (_inputBookingDate != null) _inputBookingDate.text = string.Empty;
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
