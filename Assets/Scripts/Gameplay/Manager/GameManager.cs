using Photon.Pun;
using Photon.Realtime;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;

public class GameManager : MonoBehaviourPun, IPunObservable
{
    public GameplayPhotonManager phMan;
    public string modeToPlay;
    private bool matchStarted;

    [Header("Player Related")]
    [SerializeField] private List<GameObject> playerPrefabs;
    [SerializeField] private List<GameObject> parkourModeSpawners;
    [SerializeField] private List<GameObject> laserModeSpawners;
    [SerializeField] private List<GameObject> dodgeballModeSpawners;

    [Header("Dodgeball")]
    [SerializeField] private float matchDuration;
    public float MatchDuration { get => matchDuration; set => matchDuration = value; }
    public float currentTime;


    [Header("Dodgeball - Partida")]
    public int dodgeballCountdown = 5;
    public int[] dodgeballPoints = { 4, 3, 2, 1 };
    public float dodgeballReturnDelay = 6f;

    [Header("Dodgeball - Pelotas")]
    public GameObject dodgeballBallPrefab;          // debe estar en Resources
    public List<Transform> dodgeballBallAnchors;    // uno por esquina, mismo índice que dodgeballModeSpawners
    public int dodgeballBallsPerPlayer = 5;
    public float dodgeballBallSpacing = 0.5f;
    public float dodgeballThrowSpeed = 18f;
    public Vector3 dodgeballHoldOffset = new Vector3(0.6f, 0.9f, 0.4f); // relativo al jugador
    public float dodgeballGrabDistance = 1.5f;
    public float dodgeballGrabRange = 3f;
    public float dodgeballGrabRadius = 0.15f;
    public LayerMask dodgeballBallMask;
    public LayerMask dodgeballGroundMask;
    public float dodgeballFallY = -10f;

    [Header("Dodgeball - UI y cámara")]
    public Transform dodgeballSpectatorPoint;
    public TextMeshProUGUI dodgeballCountdownText;
    public TextMeshProUGUI dodgeballResultsText;


    [Header("Target Lasers Mode")]
    [Header("Laser - Partida")]
    public float laserDuration = 30f;
    public int laserCountdown = 3;
    public float laserReturnDelay = 6f;
    public int[] laserPoints = { 10, 7, 5, 2 };      // puntos por posición final (van a "points")

    [Header("Laser - Disparo")]
    public float laserRange = 100f;
    public LayerMask laserTargetMask;                 // layer de las dianas
    public LayerMask laserObstacleMask;               // paredes/piso que bloquean el disparo (sin las dianas)
    public float laserTieWindow = 0.1f;               // ventana de desempate en el Master (s)

    [Header("Laser - Dianas privadas (solo las ve cada jugador)")]
    public List<GameObject> laserPrivatePrefabs;   // índice = ID del jugador (mismo orden que playerPrefabs)
    public List<Transform> laserPrivateSpawns;
    public int laserPrivatePoints = 3;
    public int laserPrivateMax = 2;
    public float laserPrivateRespawn = 10f;

    [Header("Laser - Dianas genéricas (todos, una por spawn)")]
    public GameObject laserGenericPrefab;
    public List<Transform> laserGenericSpawns;
    public int laserGenericPoints = 1;
    public float laserGenericRespawn = 3f;

    [Header("Laser - Diana exclusiva (todos, 1 a la vez)")]
    public GameObject laserExclusivePrefab;
    public List<Transform> laserExclusiveSpawns;
    public int laserExclusivePoints = 10;
    public float laserExclusiveRespawn = 5f;

    [Header("Laser - UI")]
    public TextMeshProUGUI laserResultsText;
    public TextMeshProUGUI laserTimerText;            // opcional
    public TextMeshProUGUI laserScoreText;            // opcional

    [Header("Parkour")]
    public int parkourCountdown = 3;
    public int[] parkourPoints = { 10, 7, 5, 3 };
    public float parkourReturnDelay = 6f;
    public TextMeshProUGUI parkourCountdownText;
    public TextMeshProUGUI parkourResultsText;


    [Header("Canvas")]
    [SerializeField] public GameObject switchingMasterCanvas;
    [SerializeField] private TextMeshProUGUI winText;

    private MiniGameMode currentMode;
    public MiniGameMode CurrentMode => currentMode;

    public Dictionary<int, PlayerController> playersInMatch = new Dictionary<int, PlayerController>();


    private void Awake()
    {
        var cfg = new BalanceConfig();
        cfg.CaptureFrom(this);        // arranca con los valores del Inspector
        RemoteBalance.Overwrite(cfg); // pisa los que vengan del JSON
        cfg.ApplyTo(this);
    }
    public void InitializeMode()
    {
        if (currentMode != null) return; // se crea una sola vez

        switch (modeToPlay)
        {
            case "parkourMode": currentMode = new ParkourMode(this); break;
            case "targetLaserMode": currentMode = new LaserModeScript(this); break;
            case "dodgeballMode": currentMode = new DodgeballMode(this); break;
        }

        currentMode?.Begin();
    }

    private void Update()
    {
        currentMode?.Tick();

        if (!PhotonNetwork.IsMasterClient) return;

        if (matchStarted)
        {
            switch (modeToPlay)
            {
                case "targetLaserMode": break; // lo maneja LaserMode
                case "parkourMode": break; // lo maneja ParkourMode
                case "dodgeballMode": break;
            }
        }
    }

