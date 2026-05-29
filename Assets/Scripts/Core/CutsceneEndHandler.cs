using UnityEngine;
using UnityEngine.Playables;

public class CutsceneEndHandler : MonoBehaviour
{
    private PlayableDirector director;

    [Header("Player Control Elements")]
    public MonoBehaviour playerCameraController; // Drag your CameraController script here
    public Transform cameraTargetTransform;      // Optional: A placeholder object in the middle of the room

    void Awake()
    {
        director = GetComponent<PlayableDirector>();

        // Disable player navigation while the cutscene is playing
        if (playerCameraController != null)
        {
            playerCameraController.enabled = false;
        }
    }

    void OnEnable()
    {
        // Tell the director to look for the end of the sequence
        director.stopped += OnCutsceneFinished;
    }

    void OnDisable()
    {
        director.stopped -= OnCutsceneFinished;
    }

    private void OnCutsceneFinished(PlayableDirector obj)
    {
        Debug.Log("[CutsceneEndHandler] Cutscene finished! Returning control to player.");

        // 1. Move the Main Camera back to the middle of the room
        if (cameraTargetTransform != null && Camera.main != null)
        {
            Camera.main.transform.position = cameraTargetTransform.position;
            Camera.main.transform.rotation = cameraTargetTransform.rotation;
        }

        // 2. Enable your free navigation script
        if (playerCameraController != null)
        {
            playerCameraController.enabled = true;
        }

        // 3. Turn off the Cinemachine Brain component temporarily if it fights your custom script.
        // Found by type-name lookup so this works whether the project uses Cinemachine 2.x
        // (namespace 'Cinemachine') or 3.x (namespace 'Unity.Cinemachine') — and silently
        // does nothing if Cinemachine isn't installed at all.
        foreach (var comp in Camera.main.GetComponents<MonoBehaviour>())
        {
            if (comp.GetType().Name == "CinemachineBrain")
            {
                comp.enabled = false;
                break;
            }
        }

        // 4. Turn off the director object so it doesn't accidentally play again
        gameObject.SetActive(false);
    }
}
