using UnityEngine;

/// <summary>
/// Describes which wall (if any) a car is parked against. ShowroomController uses
/// this to choose which side of the car the initial zoom approaches from.
/// </summary>
public enum ParkedLocation
{
    Center,     // not against a wall — approach from the car's right (default)
    LeftWall,   // wall on the car's left — approach from the right (away from wall)
    RightWall   // wall on the car's right — approach from the left (away from wall)
}

/// <summary>
/// Data-only marker attached to every interactable car in the scene/prefab.
/// ShowroomController identifies a car (vs. floor/wall) by the presence of
/// this component, and reads the per-car body Transform and Renderer from it.
///
/// Setup on each car prefab:
///   1. Attach this component to the car ROOT GameObject (same object that has the Collider).
///   2. Drag the visual mesh you want to ROTATE into 'carBodyVisuals'.
///   3. Drag the Renderer the colour palette should write to into 'carBodyRenderer'.
///   4. Set 'parkedLocation' to LeftWall / RightWall for cars against walls — the
///      initial zoom will approach from the opposite side instead of clipping in.
///   5. Tick 'skipViewButtonCameraMove' if you also want the second zoom (View button)
///      to stay put — UI / manual spin still work, the camera just doesn't move.
/// </summary>
public class InteractableCar : MonoBehaviour
{
    public Transform       carBodyVisuals;
    public Renderer        carBodyRenderer;
    public ParkedLocation  parkedLocation;            // controls FIRST zoom direction
    public bool            skipViewButtonCameraMove;  // controls SECOND zoom (View button)
    public float           zoomDistance = 5f;         // how far the camera sits from the car
                                                      // — lower for cars near walls (e.g. 2f)

    // ── Info panel content ────────────────────────────────────────────────────
    // Populated into the Info UI when the car is selected. Edit per car in the
    // Inspector — multi-line strings work for carDescription.
    public string carName;
    public string carPrice;
    [TextArea(3, 8)]
    public string carDescription;
    public Sprite carDisplayImage;   // 2D picture shown in Image_CarDisplay on the Info panel

    // ── Interior view ─────────────────────────────────────────────────────────
    // Empty GameObject placed inside the car at the driver/passenger view point.
    // The camera lerps to this Transform's position+rotation when 'View Interior' is clicked.
    public Transform interiorCameraNode;

    // Cached on Awake so ResetRotation can restore the car to its scene-placed pose
    // after the user spins it in View / auto-rotate modes.
    private Quaternion _originalRotation;
    private bool       _hasOriginalRotation;

    // Cached on Awake from the body's authored material so ResetColor can revert
    // any colour-palette changes back to the original look. Read from
    // sharedMaterial to avoid instantiating a per-renderer material at startup.
    private Color _originalColor;
    private bool  _hasOriginalColor;

    private void Awake()
    {
        if (carBodyVisuals != null)
        {
            _originalRotation    = carBodyVisuals.rotation;
            _hasOriginalRotation = true;
        }

        if (carBodyRenderer != null && carBodyRenderer.sharedMaterial != null)
        {
            _originalColor    = carBodyRenderer.sharedMaterial.color;
            _hasOriginalColor = true;
        }
    }

    /// <summary>Snaps carBodyVisuals back to the rotation it had at scene start.</summary>
    public void ResetRotation()
    {
        if (_hasOriginalRotation && carBodyVisuals != null)
            carBodyVisuals.rotation = _originalRotation;
    }

    /// <summary>Reverts the body Renderer's colour to the originally authored colour.</summary>
    public void ResetColor()
    {
        if (_hasOriginalColor && carBodyRenderer != null)
            carBodyRenderer.material.color = _originalColor;
    }
}
