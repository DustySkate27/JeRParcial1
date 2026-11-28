using JetBrains.Annotations;
using Photon.Pun;
using System.Collections.Generic;
using System.Security.Cryptography;
using TMPro;
using UnityEngine;

public class WaitManager : MonoBehaviourPun
{
    [SerializeField] private WaitingPhotonManager phWait;
    private List<string> possibleModes = new List<string> { "targetLaserMode", "parkourMode", "dodgeballMode" };

    [Header("Master Texts")]
    [SerializeField] private GameObject waitText;
    [SerializeField] private GameObject readyText;
    [SerializeField] public GameObject noMoreMinigames;

    [Header("Player Related")]
    [SerializeField] private List<GameObject> playerPrefabs;
    [SerializeField] private List<GameObject> playerSpawners;

    public bool transitionReady = false;

    public PlayerController SpawnPlayer(int ID)
    {
        GameObject currentPlayer = phWait.ReturnSpawnedObject(playerPrefabs[ID].name, playerSpawners[ID].transform.position, Quaternion.identity);
        PlayerController player = currentPlayer.GetComponent<PlayerController>();
        player.InitializeWait(phWait, this, ID);
        return player;
    }

    public void TransitionIsReady()
    {
        if(transitionReady && PhotonNetwork.IsMasterClient)
        {
            phWait.GameStartConfirmed();
        }
    }

    public string RandomSelection()
    {
        var props = PhotonNetwork.CurrentRoom.CustomProperties;
        var available = new List<string>();

        foreach (string s in possibleModes)
        {
            // Si la clave no existe, se considera disponible
            bool played = props.TryGetValue(s, out object v) && v is bool b && b;
            if (!played)
                available.Add(s);
        }

        if (available.Count == 0)
        {
            Debug.Log("No quedan modos disponibles");
            return null;
        }

        return available[Random.Range(0, available.Count)];
    }

    public void RoomReady()
    {
        waitText.SetActive(false);
        readyText.SetActive(true);
    }

    public void RoomNotReady()
    {
        waitText.SetActive(true);
        readyText.SetActive(false);
    }

    public void PlayerEnteredParty()
    {
        if (phWait.PlayerCount < 2)
        {
            transitionReady = false;
            RoomNotReady();
        }
        else
        {
            transitionReady = true;
            RoomReady();
        }
        
    }
}
