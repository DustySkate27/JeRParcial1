using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Reconexión transparente: si el jugador pierde la conexión estando en una sala, intenta volver
/// a ella durante unos segundos. Photon mantiene su "actor" dentro de la sala (inactivo) durante
/// PlayerTtl, así que al volver conserva su número de jugador, sus propiedades (puntajes) y su pato.
/// Se crea solo antes de cargar la primera escena y sobrevive a los cambios de escena.
/// </summary>
public class ReconnectManager : MonoBehaviourPunCallbacks
{
    public static ReconnectManager Instance { get; private set; }

    /// <summary>Tiempo (ms) que la sala le guarda el lugar a un jugador desconectado.</summary>
    public const int PlayerTtlMs = 20000;

    private const string MenuScene = "MainMenuScene";
    private const float RetryInterval = 0.5f;

    // Tiempo sin respuesta tras el cual el cliente (y el servidor) dan la conexión por caída.
    // Por defecto Photon espera ~10 s: demasiado para una ventana de reconexión de 5 s.
    private const int DisconnectTimeoutMs = 4000;

    // Margen extra sobre PlayerTtl: el contador del servidor arranca cuando ÉL nota la caída,
    // no cuando el cliente la nota, y hay que reconectar al Master y volver a entrar a la sala.
    private const float ReconnectMarginSeconds = 3f;

    private bool inRoom;          // estaba dentro de una sala
    private string lastRoomName;
    private bool reconnecting;
    private bool goToMenu;        // se agotó el tiempo: hay que volver al menú
    private float deadline;
    private float nextAttempt;

    // Última posición conocida del jugador local, para reaparecer donde estaba
    private static Vector3 lastPosition;
    private static bool hasLastPosition;

    public static bool IsReconnecting => Instance != null && Instance.reconnecting;

    // Se crea solo antes de cargar la primera escena
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void AutoCreate()
    {
        if (Instance != null) return;

        // Sin esto, al sacar el foco del editor/ventana el juego se pausa y Photon deja de procesar la red
        Application.runInBackground = true;

        new GameObject("ReconnectManager").AddComponent<ReconnectManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        // Detectar la caída rápido (se envía al servidor al conectar, así que debe fijarse antes de conectar)
        PhotonNetwork.NetworkingClient.LoadBalancingPeer.DisconnectTimeout = DisconnectTimeoutMs;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        hasLastPosition = false; // la posición solo vale dentro de la misma escena

        if (scene.name == MenuScene)
            goToMenu = false;
    }

    #region API pública

    /// <summary>Configura las opciones de sala para permitir reconexión. Llamalo al crear la sala.</summary>
    public static void ConfigureRoomOptions(RoomOptions options)
    {
        options.PlayerTtl = PlayerTtlMs;        // el jugador desconectado queda "inactivo" este tiempo
        options.EmptyRoomTtl = PlayerTtlMs;     // la sala sobrevive si todos se caen a la vez
        options.CleanupCacheOnLeave = false;    // los objetos del jugador no se destruyen al desconectarse
    }

    /// <summary>
    /// Los demás managers lo consultan en su OnDisconnected: si devuelve true, ReconnectManager
    /// se encarga (reintentar o volver al menú) y ellos no deben cambiar de escena.
    /// </summary>
    public static bool HandlesDisconnect(DisconnectCause cause)
    {
        if (Instance == null) return false;

        return Instance.goToMenu
            || Instance.reconnecting
            || (Instance.inRoom && IsRecoverable(cause));
    }

    public static void RememberPosition(Vector3 position)
    {
        lastPosition = position;
        hasLastPosition = true;
    }

    public static bool TryGetLastPosition(out Vector3 position)
    {
        position = lastPosition;
        return hasLastPosition;
    }

    #endregion

    // Causas de desconexión que vale la pena reintentar (las demás son salidas voluntarias o errores fatales)
    private static bool IsRecoverable(DisconnectCause cause)
    {
        switch (cause)
        {
            case DisconnectCause.ClientTimeout:
            case DisconnectCause.ServerTimeout:
            case DisconnectCause.Exception:
            case DisconnectCause.ExceptionOnConnect:
            case DisconnectCause.DnsExceptionOnConnect:
                return true;
            default:
                return false;
        }
    }

    #region Callbacks de Photon

    public override void OnJoinedRoom()
    {
        inRoom = true;
        lastRoomName = PhotonNetwork.CurrentRoom.Name;

        if (reconnecting)
        {
            reconnecting = false;
            Debug.Log("[Reconnect] Reconexión exitosa.");
        }
    }

