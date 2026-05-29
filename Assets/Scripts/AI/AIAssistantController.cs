using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Networking;
using TMPro;

/// <summary>
/// Manages the AI Assistant panel: start-screen → chat interface → Gemini API.
/// Attach to an empty GameObject named "AIAssistantController".
///
/// Expected AIPanel hierarchy:
///   AIPanel
///     Btn_StartAI          (Button)
///     Btn_CloseAI          (Button — owned by HUDController)
///     ChatGroup
///       InputField_Prompt  (TMP_InputField)
///       Btn_Send           (Button)
///       Text_Response      (TMP_Text)
///
/// NOTE: WebGL CORS — the Gemini endpoint must be reachable from the browser
/// domain you deploy to. If you hit CORS errors, route through a thin backend
/// proxy that adds the required Access-Control-Allow-Origin header.
/// </summary>
public class AIAssistantController : MonoBehaviour
{
    public static AIAssistantController Instance { get; private set; }

    // ── API Config ─────────────────────────────────────────────────────────────
    private const string GeminiApiKey  = "AIzaSyA1rUA8TTmiP6Dtlkc3-MQxNd7f8imKrI0";
    private const string GeminiEndpoint =
        "https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:generateContent?key="
        + GeminiApiKey;

    // Sent as system_instruction on every request — the model always follows these rules.
    private const string SystemPrompt =
        "You are the official AI Assistant and Virtual Receptionist for 'R & A Luxury Car' Showroom. " +
        "Act as a knowledgeable, polite, and professional representative of this specific dealership. Never break character. " +
        "BRANCH INFORMATION: We have exactly two official branches in Vietnam. " +
        "Ho Chi Minh Branch: ABC street, DEF Ward, Ho Chi Minh City. Tel: 09876523410. " +
        "Ha Noi Branch: ABCDFGH street, jklz Ward, Ha Noi. Tel: 09872354987. " +
        "INVENTORY: There are exactly 6 cars on display in this virtual showroom. You can only recommend based on these 6 cars :1963 alpine renault a110, 1971 gaz24 volga, honda integra dc2, 1981 skoda ferat, honda nsx-r na2 2, lexus is300 . For the full inventory, tell them to contact our branches. " +
        "EXPLAINING THE CARS: Provide a luxurious, enticing overview of the 6 cars on display as premium, high-performance vehicles. " +
        "PRICING: You may estimate real-world market prices for the displayed cars, but clarify that final dealership pricing may vary and they should contact our branches for an exact quote. " +
        "CRITICAL FORMATTING RULES: Always reply using exactly 5 bullet points or fewer. " +
        "Each bullet must be one short, clear sentence — no more than 20 words. " +
        "Start every bullet with the '•' character. " +
        "Never use markdown, headers, bold text, sub-bullets, or blank lines between bullets.";

    // ── UI References ──────────────────────────────────────────────────────────
    private GameObject     _btnStartAI;
    private GameObject     _chatGroup;
    private TMP_InputField _inputField;
    private Button         _btnSend;
    private TMP_Text       _textResponse;
    private ScrollRect     _scrollRect;

    // =========================================================================
    // Lifecycle
    // =========================================================================

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    private IEnumerator Start()
    {
        // Wait one frame so HUDController has instantiated and activated the canvas.
        yield return null;

        FindAndCacheUIElements();
        BindButtons();
        SetInitialState();
    }

    // =========================================================================
    // UI Discovery
    // =========================================================================

