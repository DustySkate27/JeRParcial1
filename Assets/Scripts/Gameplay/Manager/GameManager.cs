using Photon.Pun;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;

public class GameManager : MonoBehaviourPun, IPunObservable
{
    public GameplayPhotonManager phMan;
    public string modeToPlay;

    [Header("Player Related")]
    [SerializeField] private List<GameObject> playerPrefabs;
    [SerializeField] private List<GameObject> parkourModeSpawners;
    [SerializeField] private List<GameObject> laserModeSpawners;
    [SerializeField] private List<GameObject> dodgeballModeSpawners;

    [Header("Target Lasers Mode")]
    [SerializeField] private float matchDuration; // la sigue usando Dodgeball
    public float laserDuration = 30f;              // duración del minijuego de Láser (segundos)
    public int[] laserPoints = { 10, 7, 5, 2 };
    public float laserReturnDelay = 6f;
    public TextMeshProUGUI laserResultsText;
    public float currentTime;
    private bool matchStarted;

    [Header("Parkour")]
    public int parkourCountdown = 3;
    public int[] parkourPoints = { 10, 7, 5, 3 };
    public float parkourReturnDelay = 6f;
    public TextMeshProUGUI parkourCountdownText;
    public TextMeshProUGUI parkourResultsText;

    [Header("Dodgeball")]

    [Header("Canvas")]
    [SerializeField] public GameObject switchingMasterCanvas;
    [SerializeField] private TextMeshProUGUI winText;

    private MiniGameMode currentMode;
    public MiniGameMode CurrentMode => currentMode;

    public Dictionary<int, PlayerController> playersInMatch = new Dictionary<int, PlayerController>();

    public void InitializeMode()
    {
        if (currentMode != null) return; // se crea una sola vez

        switch (modeToPlay)
        {
            case "parkourMode": currentMode = new ParkourMode(this); break;
            case "targetLaserMode": currentMode = new LaserMode(this); break;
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
                case "dodgeballMode": EndConditionDodgeball(); break;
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