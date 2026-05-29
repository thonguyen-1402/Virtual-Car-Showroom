using UnityEngine;

/// <summary>
/// Singleton UI orchestrator. Attach to an empty GameObject named "UIManager".
/// Loads MainCanvas from Resources, caches panel references via transform.Find(),
/// and reacts to GameManager state changes through an event subscription.
/// </summary>
public class UIManager : MonoBehaviour
{
    public static UIManager Instance { get; private set; }

    private GameObject _canvasRoot;
    private GameObject _showroomPanel;
    private GameObject _drivingPanel;

    // -------------------------------------------------------------------------
    // Lifecycle
    // -------------------------------------------------------------------------

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        LoadCanvas();
    }

    private void Start()
    {
        if (GameManager.Instance == null)
        {
            Debug.LogError("[UIManager] GameManager.Instance is null. " +
                           "Ensure GameManager is in the scene and runs before UIManager.");
            return;
        }

        GameManager.Instance.OnStateChanged += SwitchPanel;

        // Sync UI to whatever state GameManager already booted into.
        SwitchPanel(GameManager.Instance.CurrentState);
    }

    private void OnDestroy()
    {
        if (GameManager.Instance != null)
            GameManager.Instance.OnStateChanged -= SwitchPanel;
    }

    // -------------------------------------------------------------------------
    // Canvas Bootstrap
    // -------------------------------------------------------------------------

    private void LoadCanvas()
    {
        GameObject prefab = Resources.Load<GameObject>("Prefabs/MainCanvas");

        if (prefab == null)
        {
            Debug.LogError("[UIManager] MainCanvas prefab not found at Resources/Prefabs/MainCanvas.");
            return;
        }

        _canvasRoot = Instantiate(prefab);
        _canvasRoot.name = "MainCanvas";
        DontDestroyOnLoad(_canvasRoot);

        CachePanels();
    }

    private void CachePanels()
    {
        Transform showroom = _canvasRoot.transform.Find("ShowroomPanel");
        Transform driving  = _canvasRoot.transform.Find("DrivingPanel");

        if (showroom == null)
            Debug.LogError("[UIManager] 'ShowroomPanel' not found as a direct child of MainCanvas.");
        else
            _showroomPanel = showroom.gameObject;

        if (driving == null)
            Debug.LogError("[UIManager] 'DrivingPanel' not found as a direct child of MainCanvas.");
        else
            _drivingPanel = driving.gameObject;
    }

    // -------------------------------------------------------------------------
    // Panel Switching  (also the GameManager.OnStateChanged callback)
    // -------------------------------------------------------------------------

    public void SwitchPanel(AppState state)
    {
        // DrivingPanel is fully owned by UIManager.
        if (_drivingPanel != null)
            _drivingPanel.SetActive(state == AppState.Driving);

        // ShowroomPanel is owned by ShowroomController — it decides when to reveal it.
        // UIManager only guarantees it is hidden when the player enters Driving,
        // so it doesn't bleed through the driving HUD.
        if (_showroomPanel != null && state == AppState.Driving)
            _showroomPanel.SetActive(false);

        Debug.Log($"[UIManager] Panel switched → {state}");
    }
}