    private void FindAndCacheUIElements()
    {
        // DeepFind via canvas search — required because AIPanel starts hidden (inactive).
        // GameObject.Find() silently misses inactive objects; Transform iteration does not.
        foreach (Canvas canvas in FindObjectsOfType<Canvas>())
        {
            if (_btnStartAI == null)
            {
                Transform t = DeepFind(canvas.transform, "Btn_StartAI");
                if (t != null) _btnStartAI = t.gameObject;
            }

            if (_chatGroup == null)
            {
                Transform t = DeepFind(canvas.transform, "ChatGroup");
                if (t != null) _chatGroup = t.gameObject;
            }

            if (_inputField == null)
            {
                Transform t = DeepFind(canvas.transform, "InputField_Prompt");
                if (t != null) _inputField = t.GetComponent<TMP_InputField>();
            }

            if (_btnSend == null)
            {
                Transform t = DeepFind(canvas.transform, "Btn_Send");
                if (t != null) _btnSend = t.GetComponent<Button>();
            }

            if (_textResponse == null)
            {
                Transform t = DeepFind(canvas.transform, "Text_Response");
                if (t != null) _textResponse = t.GetComponent<TMP_Text>();
            }

            if (_scrollRect == null)
            {
                Transform t = DeepFind(canvas.transform, "ScrollView_Response");
                if (t != null) _scrollRect = t.GetComponent<ScrollRect>();
            }
        }

        Debug.Log("[AIAssistantController] Init summary:\n" +
                  $"  Btn_StartAI       → {Describe(_btnStartAI)}\n" +
                  $"  ChatGroup         → {Describe(_chatGroup)}\n" +
                  $"  InputField_Prompt → {(_inputField  != null ? "FOUND" : "NULL — missing TMP_InputField on InputField_Prompt")}\n" +
                  $"  Btn_Send          → {(_btnSend     != null ? "FOUND" : "NULL — missing Button on Btn_Send")}\n" +
                  $"  Text_Response     → {(_textResponse != null ? "FOUND" : "NULL — missing TMP_Text on Text_Response")}\n" +
                  $"  ScrollView_Response → {(_scrollRect != null ? "FOUND" : "NULL — scrolling disabled (optional)")}");

    }

    private void BindButtons()
    {
        if (_btnStartAI != null)
        {
            Button btn = _btnStartAI.GetComponent<Button>();
            if (btn != null)
            {
                btn.onClick.AddListener(OnStartAIClicked);
                Debug.Log("[AIAssistantController] Bound 'Btn_StartAI' ✓");
            }
            else
                Debug.LogError("[AIAssistantController] 'Btn_StartAI' has no Button component — add one in the Canvas prefab.");
        }
        else
            Debug.LogError("[AIAssistantController] 'Btn_StartAI' not found — verify the name is exact (case-sensitive).");

        if (_btnSend != null)
        {
            _btnSend.onClick.AddListener(OnSendClicked);
            Debug.Log("[AIAssistantController] Bound 'Btn_Send' ✓");
        }
        else
            Debug.LogError("[AIAssistantController] 'Btn_Send' not found — verify the name is exact (case-sensitive).");
    }

    private void SetInitialState()
    {
        if (_btnStartAI  != null) _btnStartAI.SetActive(true);
        if (_chatGroup   != null) _chatGroup.SetActive(false);
        if (_textResponse != null) _textResponse.text = string.Empty;
        if (_inputField  != null) _inputField.text   = string.Empty;
    }

    // =========================================================================
    // Button Callbacks
    // =========================================================================

    private void OnStartAIClicked()
    {
        Debug.Log("[AIAssistantController] Btn_StartAI clicked — revealing chat interface.");
        if (_btnStartAI != null) _btnStartAI.SetActive(false);
        if (_chatGroup  != null) _chatGroup.SetActive(true);
    }

    private void OnSendClicked()
    {
        Debug.Log("[AIAssistantController] Btn_Send clicked.");

        if (_inputField == null)
        {
            Debug.LogError("[AIAssistantController] InputField_Prompt is null.");
            return;
        }

        string prompt = _inputField.text.Trim();
        if (string.IsNullOrEmpty(prompt))
        {
            Debug.LogWarning("[AIAssistantController] Prompt is empty — nothing sent.");
            return;
        }

        StartCoroutine(SendToGemini(prompt));
    }

    // =========================================================================
    // Public API  (called by HUDController when the panel is closed/reopened)
    // =========================================================================

