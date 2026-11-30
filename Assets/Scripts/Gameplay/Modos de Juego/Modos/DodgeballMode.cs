using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

public class DodgeballMode : MiniGameMode
{
    // ---- Estado común a todos los clientes ----
    private double startTime = -1;
    private bool ended;
    private PlayerController localPlayer;

    // ---- Solo Master ----
    private bool startSent;
    private bool endSent;
    private readonly List<int> eliminationOrder = new List<int>(); // ActorNumbers, el primero eliminado va primero
    private int[] endRanking;                                      // ranking final (todos lo guardan, por si cambia el Master)

    public DodgeballMode(GameManager gm) : base(gm) { }

    private bool IsRunning => startTime > 0 && PhotonNetwork.Time >= startTime && !ended;

    public override void Begin()
    {
        // Valores globales de PUN: la pelota viaja a 20 snapshots/seg
        PhotonNetwork.SendRate = 30;
        PhotonNetwork.SerializationRate = 20;

        if (gm.dodgeballResultsText != null) gm.dodgeballResultsText.text = "";
        if (gm.dodgeballCountdownText != null)
        {
            gm.dodgeballCountdownText.gameObject.SetActive(true);
            gm.dodgeballCountdownText.text = "Waiting for players...";
        }
    }

    // =====================================================================
    //  TICK
    // =====================================================================
    public override void Tick()
    {
        double now = PhotonNetwork.Time;

        if (PhotonNetwork.IsMasterClient) MasterTick(now);

        // Sin movimiento (ni agarrar/lanzar) hasta la largada, ni después de eliminado o del final
        PlayerController local = GetLocalPlayer();
        if (local != null)
            local.canMove = IsRunning && !local.IsEliminated;

        UpdateCountdownUI(now);
    }

    private void MasterTick(double now)
    {
        // El Master programa la largada cuando todos ya spawnearon
        if (startSent || gm.playersInMatch.Count < PhotonNetwork.CurrentRoom.PlayerCount) return;

        startSent = true;
        SpawnBalls();
        Send(RpcTarget.All, "start", now + gm.dodgeballCountdown);
    }

    private void UpdateCountdownUI(double now)
    {
        var txt = gm.dodgeballCountdownText;
        if (txt == null || startTime <= 0 || !txt.gameObject.activeSelf) return;

        double remaining = startTime - now;

        if (remaining > 0) txt.text = Mathf.CeilToInt((float)remaining).ToString();
        else if (remaining > -1) txt.text = "GO!";
        else txt.gameObject.SetActive(false);
    }

    private PlayerController GetLocalPlayer()
    {
        if (localPlayer != null) return localPlayer; // se revalida si el jugador se recreó

        foreach (var p in gm.playersInMatch.Values)
        {
            if (p != null && p.photonView.IsMine) { localPlayer = p; break; }
        }
        return localPlayer;
    }

    private PlayerController FindPlayerByActor(int actor)
    {
        foreach (var p in gm.playersInMatch.Values)
        {
            if (p != null && p.photonView.OwnerActorNr == actor) return p;
        }
        return null;
    }

    private DodgeballBall GetHeldBall(int actor)
    {
        foreach (DodgeballBall b in DodgeballBall.All)
        {
            if (b != null && b.State == DodgeballBall.BallState.Held && b.HolderActor == actor) return b;
        }
        return null;
    }

    // =====================================================================
    //  SPAWN DE PELOTAS (Master) - objetos de sala, el Master es su autoridad
    // =====================================================================
    private void SpawnBalls()
    {
        int players = PhotonNetwork.CurrentRoom.PlayerCount;
        int count = gm.dodgeballBallsPerPlayer;

        for (int id = 0; id < players && id < gm.dodgeballBallAnchors.Count; id++)
        {
            Transform anchor = gm.dodgeballBallAnchors[id];

            for (int i = 0; i < count; i++)
            {
                // Fila de pelotas a lo largo del eje "right" del anchor, centrada en él
                float offset = (i - (count - 1) * 0.5f) * gm.dodgeballBallSpacing;
                Vector3 pos = anchor.position + anchor.right * offset;

                gm.phMan.SpawnRoomObject(gm.dodgeballBallPrefab.name, pos, Quaternion.identity);
            }
        }
    }

    // =====================================================================
    //  INPUT LOCAL (lo llama PlayerController, solo el dueño)
    // =====================================================================

