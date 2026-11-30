using Photon.Pun;
using Photon.Realtime;
using System;
using System.Security.Cryptography;
using ExitGames.Client.Photon;
using UnityEngine;
using UnityEngine.SceneManagement;
using static UnityEngine.Rendering.DebugUI;
using Unity.VisualScripting;

public class GameplayPhotonManager : MonoBehaviourPunCallbacks
{
    [SerializeField] private GameManager gm;
    public int PlayerCount => AmountOfPlayers();

    private void Start()
    {
        gm.phMan = this;
        InitializeMatch();
    }

    private void InitializeMatch()
    {
        string roomName = PhotonNetwork.CurrentRoom.Name;
        int playerCount = PhotonNetwork.CurrentRoom.PlayerCount;

        if (playerCount <= PhotonNetwork.CurrentRoom.MaxPlayers)
        {
            if (PhotonNetwork.IsMasterClient)
            {
                PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue("modeToPlay", out object value);
                gm.modeToPlay = (string)value;
                gm.SpawnPlayer(GetPlayerID());
                gm.InitializeMode();
                gm.StartMatch();
                gm.currentTime = 0;
                PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable { { "matchStarted", true } });
            }
            else
            {
                PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue("modeToPlay", out object value);
                gm.modeToPlay = (string)value;
                gm.SpawnPlayer(GetPlayerID());
                gm.InitializeMode();
            }
        }
        else
        {
            PhotonNetwork.Disconnect();
            SceneManager.LoadScene("MainMenuScene");
        }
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

    public void SpawnObject(string name, Vector3 position, Quaternion rotation)
    {
        PhotonNetwork.Instantiate(name, position, rotation, group: 0);
    }

    public GameObject ReturnSpawnedObject(string name, Vector3 position, Quaternion rotation)
    {
        return PhotonNetwork.Instantiate(name, position, rotation, group: 0);
    }

    public void SpawnRoomObject(string name, Vector3 position, Quaternion rotation)
    {
        PhotonNetwork.InstantiateRoomObject(name, position, rotation, group: 0);
    }

    public GameObject ReturnSpawnedRoomObject(string name, Vector3 position, Quaternion rotation)
    {
        return PhotonNetwork.InstantiateRoomObject(name, position, rotation, group: 0);
    }

    public void DestroyObject(GameObject obj)
    {
        PhotonNetwork.Destroy(obj);
    }

    private int AmountOfPlayers()
    {
        return PhotonNetwork.CurrentRoom.PlayerCount;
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
            gm.SpawnPlayer(GetPlayerID());
        }

        // Los objetos fueron recreados: se vuelve a armar la lista de jugadores de la partida
        gm.RebuildPlayersInMatch();

        // Y recién ahora se pide al Master el estado del minijuego (así los jugadores ya existen para aplicarlo)
        gm.RequestModeSync();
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

    public override void OnPlayerLeftRoom(Player otherPlayer)
    {
        base.OnPlayerLeftRoom(otherPlayer);

        // Con PlayerTtl este callback se llama DOS veces: cuando se cae la conexión (el jugador queda
        // inactivo y puede volver) y cuando se vence el tiempo o sale de verdad.
        bool leftForGood = !PhotonNetwork.CurrentRoom.Players.ContainsKey(otherPlayer.ActorNumber);

        if (otherPlayer == PhotonNetwork.MasterClient || PhotonNetwork.MasterClient == null)
        {
            gm.photonView.RPC(nameof(gm.PauseGameRPC), RpcTarget.All);
        }

        // Todavía puede volver: no se lo saca de la partida
        if (!leftForGood) return;

        gm.CurrentMode?.OnPlayerLeft(otherPlayer);

        int leftID = otherPlayer.ActorNumber - 1;

        if (PhotonNetwork.IsMasterClient)
        {
            if (gm.playersInMatch.ContainsKey(leftID))
            {
                gm.photonView.RPC(nameof(gm.UnregisterPlayer), RpcTarget.All, leftID);
            }

            // Como los objetos no se destruyen al desconectarse, se limpian cuando se fue definitivamente
            PhotonNetwork.DestroyPlayerObjects(otherPlayer);

            if (PlayerCount < 2)
            {
                PhotonNetwork.AutomaticallySyncScene = true;
                PhotonNetwork.LoadLevel("WaitingScene");
            }
        }
    }

    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        base.OnMasterClientSwitched(newMasterClient);

        gm.photonView.RPC(nameof(gm.UnpauseGameRPC), RpcTarget.All);
    }

    public override void OnPlayerEnteredRoom(Player newPlayer)
    {
        base.OnPlayerEnteredRoom(newPlayer);
    }

    public override void OnDisconnected(DisconnectCause cause)
    {
        base.OnDisconnected(cause);

        // Si ReconnectManager se encarga (reintento en curso o vuelta al menú), no se cambia de escena acá
        if (ReconnectManager.HandlesDisconnect(cause)) return;

        SceneManager.LoadScene("MainMenuScene");
    }
}