using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// "Hollywood Set" treadmill driving simulator with Chase Cam and Free Fly toggle.
/// Attach to an empty GameObject named "DrivingController".
///
/// Controls during driving:
///   Z / X          — steer left / right
///   C              — toggle Chase Cam ↔ Free Fly
///   Free Fly only: RMB + drag to look, WASD to move camera
///
/// StartDriving():
///   • Aligns car to road axis via Quaternion math.
///   • Zooms camera to car (same logic as Showroom View button).
///   • After the zoom completes, Chase Cam takes over every frame.
///
/// Expected scene objects  : RoadPlane, ActiveCar (from GameManager).
/// Expected Canvas objects : Text_Speed (TMP_Text), Btn_ExitDrive (Button) in DrivingPanel.
/// </summary>
public class DrivingController : MonoBehaviour
{
    public static DrivingController Instance { get; private set; }

    // ── UI ────────────────────────────────────────────────────────────────────
    private GameObject _drivingPanel;
    private TMP_Text   _textSpeed;

    // ── Scene ─────────────────────────────────────────────────────────────────
    private GameObject   _roadPlane;
    private MeshRenderer _roadRenderer;

    // ── Cached showroom transforms (restored on exit) ─────────────────────────
    private Vector3    _originalCarPos;
    private Quaternion _originalCarRot;
    private Vector3    _originalCamPos;
    private Quaternion _originalCamRot;

    // ── Driving-state base rotation (road-aligned; bank is applied on top) ────
    private Quaternion _drivingCarBaseRot;

    // ── Camera mode ───────────────────────────────────────────────────────────
    private bool  _isFreeCam;       // C key toggles between Chase Cam and Free Fly
    private float _freeCamYaw;      // tracked so first RMB drag has no jump
    private float _freeCamPitch;
    private float _driveStartTime;  // prevents chase cam fighting ZoomToTarget coroutine

    // ── Wheel transforms (null-safe — greybox car has no wheels yet) ──────────
    private Transform _wheelFL, _wheelFR, _wheelRL, _wheelRR;

    // ── Runtime state ─────────────────────────────────────────────────────────
    private float _currentSpeed;
    private float _roadOffset;