    /// <summary>F: agarra la pelota que estás mirando si está lo bastante cerca.</summary>
    public void LocalTryGrab()
    {
        if (!IsRunning) return;

        PlayerController me = GetLocalPlayer();
        Camera cam = CameraManager.Local;
        if (me == null || cam == null || me.IsEliminated) return;

        // Solo una pelota a la vez
        if (GetHeldBall(PhotonNetwork.LocalPlayer.ActorNumber) != null) return;

        // Mirar directamente la pelota (SphereCast = un poco de tolerancia de puntería)
        if (!Physics.SphereCast(cam.transform.position, gm.dodgeballGrabRadius, cam.transform.forward,
                out RaycastHit hit, gm.dodgeballGrabRange, gm.dodgeballBallMask, QueryTriggerInteraction.Collide))
            return;

        DodgeballBall ball = hit.collider.GetComponentInParent<DodgeballBall>();
        if (ball == null || ball.State != DodgeballBall.BallState.Idle) return;

        // Y estar a pocos centímetros de ella
        if (Vector3.Distance(me.transform.position, ball.transform.position) > gm.dodgeballGrabDistance) return;

        Send(RpcTarget.MasterClient, "grab", ball.photonView.ViewID);
    }

    /// <summary>Click izquierdo: lanza la pelota que tenés en la mano hacia donde mira la cámara.</summary>
    public void LocalTryThrow()
    {
        if (!IsRunning) return;

        Camera cam = CameraManager.Local;
        if (cam == null) return;

        if (GetHeldBall(PhotonNetwork.LocalPlayer.ActorNumber) == null) return;

        Send(RpcTarget.MasterClient, "throw", cam.transform.forward);
    }

    // =====================================================================
    //  MENSAJES
    // =====================================================================
    public override void OnMessage(string id, object[] args, PhotonMessageInfo info)
    {
        switch (id)
        {
            case "start": // args[0] = tiempo de servidor de la largada
                startTime = (double)args[0];
                startSent = true; // todos lo recuerdan: si cambia el Master, el nuevo no vuelve a largar ni a spawnear pelotas
                break;

            case "grab": // solo Master. args[0] = viewID de la pelota
                if (PhotonNetwork.IsMasterClient) HandleGrab((int)args[0], info.Sender.ActorNumber);
                break;

            case "throw": // solo Master. args[0] = dirección
                if (PhotonNetwork.IsMasterClient) HandleThrow((Vector3)args[0], info.Sender.ActorNumber);
                break;

            case "eliminated": // args[0] = ActorNumber
                HandleEliminated((int)args[0]);
                break;

            case "end": // [actor1ro, actor2do, ...] ranking final enviado por el Master
                HandleEnd(args);
                break;
        }
    }

    // ---- Master: valida y ejecuta ----
    private void HandleGrab(int viewId, int actor)
    {
        if (!IsRunning || eliminationOrder.Contains(actor)) return;
        if (GetHeldBall(actor) != null) return;

        PhotonView pv = PhotonView.Find(viewId);
        DodgeballBall ball = pv != null ? pv.GetComponent<DodgeballBall>() : null;
        if (ball == null || ball.State != DodgeballBall.BallState.Idle) return; // otro se la ganó

        PlayerController p = FindPlayerByActor(actor);
        if (p == null) return;

        // +1 m de tolerancia por la latencia del jugador
        if (Vector3.Distance(p.transform.position, ball.transform.position) > gm.dodgeballGrabDistance + 1f) return;

        ball.MasterGrab(actor);
    }

    private void HandleThrow(Vector3 dir, int actor)
    {
        if (!IsRunning || eliminationOrder.Contains(actor)) return;

        DodgeballBall ball = GetHeldBall(actor);
        if (ball == null) return;

        if (dir.sqrMagnitude < 0.01f)
        {
            PlayerController p = FindPlayerByActor(actor);
            dir = p != null ? p.transform.forward : Vector3.forward;
        }

        ball.MasterThrow(dir, gm.dodgeballThrowSpeed);
    }

    /// <summary>La llama la pelota (solo Master) cuando un lanzamiento golpea a un jugador antes de tocar el suelo.</summary>
    public void MasterBallHitPlayer(int victimActor)
    {
        if (!IsRunning) return;
        MasterEliminate(victimActor);
    }

