using ExitGames.Client.Photon;
using Photon.Pun;
using UnityEngine;
public class CameraManager : MonoBehaviourPunCallbacks
{
    [Header("Referencias")]
    [SerializeField] private Camera playerCamera;
    [SerializeField] private AudioListener audioListener;
    [SerializeField] private Transform playerBody; // el objeto raíz que rota en horizontal (yaw)

    [Header("Configuración")]
    [SerializeField] private float sensitivity = 2f;
    [SerializeField] private float minPitch = -85f;
    [SerializeField] private float maxPitch = 85f;

    private bool lookEnabled = true;
    private float pitch;

    public static Camera Local { get; private set; }

    private void Start()
    {
        bool isLocal = photonView.IsMine;

        playerCamera.enabled = isLocal;
        audioListener.enabled = isLocal;

        if (!isLocal)
        {
            enabled = false;
            return;
        }

        Local = playerCamera;
        ChangeState();
    }

    private void Update()
    {
        if (!lookEnabled) return;

        float mouseX = Input.GetAxisRaw("Mouse X") * sensitivity;
        float mouseY = Input.GetAxisRaw("Mouse Y") * sensitivity;

        playerBody.Rotate(Vector3.up * mouseX);

        pitch -= mouseY;
        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        playerCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    public void ChangeState()
    {
        string mode = PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue("modeToPlay", out object v)
        ? v as string : null;

        lookEnabled = !string.IsNullOrEmpty(mode);

        Cursor.lockState = lookEnabled ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !lookEnabled;
    }

    private void OnDestroy()
    {
        if (Local == playerCamera) Local = null;
    }


    public override void OnRoomPropertiesUpdate(Hashtable changed)
    {
        ChangeState();
    }
}