    // ── Tuning ────────────────────────────────────────────────────────────────
    private const float MaxSpeed          = 120f;
    private const float Accel             = 20f;   // reaches MaxSpeed in 6 s
    private const float SteerSpeed        = 15f;   // lateral m/s
    private const float SteerRange        = 8f;    // max X from road centre
    private const float ScrollRate        = 0.05f; // UV units / speed unit / s
    private const float WheelSpin         = 10f;   // deg / speed unit / s
    private const float BankAngle         = 5f;    // max Z-roll while steering
    private const float ChaseCamDistance  = 8f;    // units behind car along road
    private const float ChaseCamHeight    = 2.5f;  // units above car
    private const float FreeCamSpeed      = 10f;   // free fly m/s
    private const float FreeCamSensitivity = 2f;   // mouse look sensitivity
    // Must be slightly longer than CameraController.TransitionTime (0.75 s).
    private const float ZoomDuration      = 1f;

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
        yield return null;
        FindUIElements();
        CacheWheels();
        BindButtons();
    }

    // =========================================================================
    // Discovery
    // =========================================================================

    private void FindUIElements()
    {
        foreach (Canvas canvas in FindObjectsOfType<Canvas>())
        {
            if (_drivingPanel == null)
            {
                Transform t = DeepFind(canvas.transform, "DrivingPanel");
                if (t != null) _drivingPanel = t.gameObject;
            }
            if (_textSpeed == null)
            {
                Transform t = DeepFind(canvas.transform, "Text_Speed");
                if (t != null) _textSpeed = t.GetComponent<TMP_Text>();
            }
        }

        _roadPlane = GameObject.Find("RoadPlane");
        if (_roadPlane != null)
            _roadRenderer = _roadPlane.GetComponent<MeshRenderer>();
        else
            Debug.LogWarning("[DrivingController] 'RoadPlane' not found — road scrolling disabled.");

        Debug.Log("[DrivingController] Init summary:\n" +
                  $"  DrivingPanel → {Describe(_drivingPanel)}\n" +
                  $"  Text_Speed   → {(_textSpeed   != null ? "FOUND" : "NULL")}\n" +
                  $"  RoadPlane    → {(_roadRenderer != null ? "FOUND" : "NULL")}");
    }

    private void CacheWheels()
    {
        if (GameManager.Instance == null) return;
        GameObject car = GameManager.Instance.GetActiveCar();
        if (car == null) return;

        _wheelFL = DeepFind(car.transform, "Wheel_FL");
        _wheelFR = DeepFind(car.transform, "Wheel_FR");
        _wheelRL = DeepFind(car.transform, "Wheel_RL");
        _wheelRR = DeepFind(car.transform, "Wheel_RR");

        int count = (_wheelFL != null ? 1 : 0) + (_wheelFR != null ? 1 : 0)
                  + (_wheelRL != null ? 1 : 0) + (_wheelRR != null ? 1 : 0);
        Debug.Log($"[DrivingController] Wheels: {count}/4" +
                  (count < 4 ? " (greybox — missing wheels skipped)." : "."));
    }

    private void BindButtons()
    {
        foreach (Canvas canvas in FindObjectsOfType<Canvas>())
        {
            Transform t = DeepFind(canvas.transform, "Btn_ExitDrive");
            if (t == null) continue;

            Button btn = t.GetComponent<Button>();
            if (btn != null)
            {
                btn.onClick.AddListener(OnExitDriveClicked);
                Debug.Log("[DrivingController] Bound 'Btn_ExitDrive' ✓");
            }
            else
                Debug.LogError("[DrivingController] 'Btn_ExitDrive' has no Button component.");
            return;
        }
        Debug.LogError("[DrivingController] 'Btn_ExitDrive' not found in any Canvas.");
    }

    // =========================================================================
    // Update — gated to Driving state
    // =========================================================================

    private void Update()
    {
        if (GameManager.Instance == null ||
            GameManager.Instance.CurrentState != AppState.Driving) return;

        // C toggles camera mode; seed free-fly angles from current camera on entry.
        if (Input.GetKeyDown(KeyCode.C))
        {
            _isFreeCam = !_isFreeCam;
            if (_isFreeCam) SeedFreeCamAngles();
            Debug.Log($"[DrivingController] Cam → {(_isFreeCam ? "Free Fly (WASD + RMB)" : "Chase Cam")}");
        }

        UpdateSpeed();
        ScrollRoad();
        HandleSteering();
        SpinWheels();

        if (_isFreeCam)
            HandleFreeCam();
        else
            EnforceChaseCam();
    }

    // ── Speed ─────────────────────────────────────────────────────────────────

    private void UpdateSpeed()
    {
        _currentSpeed = Mathf.MoveTowards(_currentSpeed, MaxSpeed, Accel * Time.deltaTime);
        if (_textSpeed != null)
            _textSpeed.text = Mathf.FloorToInt(_currentSpeed) + " MPH";
    }

    // ── Road scroll ───────────────────────────────────────────────────────────

    private void ScrollRoad()
    {
        if (_roadRenderer == null) return;
        _roadOffset += _currentSpeed * Time.deltaTime * ScrollRate;
        _roadRenderer.material.mainTextureOffset = new Vector2(0f, _roadOffset);
    }

    // ── Z/X steering + bank ───────────────────────────────────────────────────

    private void HandleSteering()
    {
        if (GameManager.Instance == null) return;
        GameObject car = GameManager.Instance.GetActiveCar();
        if (car == null) return;

        float steer = 0f;
        if (Input.GetKey(KeyCode.Z)) steer = -1f;
        if (Input.GetKey(KeyCode.X)) steer =  1f;

        Vector3 roadRight  = _roadPlane != null ? _roadPlane.transform.right    : Vector3.right;
        Vector3 roadOrigin = _roadPlane != null ? _roadPlane.transform.position : Vector3.zero;

        float lateral = Vector3.Dot(car.transform.position - roadOrigin, roadRight);
        lateral = Mathf.Clamp(lateral + steer * SteerSpeed * Time.deltaTime, -SteerRange, SteerRange);

        car.transform.position = roadOrigin + roadRight * lateral + Vector3.up * 0.5f;

        Vector3 roadForward = _roadPlane != null ? _roadPlane.transform.forward : Vector3.forward;
        car.transform.rotation = Quaternion.AngleAxis(-steer * BankAngle, roadForward) * _drivingCarBaseRot;
    }

    // ── Wheel spin ────────────────────────────────────────────────────────────

    private void SpinWheels()
    {
        float delta = _currentSpeed * Time.deltaTime * WheelSpin;
        SpinWheel(_wheelFL, delta);
        SpinWheel(_wheelFR, delta);
        SpinWheel(_wheelRL, delta);
        SpinWheel(_wheelRR, delta);
    }

    private static void SpinWheel(Transform wheel, float delta)
    {
        if (wheel != null) wheel.Rotate(delta, 0f, 0f, Space.Self);
    }

    // ── Chase Cam ─────────────────────────────────────────────────────────────

    private void EnforceChaseCam()
    {
        // Wait for ZoomToTarget coroutine to finish before taking over the camera.
        if (Time.time - _driveStartTime < ZoomDuration) return;

        if (GameManager.Instance == null) return;
        GameObject car = GameManager.Instance.GetActiveCar();
        if (car == null) return;

        Camera cam = Camera.main;
        if (cam == null) return;

        Vector3 behind = _roadPlane != null
            ? _roadPlane.transform.forward * -ChaseCamDistance
            : Vector3.back * ChaseCamDistance;

        cam.transform.position = car.transform.position + behind + Vector3.up * ChaseCamHeight;
        cam.transform.LookAt(car.transform.position + Vector3.up * 1f);
    }

    // ── Free Fly Cam ──────────────────────────────────────────────────────────

    private void HandleFreeCam()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        // RMB + drag to look around.
        if (Input.GetMouseButton(1))
        {
            _freeCamYaw   += Input.GetAxis("Mouse X") * FreeCamSensitivity;
            _freeCamPitch -= Input.GetAxis("Mouse Y") * FreeCamSensitivity;
            _freeCamPitch  = Mathf.Clamp(_freeCamPitch, -89f, 89f);
            cam.transform.rotation = Quaternion.Euler(_freeCamPitch, _freeCamYaw, 0f);
        }

        // WASD to fly relative to the camera's own axes.
        float h = 0f, v = 0f;
        if (Input.GetKey(KeyCode.A)) h = -1f;
        if (Input.GetKey(KeyCode.D)) h =  1f;
        if (Input.GetKey(KeyCode.S)) v = -1f;
        if (Input.GetKey(KeyCode.W)) v =  1f;

        if (h != 0f || v != 0f)
            cam.transform.position +=
                (cam.transform.forward * v + cam.transform.right * h) * (FreeCamSpeed * Time.deltaTime);
    }

    // Seeds yaw/pitch from the camera's current rotation so the first RMB drag
    // after toggling to Free Fly doesn't produce a jarring snap.
    private void SeedFreeCamAngles()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 e  = cam.transform.eulerAngles;
        _freeCamYaw   = e.y;
        _freeCamPitch = e.x > 180f ? e.x - 360f : e.x;
    }

    // =========================================================================
    // Public API  (called by GameManager.OnStateEnter → AppState.Driving)
    // =========================================================================

    public void StartDriving()
    {
        Debug.Log("[DrivingController] StartDriving() called.");

        if (GameManager.Instance == null)
        {
            Debug.LogError("[DrivingController] GameManager.Instance is null — aborting.");
            return;
        }

        GameObject car = GameManager.Instance.GetActiveCar();
        if (car == null)
        {
            Debug.LogError("[DrivingController] No active car — aborting.");
            return;
        }

        // ── 1. Save showroom transforms ───────────────────────────────────────
        _originalCarPos = car.transform.position;
        _originalCarRot = car.transform.rotation;

        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            _originalCamPos = mainCam.transform.position;
            _originalCamRot = mainCam.transform.rotation;
        }

        // ── 2. Align car to road axis via Quaternion math ─────────────────────
        if (_roadPlane != null)
        {
            Quaternion alignToRoad = Quaternion.FromToRotation(
                car.transform.forward, _roadPlane.transform.forward);
            car.transform.rotation = alignToRoad * _originalCarRot;
        }
        _drivingCarBaseRot = car.transform.rotation;

        // ── 3. Place car at road centre ───────────────────────────────────────
        Vector3 roadOrigin = _roadPlane != null ? _roadPlane.transform.position : Vector3.zero;
        car.transform.position = roadOrigin + new Vector3(0f, 0.5f, 0f);

        // ── 4. Cinematic zoom in (same as Showroom View button) ───────────────
        // EnforceChaseCam is suppressed for ZoomDuration seconds so this coroutine
        // can complete without fighting the per-frame camera placement in Update.
        _isFreeCam     = false;
        _driveStartTime = Time.time;

        if (CameraController.Instance != null)
            CameraController.Instance.ZoomToTarget(car.transform, 5f);
        else
            Debug.LogWarning("[DrivingController] CameraController not found — skipping zoom.");

        // ── 5. Re-cache wheels ────────────────────────────────────────────────
        CacheWheels();

        // ── 6. Reset treadmill state ──────────────────────────────────────────
        _currentSpeed = 0f;
        _roadOffset   = 0f;
        if (_roadRenderer != null)
            _roadRenderer.material.mainTextureOffset = Vector2.zero;

        // ── 7. Swap UI ────────────────────────────────────────────────────────
        if (HUDController.Instance != null) HUDController.Instance.HideHUD();
        if (_drivingPanel != null) _drivingPanel.SetActive(true);

        LogDriveSetup(car, mainCam);
    }

    // =========================================================================
    // Button Callbacks
    // =========================================================================

    private void OnExitDriveClicked()
    {
        Debug.Log("[DrivingController] Btn_ExitDrive clicked — returning to Showroom.");

        _currentSpeed = 0f;
        _isFreeCam    = false;

        if (_drivingPanel != null) _drivingPanel.SetActive(false);

        // Restore car.
        if (GameManager.Instance != null)
        {
            GameObject car = GameManager.Instance.GetActiveCar();
            if (car != null)
                car.transform.SetPositionAndRotation(_originalCarPos, _originalCarRot);
        }

        // Restore camera through CameraController so Mode resets to FreeRoam.
        if (CameraController.Instance != null)
            CameraController.Instance.ResetToFreeRoam();
        else if (Camera.main != null)
            Camera.main.transform.SetPositionAndRotation(_originalCamPos, _originalCamRot);

        if (HUDController.Instance != null) HUDController.Instance.ShowHUD();
        if (GameManager.Instance != null)   GameManager.Instance.TransitionTo(AppState.Showroom);
    }

    // =========================================================================
    // Debug Diagnostics
    // =========================================================================

    private void LogDriveSetup(GameObject car, Camera cam)
    {
        string roadInfo = _roadPlane != null
            ? $"pos={_roadPlane.transform.position}  fwd={_roadPlane.transform.forward}  right={_roadPlane.transform.right}"
            : "NULL — RoadPlane not found!";

        string carInfo = car != null
            ? $"pos={car.transform.position}  rot={car.transform.rotation.eulerAngles}  scale={car.transform.localScale}"
            : "NULL";

        string camInfo = cam != null
            ? $"pos={cam.transform.position}  rot={cam.transform.rotation.eulerAngles}"
            : "NULL";

        Debug.Log("[DrivingController] === Drive Setup Snapshot ===\n" +
                  $"  RoadPlane : {roadInfo}\n" +
                  $"  Car       : {carInfo}\n" +
                  $"  Camera    : {camInfo}");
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
        go != null ? $"FOUND ({go.name})" : "NULL — not found!";
}