    private void MasterEliminate(int actor)
    {
        if (endSent || eliminationOrder.Contains(actor)) return;

        eliminationOrder.Add(actor);

        // Si tenía una pelota en la mano, se le cae
        DodgeballBall held = GetHeldBall(actor);
        if (held != null) held.MasterRelease(held.transform.position, Vector3.zero, false);

        Send(RpcTarget.All, "eliminated", actor);
        CheckEnd();
    }

    private void CheckEnd()
    {
        if (endSent) return;

        int survivor = -1;
        int alive = 0;
        foreach (Player p in PhotonNetwork.PlayerList)
        {
            if (eliminationOrder.Contains(p.ActorNumber)) continue;
            alive++;
            survivor = p.ActorNumber;
        }

        if (alive > 1) return;

        endSent = true;

        // Ranking: el último en pie primero, después el resto en orden inverso de eliminación
        var ranking = new List<object>();
        if (alive == 1) ranking.Add(survivor);
        for (int i = eliminationOrder.Count - 1; i >= 0; i--) ranking.Add(eliminationOrder[i]);

        Send(RpcTarget.All, "end", ranking.ToArray());
    }

    public override void OnPlayerLeft(Player player)
    {
        if (!PhotonNetwork.IsMasterClient || startTime <= 0 || ended) return;

        // Quien abandona cuenta como eliminado
        MasterEliminate(player.ActorNumber);
    }

    // ---- Reconexión: estado que el Master le manda a quien vuelve ----
    public override object[] GetSyncState()
    {
        return new object[] { startTime, eliminationOrder.ToArray(), endRanking ?? new int[0] };
    }

    public override void ApplySyncState(object[] state)
    {
        if (state == null || state.Length < 3) return;

        double t = (double)state[0];
        if (t > 0) { startTime = t; startSent = true; }

        // Los objetos de los jugadores se recrearon al volver: se reaplican las eliminaciones
        foreach (int actor in (int[])state[1])
            HandleEliminated(actor);

        // La partida terminó mientras no estaba: se le muestran los resultados
        int[] rank = (int[])state[2];
        if (rank.Length > 0 && !ended)
        {
            var args = new object[rank.Length];
            for (int i = 0; i < rank.Length; i++) args[i] = rank[i];
            HandleEnd(args);
        }
    }

    // ---- Todos los clientes ----
    private void HandleEliminated(int actor)
    {
        // Todos llevan el registro (por si el Master se cae y otro lo reemplaza)
        if (!eliminationOrder.Contains(actor)) eliminationOrder.Add(actor);

        FindPlayerByActor(actor)?.SetEliminated(gm.dodgeballSpectatorPoint);
    }

    private void HandleEnd(object[] args)
    {
        if (ended) return;
        ended = true;

        var ranking = new List<int>();
        foreach (object o in args) ranking.Add((int)o);

        endSent = true;
        endRanking = ranking.ToArray();

        ShowResults(ranking);
    }

    // =====================================================================
    //  RESULTADOS
    // =====================================================================
    private void ShowResults(List<int> ranking)
    {
        var lines = new List<string>();

        for (int i = 0; i < ranking.Count; i++)
        {
            int actorNumber = ranking[i];
            int position = i + 1;
            int points = gm.dodgeballPoints[Mathf.Min(i, gm.dodgeballPoints.Length - 1)];

            Player p = PhotonNetwork.CurrentRoom.GetPlayer(actorNumber);
            string nick = p != null ? p.NickName : $"Player {actorNumber}";

            string line = $"{position}. {nick}  +{points}";

            bool isLocal = actorNumber == PhotonNetwork.LocalPlayer.ActorNumber;
            if (isLocal)
            {
                line = $"<color=#FFD700>{line}</color>";

                int total = PhotonNetwork.LocalPlayer.CustomProperties.TryGetValue("points", out object cur) && cur is int c ? c : 0;
                PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { "points", total + points } });

                if (position == 1)
                    PlayerDataManager.Instance.AddWin(MiniGame.Minigame3);
            }

            lines.Add(line);
        }

        if (gm.dodgeballResultsText != null)
            gm.dodgeballResultsText.text = "<b>Results</b>\n" + string.Join("\n", lines);

        if (PhotonNetwork.IsMasterClient)
            gm.StartCoroutine(ReturnToWaitingScene());
    }

    private IEnumerator ReturnToWaitingScene()
    {
        yield return new WaitForSeconds(gm.dodgeballReturnDelay);

        PhotonNetwork.AutomaticallySyncScene = true;
        PhotonNetwork.LoadLevel("WaitingScene");
    }
}