using System.Collections;
using UnityEngine;

public enum CameraMode { FreeRoam, Viewing, InsideCar }

/// <summary>
/// Grounded first-person camera for the Showroom experience.
/// Attach to an empty GameObject named "CameraController" and drag your
/// scene Camera into the playerCamera Inspector slot.
///
/// FreeRoam  — WASD walk on the XZ plane, RMB+drag to look.
///             Y position is hard-locked to PlayerHeight every frame.
/// Viewing   — smooth lerp to orbit a target (ShowroomController.OnViewClicked).
/// InsideCar — smooth lerp to Seat_Target position/rotation.
/// </summary>
public class CameraController : MonoBehaviour
{
    public static CameraController Instance { get; private set; }

    public CameraMode Mode { get; private set; }

    // ── Inspector assignment (explicit — no auto-discovery) ───────────────────
    public Camera playerCamera;

    // Backward-compat alias: ShowroomController references CameraController.Instance.Cam.
    public Camera Cam => playerCamera;

    // ── Stored start transform (initial level pose) ───────────────────────────
    private Vector3    _startPos;
    private Quaternion _startRot;

    // ── Return pose (where ResetToFreeRoam lerps back to) ─────────────────────
    // Defaults to the start pose; ShowroomController calls CapturePlayerPose()
    // before triggering a zoom so the user is dropped back exactly where they
    // were standing when they clicked the car.
    private Vector3    _returnPos;
    private Quaternion _returnRot;

    // ── Pre-interior pose (View Interior round-trip) ──────────────────────────
    // MoveToInterior saves where the camera was, ReturnFromInterior lerps back.
    // Separate from _returnPos so entering the interior doesn't clobber the
    // pre-zoom standing position used by ResetToFreeRoam.
    private Vector3    _preInteriorPosition;
    private Quaternion _preInteriorRotation;
    private CameraMode _preInteriorMode;

    // ── Collision (CharacterController on the camera GameObject) ──────────────
    // Auto-attached at Awake if missing. Used by HandleMovement so cars / walls
    // with Colliders block the camera and we can slide along their surfaces.
    private CharacterController _controller;

    // ── Mouse-look state ──────────────────────────────────────────────────────
    private float _yaw;
    private float _pitch;

    // ── Tuning ────────────────────────────────────────────────────────────────
    private const float MoveSpeed       = 5f;
    private const float LookSensitivity = 2f;
    private const float TransitionTime  = 0.75f;
    private const float PlayerHeight    = 1.5f;

    // =========================================================================
    // Lifecycle
    // =========================================================================

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        if (playerCamera == null)
        {
            Debug.LogError("[CameraController] playerCamera is not assigned. " +
                           "Drag your scene's Camera into the playerCamera Inspector slot.");
            return;
        }

        // Snap to player height immediately so the start position is already grounded.
        Vector3 pos = playerCamera.transform.position;
        pos.y = PlayerHeight;
        playerCamera.transform.position = pos;

        _startPos = playerCamera.transform.position;
        _startRot = playerCamera.transform.rotation;

        // Return pose defaults to the start pose until CapturePlayerPose() overrides it.
        _returnPos = _startPos;
        _returnRot = _startRot;

        SeedYawPitch(_startRot);

        // Auto-attach a CharacterController to the camera GameObject so movement
        // can collide with cars / walls / any object that has a Collider. If the
        // user added one manually in the Inspector, those settings win.
        if (!playerCamera.TryGetComponent(out _controller))
        {
            _controller = playerCamera.gameObject.AddComponent<CharacterController>();
            _controller.radius     = 0.3f;   // narrow — fits through gaps between cars
            _controller.height     = 1.0f;   // small bubble around the camera
            _controller.center     = Vector3.zero;
            _controller.stepOffset = 0.0f;   // flat showroom — no stairs to climb
            _controller.slopeLimit = 0.0f;
        }