    /// <summary>Resets the panel to the start-screen so it's clean on reopen.</summary>
    public void ResetToStartScreen()
    {
        StopAllCoroutines();
        SetInitialState();
        if (_btnSend != null) _btnSend.interactable = true;
        Debug.Log("[AIAssistantController] Reset to start screen.");
    }

    // =========================================================================
    // Gemini API
    // =========================================================================

    private IEnumerator SendToGemini(string prompt)
    {
        // Lock UI while waiting.
        if (_btnSend      != null) _btnSend.interactable = false;
        if (_textResponse != null) _textResponse.text    = "Thinking...";

        // Build request JSON.
        GeminiRequest requestData = new GeminiRequest
        {
            system_instruction = new Content { parts = new List<Part> { new Part { text = SystemPrompt } } },
            contents           = new List<Content>
            {
                new Content { parts = new List<Part> { new Part { text = prompt } } }
            }
        };

        byte[] body = System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(requestData));

        UnityWebRequest www = new UnityWebRequest(GeminiEndpoint, "POST");
        www.uploadHandler   = new UploadHandlerRaw(body);
        www.downloadHandler = new DownloadHandlerBuffer();
        www.SetRequestHeader("Content-Type", "application/json");

        yield return www.SendWebRequest();

        // Capture result before disposing.
        string responseJson = www.downloadHandler.text;
        UnityWebRequest.Result result = www.result;
        long responseCode = www.responseCode;
        string error = www.error;
        www.Dispose();

        if (result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[AIAssistantController] Request failed ({responseCode}): {error}");
            if (_textResponse != null)
                _textResponse.text = $"Error {responseCode}: could not reach AI. Check the Console.";
        }
        else
        {
            string aiText = ParseGeminiResponse(responseJson);
            if (_textResponse != null) _textResponse.text = aiText;
            if (_inputField   != null) _inputField.text   = string.Empty;

            // Force layout rebuild so ContentSizeFitter resizes before we scroll.
            Canvas.ForceUpdateCanvases();
            if (_scrollRect != null) _scrollRect.verticalNormalizedPosition = 1f; // 1 = top

            Debug.Log($"[AIAssistantController] Response received: \"{aiText}\"");
        }

        if (_btnSend != null) _btnSend.interactable = true;
    }

    private string ParseGeminiResponse(string rawJson)
    {
        try
        {
            GeminiResponse response = JsonUtility.FromJson<GeminiResponse>(rawJson);

            List<Part> parts = response?.candidates?[0]?.content?.parts;
            if (parts != null && parts.Count > 0)
            {
                // Gemini 2.5 Flash returns thinking parts (thought == true) before the
                // actual answer. Skip them so we never display internal reasoning.
                foreach (Part part in parts)
                {
                    if (!part.thought && !string.IsNullOrEmpty(part.text))
                        return part.text;
                }
            }
        }
        catch (System.Exception ex)
        {
            Debug.LogError($"[AIAssistantController] JSON parse failed: {ex.Message}\nRaw JSON: {rawJson}");
        }

        return "Could not parse the AI response.";
    }

    // =========================================================================
    // JSON Serialization Classes  (JsonUtility requires [System.Serializable])
    // =========================================================================

    [System.Serializable]
    private class GeminiRequest
    {
        public Content       system_instruction;
        public List<Content> contents;
    }

    [System.Serializable]
    private class GeminiResponse
    {
        public List<Candidate> candidates;
    }

    [System.Serializable]
    private class Candidate
    {
        public Content content;
    }

    [System.Serializable]
    private class Content
    {
        public List<Part> parts;
    }

    [System.Serializable]
    private class Part
    {
        public string text;
        public bool   thought; // true for internal thinking steps — skipped during parsing
    }

    // =========================================================================
    // Utilities
    // =========================================================================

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

    private string Describe(GameObject go) =>
        go != null ? $"FOUND ({go.name})" : "NULL — element missing from Canvas prefab!";
}