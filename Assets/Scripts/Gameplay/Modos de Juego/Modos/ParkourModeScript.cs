using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

public class ParkourMode : MiniGameMode
{
    private double startTime = -1;
    private bool localFinished;

    // Solo Master
    private bool raceScheduled;
    private bool returning;
    private readonly List<int> finishOrder = new List<int>(); // ActorNumbers

    private readonly List<string> resultLines = new List<string>();
    private PlayerController localPlayer;

    public ParkourMode(GameManager gm) : base(gm) { }

    public override void Begin()
    {
        gm.parkourResultsText.text = "";
        gm.parkourCountdownText.gameObject.SetActive(true);
        gm.parkourCountdownText.text = "Waiting for players...";
    }

    public override void Tick()
    {
        double now = PhotonNetwork.Time;

        // El Master programa la largada cuando todos ya spawnearon
        if (PhotonNetwork.IsMasterClient && !raceScheduled &&
            gm.playersInMatch.Count >= PhotonNetwork.CurrentRoom.PlayerCount)
        {
            raceScheduled = true;
            Send(RpcTarget.All, "start", now + gm.parkourCountdown);
        }

        // Se mueve solo si la carrera largó y todavía no llegó a la meta
        bool raceStarted = startTime > 0 && now >= startTime;
        PlayerController local = GetLocalPlayer();
        if (local != null)
            local.canMove = raceStarted && !localFinished;

        UpdateCountdownUI(now);
    }

    private PlayerController GetLocalPlayer()
    {
        if (localPlayer != null) return localPlayer; // se revalida si el jugador murió y se recreó

        foreach (var p in gm.playersInMatch.Values)
        {
            if (p != null && p.photonView.IsMine) { localPlayer = p; break; }
        }
        return localPlayer;
    }

    private void UpdateCountdownUI(double now)
    {
        if (startTime <= 0) return;

        double remaining = startTime - now;
        var txt = gm.parkourCountdownText;

        if (remaining > 0)
            txt.text = Mathf.CeilToInt((float)remaining).ToString();
        else if (remaining > -1)
            txt.text = "GO!";
        else
            txt.gameObject.SetActive(false);
    }

    // Lo llama PlayerController (solo el dueño) al tocar la meta
    public void LocalPlayerReachedGoal()
    {
        if (localFinished) return;
        if (startTime <= 0 || PhotonNetwork.Time < startTime) return;

        localFinished = true;
        Send(RpcTarget.MasterClient, "finish", PhotonNetwork.LocalPlayer.ActorNumber);
    }

    public override void OnMessage(string id, object[] args, PhotonMessageInfo info)
    {
        switch (id)
        {
            case "start":
                startTime = (double)args[0];
                raceScheduled = true; // todos lo recuerdan: si cambia el Master, el nuevo no vuelve a largar
                break;

            case "finish": // solo llega al Master
                HandleFinish((int)args[0], info);
                break;

            case "announce":
                HandleAnnounce((int)args[0], (int)args[1], (int)args[2], (float)args[3]);
                break;
        }
    }

    private void HandleFinish(int actorNumber, PhotonMessageInfo info)
    {
        if (finishOrder.Contains(actorNumber)) return;

        finishOrder.Add(actorNumber);

        int position = finishOrder.Count;
        int points = gm.parkourPoints[Mathf.Min(position - 1, gm.parkourPoints.Length - 1)];
        float raceTime = (float)(info.SentServerTime - startTime);

        Send(RpcTarget.All, "announce", actorNumber, position, points, raceTime);

        CheckRaceOver();
    }

    private void HandleAnnounce(int actorNumber, int position, int points, float raceTime)
    {
        // Todos llevan el orden de llegada (por si el Master se cae y otro lo reemplaza)
        if (!finishOrder.Contains(actorNumber)) finishOrder.Add(actorNumber);

        Player p = PhotonNetwork.CurrentRoom.GetPlayer(actorNumber);
        string nick = p != null ? p.NickName : $"Player {actorNumber}";

        string line = $"{position}. {nick}  +{points}  ({raceTime:F2}s)";

        // Resalta tu propia llegada (TMP soporta rich text)
        if (actorNumber == PhotonNetwork.LocalPlayer.ActorNumber)
            line = $"<color=#FFD700>{line}</color>";

        resultLines.Add(line);
        gm.parkourResultsText.text = "<b>Arrival order</b>\n" + string.Join("\n", resultLines);

        if (actorNumber == PhotonNetwork.LocalPlayer.ActorNumber)
        {
            int total = PhotonNetwork.LocalPlayer.CustomProperties.TryGetValue("points", out object cur) && cur is int c ? c : 0;
            PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { "points", total + points } });

            if (position == 1)
                PlayerDataManager.Instance.AddWin(MiniGame.Parkour);
        }
    }

    // Estado que el Master le manda a quien vuelve tras una desconexión
    public override object[] GetSyncState() => new object[] { startTime };

    public override void ApplySyncState(object[] state)
    {
        if (state == null || state.Length == 0) return;

        double t = (double)state[0];
        if (t > 0) startTime = t;
    }

    public override void OnPlayerLeft(Player player)
    {
        CheckRaceOver();
    }

    private void CheckRaceOver()
    {
        if (!PhotonNetwork.IsMasterClient || returning) return;

        foreach (Player p in PhotonNetwork.PlayerList)
        {
            if (!finishOrder.Contains(p.ActorNumber)) return; // falta alguien
        }

        returning = true;
        gm.StartCoroutine(ReturnToWaitingScene());
    }

    private IEnumerator ReturnToWaitingScene()
    {
        yield return new WaitForSeconds(gm.parkourReturnDelay);

        PhotonNetwork.AutomaticallySyncScene = true;
        PhotonNetwork.LoadLevel("WaitingScene");
    }
}