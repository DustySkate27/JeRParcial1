using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

public class LaserMode : MiniGameMode
{
    // ActorNumber -> cantidad de tiros que acertó
    private readonly Dictionary<int, int> hits = new Dictionary<int, int>();

    private float timer;
    private bool endSent; // Solo Master: ya mandó el mensaje de fin
    private bool ended;   // Este cliente ya mostró los resultados

    private PlayerController localPlayer;

    public LaserMode(GameManager gm) : base(gm) { }

    public override void Begin()
    {
        gm.laserResultsText.text = "";
    }

    public override void Tick()
    {
        // Terminó la partida: el jugador local queda congelado (también si murió y se recreó)
        if (ended)
        {
            PlayerController local = GetLocalPlayer();
            if (local != null) local.canMove = false;
            return;
        }

        if (endSent) return;

        timer += Time.deltaTime;

        // Solo el Master decide cuándo termina la partida
        if (PhotonNetwork.IsMasterClient && timer >= gm.laserDuration)
        {
            FinishMatch();
        }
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

    // Lo llama PlayerController (solo el dueño) cuando su láser le da a otro jugador
    public void LocalPlayerHit()
    {
        if (ended) return;

        Send(RpcTarget.All, "hit", PhotonNetwork.LocalPlayer.ActorNumber);
    }

    public override void OnMessage(string id, object[] args, PhotonMessageInfo info)
    {
        switch (id)
        {
            case "hit": // args[0] = ActorNumber del que disparó
                if (ended) return;
                int shooter = (int)args[0];
                hits[shooter] = GetHits(shooter) + 1;
                break;

            case "end": // [actor0, tiros0, actor1, tiros1, ...] enviado por el Master
                if (ended) return;
                ended = true;

                var entries = new List<KeyValuePair<int, int>>();
                for (int i = 0; i + 1 < args.Length; i += 2)
                {
                    entries.Add(new KeyValuePair<int, int>((int)args[i], (int)args[i + 1]));
                }
                ShowResults(entries);
                break;
        }
    }

    private int GetHits(int actorNumber)
    {
        return hits.TryGetValue(actorNumber, out int value) ? value : 0;
    }

    // Solo Master: manda la tabla final para que todos vean exactamente lo mismo
    private void FinishMatch()
    {
        endSent = true;

        var data = new List<object>();
        foreach (Player p in PhotonNetwork.PlayerList)
        {
            data.Add(p.ActorNumber);
            data.Add(GetHits(p.ActorNumber));
        }

        Send(RpcTarget.All, "end", data.ToArray());
    }

    private void ShowResults(List<KeyValuePair<int, int>> entries)
    {
        // Más tiros primero. Si empatan, por ActorNumber para que todos vean el mismo orden
        entries.Sort((a, b) => b.Value != a.Value ? b.Value.CompareTo(a.Value) : a.Key.CompareTo(b.Key));

        var lines = new List<string>();
        int lastHits = -1;
        int lastPoints = 0;

        for (int i = 0; i < entries.Count; i++)
        {
            int actorNumber = entries[i].Key;
            int playerHits = entries[i].Value;
            int position = i + 1;

            // Los empatados en tiros reciben los mismos puntos
            int points;
            if (i > 0 && playerHits == lastHits)
            {
                points = lastPoints;
            }
            else
            {
                points = gm.laserPoints[Mathf.Min(i, gm.laserPoints.Length - 1)];
            }
            lastHits = playerHits;
            lastPoints = points;

            Player p = PhotonNetwork.CurrentRoom.GetPlayer(actorNumber);
            string nick = p != null ? p.NickName : $"Player {actorNumber}";

            string line = $"{position}. {nick}  {playerHits} hits  +{points}";

            // Resalta tu propia línea (TMP soporta rich text)
            bool isLocal = actorNumber == PhotonNetwork.LocalPlayer.ActorNumber;
            if (isLocal)
                line = $"<color=#FFD700>{line}</color>";

            lines.Add(line);

            if (isLocal)
            {
                int total = PhotonNetwork.LocalPlayer.CustomProperties.TryGetValue("points", out object cur) && cur is int c ? c : 0;
                PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { "points", total + points } });

                // Gana quien tiene más tiros (con al menos uno)
                if (playerHits == entries[0].Value && playerHits > 0)
                    PlayerDataManager.Instance.AddWin(MiniGame.Laser);
            }
        }

        gm.laserResultsText.text = "<b>Results</b>\n" + string.Join("\n", lines);

        if (PhotonNetwork.IsMasterClient)
        {
            gm.StartCoroutine(ReturnToWaitingScene());
        }
    }

    private IEnumerator ReturnToWaitingScene()
    {
        yield return new WaitForSeconds(gm.laserReturnDelay);

        PhotonNetwork.AutomaticallySyncScene = true;
        PhotonNetwork.LoadLevel("WaitingScene");
    }
}