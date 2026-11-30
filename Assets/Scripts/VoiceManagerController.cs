using UnityEngine;

public class VoiceManagerController : MonoBehaviour
{
    private static VoiceManagerController instance;

    private void Awake()
    {
        // Un solo VoiceManager para todo el juego, vive entre escenas
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
    }
}