        Mode = CameraMode.FreeRoam;
        Debug.Log($"[CameraController] Ready — '{playerCamera.name}'. WASD to walk, RMB+drag to look. " +
                  $"CharacterController radius={_controller.radius}, height={_controller.height}.");
    }

    // =========================================================================
    // Update — input gated by camera mode
    // =========================================================================

    private void Update()
    {
        if (playerCamera == null) return;

        if (Mode == CameraMode.FreeRoam)
        {
            HandleMouseLook();
            HandleMovement();
            LockToGround();
        }
        else if (Mode == CameraMode.InsideCar)
        {
            // Inside-car: free mouse-look (yaw + pitch) so the player can take in
            // the dashboard, ceiling, seats — but no walking. RMB+drag, same as FreeRoam.
            HandleMouseLook();
        }
    }

    // ── Mouse look ────────────────────────────────────────────────────────────

    private void HandleMouseLook()
    {
        if (!Input.GetMouseButton(1)) return; // Right-click to look

        // Mouse X drives yaw   (rotation around world Y — body turns left/right).
        // Mouse Y drives pitch (rotation around local X — camera looks up/down).
        _yaw   += Input.GetAxis("Mouse X") * LookSensitivity;
        _pitch -= Input.GetAxis("Mouse Y") * LookSensitivity;
        _pitch  = Mathf.Clamp(_pitch, -85f, 85f);

        playerCamera.transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
    }

    // ── WASD walk (XZ plane only) ─────────────────────────────────────────────

    private void HandleMovement()
    {
        float h = Input.GetAxis("Horizontal"); // A/D
        float v = Input.GetAxis("Vertical");   // W/S

        if (h == 0f && v == 0f) return;

        // Project camera axes onto XZ so walking stays on the floor regardless of pitch.
        Vector3 forward = playerCamera.transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude > 0.001f) forward.Normalize();

        Vector3 right = playerCamera.transform.right;
        right.y = 0f;
        if (right.sqrMagnitude > 0.001f) right.Normalize();

        Vector3 motion = (forward * v + right * h) * (MoveSpeed * Time.deltaTime);

        // CharacterController.Move handles collision and slides along surfaces
        // (cars, walls, anything with a Collider). Fall back to direct assignment
        // if the controller somehow isn't present or got disabled.
        if (_controller != null && _controller.enabled)
            _controller.Move(motion);
        else
            playerCamera.transform.position += motion;
    }

    // ── Ground lock ───────────────────────────────────────────────────────────

    private void LockToGround()
    {
        Vector3 pos = playerCamera.transform.position;
        if (Mathf.Abs(pos.y - PlayerHeight) > 0.001f)
        {
            pos.y = PlayerHeight;
            playerCamera.transform.position = pos;
        }
    }

    // =========================================================================
    // Public Transitions  (called by ShowroomController — do not rename/remove)
    // =========================================================================

    // Default overload — keeps existing callers working. Approaches from the car's right.
    public void ZoomToTarget(Transform target, float distance) =>
        ZoomToTarget(target, distance, target.right);

    // Direction-aware overload — caller decides which side to approach from
    // (e.g. -target.right for cars with a wall on their right).
    public void ZoomToTarget(Transform target, float distance, Vector3 sideOffsetDirection)
    {
        if (playerCamera == null) return;
        Mode = CameraMode.Viewing;

        Vector3    dir     = sideOffsetDirection.sqrMagnitude > 0.0001f
                             ? sideOffsetDirection.normalized
                             : target.right;
        Vector3    dest    = target.position + (distance * dir) + (distance * 0.4f * Vector3.up);
        Quaternion destRot = Quaternion.LookRotation(target.position - dest);

        StartCoroutine(LerpCamera(dest, destRot, TransitionTime));
        Debug.Log($"[CameraController] ZoomToTarget → '{target.name}' (approach dir {dir}) at distance {distance}.");
    }

    public void SitInCar(Transform seatTarget)
    {
        if (playerCamera == null) return;
        Mode = CameraMode.InsideCar;
        StartCoroutine(LerpCamera(seatTarget.position, seatTarget.rotation, TransitionTime));
        Debug.Log("[CameraController] SitInCar → lerping to Seat_Target.");
    }

    public void ResetToFreeRoam()
    {
        if (playerCamera == null) return;
        StartCoroutine(ResetCoroutine());
    }

    /// <summary>
    /// Snapshot the player's current position/rotation as the point ResetToFreeRoam
    /// should lerp back to. Call this immediately before any ZoomToTarget so the
    /// user is dropped back exactly where they were standing when they clicked.
    /// </summary>
    public void CapturePlayerPose()
    {
        if (playerCamera == null) return;
        _returnPos = playerCamera.transform.position;
        _returnRot = playerCamera.transform.rotation;
        Debug.Log($"[CameraController] Captured return pose at {_returnPos}.");
    }

    /// <summary>
    /// Save the current camera pose, then lerp the camera to the given interior
    /// node's position and rotation. Used by the showroom's 'View Interior' button.
    /// </summary>
    public void MoveToInterior(Transform interiorNode)
    {
        if (playerCamera == null || interiorNode == null) return;

        _preInteriorPosition = playerCamera.transform.position;
        _preInteriorRotation = playerCamera.transform.rotation;
        _preInteriorMode     = Mode;

        Mode = CameraMode.InsideCar;

        // Seed yaw/pitch from the interior node's rotation so the first RMB-drag
        // continues from where the camera is actually facing instead of snapping back
        // to the angles the player had before clicking View Interior.
        SeedYawPitch(interiorNode.rotation);

        StartCoroutine(LerpCamera(interiorNode.position, interiorNode.rotation, TransitionTime));
        Debug.Log($"[CameraController] MoveToInterior → '{interiorNode.name}'. RMB+drag to look around.");
    }

    /// <summary>
    /// Lerp the camera back to the pose saved by the last MoveToInterior call.
    /// </summary>
    public void ReturnFromInterior()
    {
        if (playerCamera == null) return;

        Mode = _preInteriorMode;

        // Re-seed yaw/pitch from the saved pre-interior rotation so the next
        // mouse-look (in FreeRoam after closing the menu) picks up cleanly.
        SeedYawPitch(_preInteriorRotation);

        StartCoroutine(LerpCamera(_preInteriorPosition, _preInteriorRotation, TransitionTime));
        Debug.Log("[CameraController] ReturnFromInterior → back to pre-interior pose.");
    }

    // =========================================================================
    // Coroutines
    // =========================================================================

    private IEnumerator ResetCoroutine()
    {
        // Lerp back to the dynamic return pose (set by CapturePlayerPose), or the
        // start pose if no capture happened yet. Y is forced to PlayerHeight so
        // the camera always lands grounded regardless of where the capture was.
        Vector3 groundedReturn = new(_returnPos.x, PlayerHeight, _returnPos.z);
        yield return LerpCamera(groundedReturn, _returnRot, TransitionTime);

        SeedYawPitch(_returnRot);
        Mode = CameraMode.FreeRoam;
        Debug.Log("[CameraController] Returned to FreeRoam.");
    }

    private IEnumerator LerpCamera(Vector3 destPos, Quaternion destRot, float duration)
    {
        Transform camT = playerCamera.transform;
        camT.GetPositionAndRotation(out Vector3 fromPos, out Quaternion fromRot);
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t  = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
            camT.SetPositionAndRotation(
                Vector3.Lerp(fromPos, destPos, t),
                Quaternion.Slerp(fromRot, destRot, t));
            yield return null;
        }

        // Snap to exact destination to eliminate floating-point drift.
        camT.SetPositionAndRotation(destPos, destRot);
    }

    // =========================================================================
    // Utilities
    // =========================================================================

    // Seeds _yaw/_pitch from a rotation so the first mouse-look after any
    // transition starts from a coherent angle with no jump.
    private void SeedYawPitch(Quaternion rot)
    {
        Vector3 e = rot.eulerAngles;
        _yaw   = e.y;
        _pitch = e.x > 180f ? e.x - 360f : e.x;
    }
}
