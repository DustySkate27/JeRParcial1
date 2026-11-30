using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.SceneManagement;

public class WaitingPhotonManager : MonoBehaviourPunCallbacks
{
    [SerializeField] private WaitManager wm;

    PlayerController localPlayer;

    public int PlayerCount => AmountOfPlayers();

    private void Start()
    {
        PhotonNetwork.AutomaticallySyncScene = true;

        InitializeScene();
    }

    private void InitializeScene()
    {
        var room = PhotonNetwork.CurrentRoom;

        if (room.PlayerCount > room.MaxPlayers)
        {
            QuitRoom();
            return;
        }

        localPlayer = wm.SpawnPlayer(GetPlayerID());

        if (PhotonNetwork.IsMasterClient)
        {
            if (!string.IsNullOrEmpty(RemoteBalance.LocalJson))
                room.SetCustomProperties(new Hashtable { { RemoteBalance.RoomKey, RemoteBalance.LocalJson } });
            string mode = wm.RandomSelection();
            ModifyRoomMode(mode ?? "");   // "" = no quedan minijuegos
            room.SetCustomProperties(new Hashtable { { "matchStarted", false } });
        }

        RefreshNoMoreMinigames();
        wm.PlayerEnteredParty();
    }

    public void ModifyRoomMode(string mode)
    {
        PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable { { "modeToPlay", mode } });

        if (string.IsNullOrEmpty(mode)) return;

        PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable { { mode, true } });
    }

    private int GetPlayerID()
    {
        Player[] players = PhotonNetwork.PlayerList;
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i] == PhotonNetwork.LocalPlayer)
                return i;
        }
        return 0; 
    }

    public void GameStartConfirmed()
    {
        PhotonNetwork.LoadLevel("GameScene");
    }

    private void RefreshNoMoreMinigames()
    {
        string mode = PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue("modeToPlay", out object v)
            ? v as string : null;

        bool noMore = string.IsNullOrEmpty(mode);
        if (wm.noMoreMinigames != null) wm.noMoreMinigames.SetActive(noMore);

        if (wm == null) { Debug.LogError("[Wait] wm es null", this); return; }
        if (wm.noMoreMinigames == null) { Debug.LogError("[Wait] noMoreMinigames es null", this); return; }

        if (localPlayer != null)
            localPlayer.canMove = !noMore;   // bloquea y desbloquea

        if (noMore) wm.ShowLeaderboard();
    }

    public GameObject ReturnSpawnedObject(string name, Vector3 position, Quaternion rotation)
    {
        return PhotonNetwork.Instantiate(name, position, rotation, group: 0);
    }

    private int AmountOfPlayers()
    {
        return PhotonNetwork.CurrentRoom.PlayerCount;
    }

    public void QuitRoom()
    {
        PlayerScores.ResetLocal();
        PhotonNetwork.AutomaticallySyncScene = false; // evita que PUN toque la sala al cambiar de escena
        PhotonNetwork.LeaveRoom();                    // OnLeftRoom confirma cuando ya salió
    }

    public override void OnLeftRoom()
    {
        base.OnLeftRoom();
        PhotonNetwork.Disconnect();                   // el menú vuelve a conectar solo (ConnectUsingSettings en Awake)
    }

    public override void OnDisconnected(DisconnectCause cause)
    {
        base.OnDisconnected(cause);
        SceneManager.LoadScene("MainMenuScene");
    }

    public override void OnPlayerEnteredRoom(Player newPlayer)
    {
        base.OnPlayerEnteredRoom(newPlayer);

        if (wm != null && wm.noMoreMinigames != null && wm.noMoreMinigames.activeSelf) wm.ShowLeaderboard();

        if (!PhotonNetwork.IsMasterClient) return;

        wm.PlayerEnteredParty();
    }

    public override void OnPlayerLeftRoom(Player otherPlayer)
    {
        base.OnPlayerLeftRoom(otherPlayer);

        if (wm != null && wm.noMoreMinigames != null && wm.noMoreMinigames.activeSelf) wm.ShowLeaderboard();

        if (!PhotonNetwork.IsMasterClient) return;

        wm.PlayerEnteredParty();
    }

    public override void OnRoomPropertiesUpdate(Hashtable changed)
    {
        if (changed.ContainsKey("modeToPlay"))
            RefreshNoMoreMinigames();
    }

    public override void OnPlayerPropertiesUpdate(Player target, Hashtable changed)
    {
        if (wm != null && wm.noMoreMinigames != null && wm.noMoreMinigames.activeSelf
    && changed.ContainsKey(PlayerScores.Key))
            wm.ShowLeaderboard();
    }
}
