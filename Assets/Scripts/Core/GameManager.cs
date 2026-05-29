using System;
using UnityEngine;

public enum AppState
{
    Showroom,
    Driving
}

/// <summary>
/// Central singleton that owns application state and the active car instance.
/// Attach to an empty GameObject named "GameManager" in the scene.
/// </summary>
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    public AppState CurrentState { get; private set; }

    /// <summary>Fired after every successful state transition.</summary>
    public event Action<AppState> OnStateChanged;

    private GameObject _activeCar;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        CurrentState = AppState.Showroom;
    }

    private void Start()
    {
        SpawnCar();
    }

    // -------------------------------------------------------------------------
    // Car Lifecycle
    // -------------------------------------------------------------------------

    private void SpawnCar()
    {
        GameObject prefab = Resources.Load<GameObject>("Prefabs/DummyCar");

        if (prefab == null)
        {
            Debug.LogError("[GameManager] DummyCar prefab not found at Resources/Prefabs/DummyCar. " +
                           "Create it and ensure the folder exists.");
            return;
        }

        _activeCar = Instantiate(prefab, Vector3.zero, Quaternion.identity);
        _activeCar.name = "ActiveCar";

        Debug.Log("[GameManager] DummyCar instantiated.");
    }

    /// <summary>
    /// Swaps the active car at runtime (called by the 3D modeler's final asset pipeline).
    /// Destroys the current car, spawns the replacement from Resources.
    /// </summary>
    public void SwapCar(string resourcePath)
    {
        if (_activeCar != null)
            Destroy(_activeCar);

        GameObject prefab = Resources.Load<GameObject>(resourcePath);

        if (prefab == null)
        {
            Debug.LogError($"[GameManager] Car prefab not found at Resources/{resourcePath}.");
            return;
        }

        _activeCar = Instantiate(prefab, Vector3.zero, Quaternion.identity);
        _activeCar.name = "ActiveCar";
    }

    public GameObject GetActiveCar() => _activeCar;

    // -------------------------------------------------------------------------
    // State Machine
    // -------------------------------------------------------------------------

    public void TransitionTo(AppState newState)
    {
        if (CurrentState == newState) return;

        Debug.Log($"[GameManager] {CurrentState} → {newState}");
        CurrentState = newState;

        OnStateChanged?.Invoke(newState);
        OnStateEnter(newState);
    }

    private void OnStateEnter(AppState state)
    {
        switch (state)
        {
            case AppState.Showroom:
                ShowroomController.Instance?.Activate();
                break;

            case AppState.Driving:
                DrivingController.Instance?.StartDriving();
                break;
        }
    }
}