    public override void OnLeftRoom()
    {
        // Salida voluntaria (LeaveRoom). Si fuera por pérdida de conexión, IsConnected sería false.
        if (PhotonNetwork.IsConnected)
            inRoom = false;
    }

    public override void OnDisconnected(DisconnectCause cause)
    {
        Debug.Log($"[Reconnect] OnDisconnected cause={cause} inRoom={inRoom} reconnecting={reconnecting} goToMenu={goToMenu} room='{lastRoomName}'");

        if (goToMenu)
        {
            SceneManager.LoadScene(MenuScene);
            return;
        }

        if (reconnecting) return; // un intento falló: Update vuelve a intentarlo

        if (inRoom && IsRecoverable(cause))
        {
            StartReconnect(cause);
            return;
        }

        inRoom = false;
    }

    public override void OnJoinRoomFailed(short returnCode, string message)
    {
        if (!reconnecting) return;

        // La sala ya no existe, no nos guardaron el lugar o se venció el tiempo: no tiene sentido seguir
        if (returnCode == ErrorCode.GameDoesNotExist
            || returnCode == ErrorCode.GameClosed
            || returnCode == ErrorCode.JoinFailedWithRejoinerNotFound)
        {
            Debug.LogWarning($"[Reconnect] No se puede volver a la sala ({returnCode}): {message}");
            Fail();
        }
        Debug.Log($"[Reconnect] OnJoinRoomFailed code={returnCode} msg={message}");
        // Otros códigos (por ejemplo JoinFailedFoundActiveJoiner, el servidor todavía no notó la caída):
        // se reintenta en el próximo ciclo de Update.
    }

    #endregion

    private void StartReconnect(DisconnectCause cause)
    {
        Debug.LogWarning($"[Reconnect] Conexión perdida ({cause}). Intentando volver a la sala '{lastRoomName}'...");

        reconnecting = true;
        deadline = Time.unscaledTime + PlayerTtlMs / 1000f + ReconnectMarginSeconds;
        nextAttempt = Time.unscaledTime;
    }

    private void Update()
    {
        if (!reconnecting) return;

        if (Time.unscaledTime >= deadline)
        {
            Fail();
            return;
        }

        if (Time.unscaledTime < nextAttempt) return;
        nextAttempt = Time.unscaledTime + RetryInterval;

        TryReconnect();
    }

    private void TryReconnect()
    {
        Debug.Log($"[Reconnect] Intento: estado={PhotonNetwork.NetworkClientState} server={PhotonNetwork.Server}");

        // Ya conectado al Master (por ejemplo, el rejoin automático falló): reintenta entrar a la sala
        if (PhotonNetwork.Server == ServerConnection.MasterServer && PhotonNetwork.IsConnectedAndReady)
        {
            PhotonNetwork.RejoinRoom(lastRoomName);
            return;
        }

        ClientState state = PhotonNetwork.NetworkClientState;

        if (state == ClientState.Disconnected || state == ClientState.PeerCreated)
        {
            // Reconecta y vuelve a entrar a la misma sala con el mismo actor
            if (!PhotonNetwork.ReconnectAndRejoin())
            {
                // Plan B: reconectar al Master; el próximo ciclo hace el RejoinRoom
                if (!PhotonNetwork.Reconnect())
                    PhotonNetwork.ConnectUsingSettings();
            }
        }
        // En cualquier otro estado ya hay una conexión en curso: se espera.
    }

    private void Fail()
    {
        Debug.LogWarning("[Reconnect] No se pudo volver a tiempo. Volviendo al menú.");

        reconnecting = false;
        inRoom = false;
        goToMenu = true;

        PlayerScores.ResetLocal(); // igual que al salir voluntariamente: no arrastrar puntos a otra sala

        if (PhotonNetwork.IsConnected)
            PhotonNetwork.Disconnect(); // OnDisconnected carga el menú
        else
            SceneManager.LoadScene(MenuScene);
    }

    // Aviso simple en pantalla mientras se reconecta (no requiere nada en la escena)
    private void OnGUI()
    {
        if (!reconnecting) return;

        float remaining = Mathf.Max(0f, deadline - Time.unscaledTime);

        Color previous = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = previous;

        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 32,
            fontStyle = FontStyle.Bold
        };
        style.normal.textColor = Color.white;

        GUI.Label(new Rect(0, 0, Screen.width, Screen.height), $"Reconnecting...  {Mathf.CeilToInt(remaining)}s", style);
    }
}