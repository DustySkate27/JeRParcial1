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

    // Lo usa PlayerController cuando Photon le recrea el pato propio tras una reconexión
    public void SetLocalPlayer(PlayerController player)
    {
        localPlayer = player;
        RefreshNoMoreMinigames();
    }

    private void RefreshNoMoreMinigames()
    {
        string mode = PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue("modeToPlay", out object v)
            ? v as string : null;

        bool noMore = string.IsNullOrEmpty(mode);
        wm.noMoreMinigames.SetActive(noMore);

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
        PhotonNetwork.LeaveRoom(false);               // false = salir de verdad (no quedar inactivo esperando volver)
    }

    public override void OnLeftRoom()
    {
        base.OnLeftRoom();
        PhotonNetwork.Disconnect();                   // el menú vuelve a conectar solo (ConnectUsingSettings en Awake)
    }

    public override void OnDisconnected(DisconnectCause cause)
    {
        base.OnDisconnected(cause);

        // Si ReconnectManager se encarga (reintento en curso o vuelta al menú), no se cambia de escena acá
        if (ReconnectManager.HandlesDisconnect(cause)) return;

        SceneManager.LoadScene("MainMenuScene");
    }

    #region Reconexión

    // Solo se ejecuta al VOLVER tras una desconexión: la escena ya estaba cargada,
    // así que el OnJoinedRoom normal (el del menú) no pasa por acá.
    public override void OnJoinedRoom()
    {
        base.OnJoinedRoom();
        StartCoroutine(RestoreAfterRejoin());
    }

    private System.Collections.IEnumerator RestoreAfterRejoin()
    {
        // Photon recrea los objetos de la sala (incluido el pato propio) poco después de entrar
        yield return new WaitForSecondsRealtime(1.5f);

        // Si por algún motivo el pato propio no volvió, se spawnea uno nuevo
        if (!HasLocalPlayerObject())
        {
            localPlayer = wm.SpawnPlayer(GetPlayerID());
        }

        RefreshNoMoreMinigames();
        wm.PlayerEnteredParty();
    }

    private bool HasLocalPlayerObject()
    {
        foreach (PlayerController p in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
        {
            if (p.photonView.IsMine) return true;
        }
        return false;
    }

    #endregion

    public override void OnPlayerEnteredRoom(Player newPlayer)
    {
        base.OnPlayerEnteredRoom(newPlayer);

        // También se llama cuando un jugador VUELVE tras una desconexión: reaparece en la tabla
        if (wm.noMoreMinigames.activeSelf) wm.ShowLeaderboard();

        if (!PhotonNetwork.IsMasterClient) return;

        wm.PlayerEnteredParty();
    }

    public override void OnPlayerLeftRoom(Player otherPlayer)
    {
        base.OnPlayerLeftRoom(otherPlayer);

        // Con PlayerTtl se llama DOS veces: al caerse la conexión (puede volver) y al vencerse el tiempo
        bool leftForGood = !PhotonNetwork.CurrentRoom.Players.ContainsKey(otherPlayer.ActorNumber);

        // Los jugadores inactivos no se muestran en la tabla; si vuelven, reaparecen
        if (wm.noMoreMinigames.activeSelf) wm.ShowLeaderboard();

        if (!PhotonNetwork.IsMasterClient) return;

        // Como los objetos no se destruyen al desconectarse, se limpian cuando se fue definitivamente
        if (leftForGood)
            PhotonNetwork.DestroyPlayerObjects(otherPlayer);

        wm.PlayerEnteredParty();
    }

    public override void OnRoomPropertiesUpdate(Hashtable changed)
    {
        if (changed.ContainsKey("modeToPlay"))
            RefreshNoMoreMinigames();
    }

    public override void OnPlayerPropertiesUpdate(Player target, Hashtable changed)
    {
        if (changed.ContainsKey(PlayerScores.Key) && wm.noMoreMinigames.activeSelf)
            wm.ShowLeaderboard();
    }
}