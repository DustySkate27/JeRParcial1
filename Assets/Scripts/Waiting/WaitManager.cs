using JetBrains.Annotations;
using Photon.Pun;
using System.Collections.Generic;
using System.Security.Cryptography;
using TMPro;
using UnityEngine;
using Photon.Realtime;

public class WaitManager : MonoBehaviourPun
{
    [SerializeField] private WaitingPhotonManager phWait;
    private List<string> possibleModes = new List<string> { "targetLaserMode", "parkourMode", "dodgeballMode" };

    [Header("Master Texts")]
    [SerializeField] private GameObject waitText;
    [SerializeField] private GameObject readyText;
    [SerializeField] public GameObject noMoreMinigames;
    [SerializeField] private TextMeshProUGUI leaderboardText;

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
            return null;
        }

        return available[Random.Range(0, available.Count)];
    }

    public void ShowLeaderboard()
    {
        if (leaderboardText == null) return;

        var players = new List<Player>(PhotonNetwork.PlayerList);

        // Más puntos primero; si empatan, por ActorNumber para que todos vean el mismo orden
        players.Sort((a, b) =>
        {
            int byScore = PlayerScores.Get(b).CompareTo(PlayerScores.Get(a));
            return byScore != 0 ? byScore : a.ActorNumber.CompareTo(b.ActorNumber);
        });

        var lines = new List<string>();
        int rank = 0;
        int lastScore = -1;

        for (int i = 0; i < players.Count; i++)
        {
            int score = PlayerScores.Get(players[i]);

            if (score != lastScore) rank = i + 1; // los empatados comparten posición
            lastScore = score;

            string line = $"{rank}. {players[i].NickName}  {score} pts";

            if (players[i].IsLocal)
                line = $"<color=#FFD700>{line}</color>";

            lines.Add(line);
        }

        leaderboardText.text = "<b>Leaderboard</b>\n" + string.Join("\n", lines);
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