    public void StartMatch()
    {
        matchStarted = true;
    }

    private void PauseGame()
    {
        Time.timeScale = 0;
        switchingMasterCanvas.SetActive(true);
    }

    private void UnpauseGame()
    {
        Time.timeScale = 1;
        switchingMasterCanvas.SetActive(false);
    }


    public void SpawnPlayer(int ID)
    {
        switch (modeToPlay)
        {
            case "targetLaserMode":
                PlayerSpawnMethod(ID, laserModeSpawners);
                break;

            case "parkourMode":
                PlayerSpawnMethod(ID, parkourModeSpawners);
                break;

            case "dodgeballMode":
                PlayerSpawnMethod(ID, dodgeballModeSpawners);
                break;
        }
    }

    public void PlayerSpawnMethod(int ID, List<GameObject> spawns)
    {
        GameObject currentPlayer = phMan.ReturnSpawnedObject(playerPrefabs[ID].name, spawns[ID].transform.position, Quaternion.identity);
        PlayerController player = currentPlayer.GetComponent<PlayerController>();
        player.InitializeGame(phMan, this, ID);
        photonView.RPC(nameof(RegisterPlayer), RpcTarget.All, ID, player.photonView.ViewID);
    }

    public void EndConditionParkour()
    {
        photonView.RPC(nameof(EndGame), RpcTarget.All);
        StartCoroutine(ReturningToWaitingScene());
    }

    public void EndConditionDodgeball()
    {
        if (currentTime >= matchDuration)
        {
            photonView.RPC(nameof(EndGame), RpcTarget.All);
            StartCoroutine(ReturningToWaitingScene());
        }
    }

    public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
    {
        if (stream.IsWriting)
        {
            stream.SendNext(currentTime);
            stream.SendNext(matchStarted);
        }
        else
        {
            currentTime = (float)stream.ReceiveNext();
            matchStarted = (bool)stream.ReceiveNext();
        }
    }

    public void SendModeMessage(RpcTarget target, string id, object[] args)
    {
        photonView.RPC(nameof(ModeMessage), target, id, args);
    }

    // Master -> jugador que volvió: le manda el estado del modo de juego para que retome la partida
    public void SendModeSyncTo(Player target)
    {
        object[] state = currentMode?.GetSyncState();
        if (state == null) return;

        photonView.RPC(nameof(ApplyModeSync), target, new object[] { state });
    }

    // Jugador que volvió -> Master: pide el estado actual del modo de juego
    public void RequestModeSync()
    {
        photonView.RPC(nameof(RequestSync), RpcTarget.MasterClient);
    }

    // Photon recrea los objetos tras volver: se reconstruye la lista de jugadores de la partida
    public void RebuildPlayersInMatch()
    {
        playersInMatch.Clear();

        Player[] list = PhotonNetwork.PlayerList;
        foreach (PlayerController pc in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
        {
            int id = System.Array.IndexOf(list, pc.photonView.Owner);
            if (id >= 0) playersInMatch[id] = pc;
        }
    }

    // Devuelve el minijuego actual según el modo de la sala
    private MiniGame GetCurrentMiniGame()
    {
        switch (modeToPlay)
        {
            case "parkourMode": return MiniGame.Parkour;
            case "targetLaserMode": return MiniGame.Laser;
            default: return MiniGame.Minigame3; // dodgeballMode
        }
    }

    #region RPCMethods

    [PunRPC]
    private void ModeMessage(string id, object[] args, PhotonMessageInfo info)
    {
        currentMode?.OnMessage(id, args, info);
    }

    [PunRPC]
    private void RequestSync(PhotonMessageInfo info)
    {
        SendModeSyncTo(info.Sender);
    }

    [PunRPC]
    private void ApplyModeSync(object[] state)
    {
        currentMode?.ApplySyncState(state);
    }

    [PunRPC]
    public void RegisterPlayer(int ID, int viewID)
    {
        PhotonView pv = PhotonView.Find(viewID);
        if (pv == null) return;

        playersInMatch[ID] = pv.GetComponent<PlayerController>();
    }

    [PunRPC]
    public void UnregisterPlayer(int ID)
    {
        playersInMatch.Remove(ID);
    }

    [PunRPC]
    public void EndGame()
    {
        int currentWinner = -1;
        int highestPoints = -1;

        foreach (var player in playersInMatch)
        {
            player.Value.canMove = false;

            if (player.Value.points > highestPoints)
            {
                highestPoints = player.Value.points;
                currentWinner = player.Key;
            }
        }

        if (currentWinner == -1) return;
        if (!playersInMatch.ContainsKey(currentWinner)) return;

        PlayerController winner = playersInMatch[currentWinner];

        winner.speed = 0;

        if (winner.photonView.IsMine)
        {
            PlayerDataManager.Instance.AddWin(GetCurrentMiniGame());
        }

        winText.text = winner.photonView.Owner.NickName + " wins";
    }

    [PunRPC]
    public void PauseGameRPC()
    {
        PauseGame();
    }

    [PunRPC]
    public void UnpauseGameRPC()
    {
        UnpauseGame();
    }
    #endregion

    private IEnumerator ReturningToWaitingScene()
    {
        matchStarted = false;
        yield return new WaitForSeconds(10f);

        PhotonNetwork.AutomaticallySyncScene = true;
        PhotonNetwork.LoadLevel("WaitingScene");
    }
}