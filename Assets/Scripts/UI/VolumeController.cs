using UnityEngine;
using UnityEngine.UI;

public class VolumeController : MonoBehaviour
{
    private AudioSource backgroundMusic;
    private Slider volumeSlider;

    void Start()
    {
        // Get the slider component attached to this GameObject
        volumeSlider = GetComponent<Slider>();
        
        // Automatically hunt down the AudioManager in the 3D scene
        GameObject audioObj = GameObject.Find("AudioManager");
        
        if (audioObj != null)
        {
            backgroundMusic = audioObj.GetComponent<AudioSource>();
            
            // Sync the slider to whatever the music volume is currently set to
            if (backgroundMusic != null)
            {
                volumeSlider.value = backgroundMusic.volume;
                volumeSlider.onValueChanged.AddListener(ChangeVolume);
            }
        }
        else
        {
            Debug.LogWarning("[VolumeController] Could not find 'AudioManager' in the scene! Check the spelling.");
        }
    }

    private void ChangeVolume(float newVolume)
    {
        if (backgroundMusic != null)
        {
            backgroundMusic.volume = newVolume;
        }
    }
}