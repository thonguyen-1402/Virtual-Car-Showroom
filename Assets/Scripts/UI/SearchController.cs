using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Owns the Search panel. Shows ONE car's image at a time:
///   • At startup → a random car (the "opening up" state).
///   • As the user types into SearchInput → the first car whose name matches
///     replaces the displayed image.
///   • Clicking the displayed image (Button on the same GameObject) closes
///     SearchPanel and opens that car's Info Panel via ShowroomController
///     (snapped to screen).
///
/// Expected Canvas hierarchy (names matched by DeepFind at runtime):
///   SearchPanel
///     SearchInput          — TMP_InputField the user types into
///     Image_SearchResult   — UI Image; its .sprite gets swapped on each keystroke.
///                            Put a Button on this same GameObject for click→Info.
///     Text_SearchResult    — TextMeshProUGUI showing the matched car's name (optional)
/// </summary>
public class SearchController : MonoBehaviour
{
    public static SearchController Instance { get; private set; }

    // ── Runtime-discovered (canvas is instantiated) ───────────────────────────
    private GameObject      _searchPanel;
    private TMP_InputField  _searchInput;
    private Image           _resultImage;
    private TextMeshProUGUI _resultText;
    private Button          _resultButton;

    // ── State ─────────────────────────────────────────────────────────────────
    private readonly List<InteractableCar> _allCars = new();
    private InteractableCar _currentMatch;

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
        yield return null; // Wait one frame for UIManager to instantiate MainCanvas.

        FindCanvasElements();
        CollectAllCars();
        BindInput();
        BindResultButton();
        ShowRandomCar();   // "opening up" state

        Debug.Log("[SearchController] Init done — " +
                  $"cars:{_allCars.Count}, " +
                  $"SearchPanel:{(_searchPanel  != null ? "OK" : "MISSING")}, " +
                  $"SearchInput:{(_searchInput  != null ? "OK" : "MISSING")}, " +
                  $"Image_SearchResult:{(_resultImage != null ? "OK" : "MISSING")}, " +
                  $"Text_SearchResult:{(_resultText  != null ? "OK" : "(none)")}, " +
                  $"Button on image:{(_resultButton  != null ? "OK" : "(none)")}");
    }

    // =========================================================================
    // Canvas / Data Discovery
    // =========================================================================

    private void FindCanvasElements()
    {
        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include))
        {
            if (_searchPanel == null)
            {
                Transform t = DeepFind(canvas.transform, "SearchPanel");
                if (t != null) _searchPanel = t.gameObject;
            }
            if (_searchInput == null)
            {
                Transform t = DeepFind(canvas.transform, "SearchInput");
                if (t != null) t.TryGetComponent(out _searchInput);
            }
        }

        if (_searchPanel == null) return;

        Transform imgT = DeepFind(_searchPanel.transform, "Image_SearchResult");
        if (imgT != null)
        {
            imgT.TryGetComponent(out _resultImage);
            // A Button on the same GameObject as the Image makes the result clickable.
            imgT.TryGetComponent(out _resultButton);
        }

        Transform txtT = DeepFind(_searchPanel.transform, "Text_SearchResult");
        if (txtT != null) txtT.TryGetComponent(out _resultText);
    }

    private void CollectAllCars()
    {
        InteractableCar[] cars = FindObjectsByType<InteractableCar>(FindObjectsSortMode.None);
        _allCars.AddRange(cars);
    }

    private void BindInput()
    {
        if (_searchInput != null)
            _searchInput.onValueChanged.AddListener(OnSearchTextChanged);
    }

    private void BindResultButton()
    {
        if (_resultButton == null) return;
        _resultButton.onClick.RemoveAllListeners();
        _resultButton.onClick.AddListener(OnResultClicked);
    }

    // =========================================================================
    // Search + Display
    // =========================================================================

    private void OnSearchTextChanged(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            // Cleared input → fall back to a random car (refreshed each time).
            ShowRandomCar();
            return;
        }

        string lower = text.ToLowerInvariant();
        InteractableCar match = null;
        foreach (InteractableCar car in _allCars)
        {
            if (car == null || string.IsNullOrEmpty(car.carName)) continue;
            if (car.carName.ToLowerInvariant().Contains(lower))
            {
                match = car;
                break;
            }
        }

        UpdateDisplay(match);
    }

    private void UpdateDisplay(InteractableCar car)
    {
        _currentMatch = car;

        if (_resultImage != null)
            _resultImage.sprite = car != null ? car.carDisplayImage : null;

        if (_resultText != null)
            _resultText.text = car != null ? car.carName : "No match";
    }

    private void ShowRandomCar()
    {
        if (_allCars.Count == 0) return;
        int idx = Random.Range(0, _allCars.Count);
        UpdateDisplay(_allCars[idx]);
    }

    // =========================================================================
    // Click Handoff
    // =========================================================================

    private void OnResultClicked()
    {
        if (_currentMatch == null)
        {
            Debug.Log("[SearchController] Image clicked but no current match.");
            return;
        }
        Debug.Log($"[SearchController] Image clicked → '{_currentMatch.carName}'.");

        if (_searchPanel != null) _searchPanel.SetActive(false);

        if (ShowroomController.Instance != null)
            ShowroomController.Instance.ShowInfoForCar(_currentMatch);
        else
            Debug.LogError("[SearchController] ShowroomController.Instance is null — cannot show Info Panel.");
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
}
