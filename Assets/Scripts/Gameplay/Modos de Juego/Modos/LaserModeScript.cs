using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

public class LaserModeScript : MiniGameMode
{
    private struct Claim { public int actor; public double time; }
    private struct SharedInfo { public LaserTargetKind kind; public int slot; }
    private struct Respawn { public double time; public LaserTargetKind kind; public int slot; }

    // ---- Estado común a todos los clientes ----
    private double startTime = -1;
    private bool ended;
    private readonly Dictionary<int, int> scores = new Dictionary<int, int>();   // ActorNumber -> puntos
    private readonly Dictionary<int, LaserTarget> sharedTargets = new Dictionary<int, LaserTarget>();
    private PlayerController localPlayer;

    // ---- Dianas privadas (solo local) ----
    private LaserTarget[] privateSlots;
    private readonly List<double> privateRespawns = new List<double>();
    private bool localInit;

    // ---- Solo Master ----
    private bool startSent;
    private bool sharedInit;
    private bool endSent;
    private int nextTargetId = 1;
    private int lastExclusiveSlot = -1;
    private readonly Dictionary<int, SharedInfo> masterShared = new Dictionary<int, SharedInfo>();
    private readonly Dictionary<int, List<Claim>> pendingClaims = new Dictionary<int, List<Claim>>();
    private readonly Dictionary<int, double> claimDeadlines = new Dictionary<int, double>();
    private readonly List<Respawn> respawns = new List<Respawn>();

    public LaserModeScript(GameManager gm) : base(gm) { }

    public override void Begin()
    {
        privateSlots = new LaserTarget[gm.laserPrivateSpawns.Count];

        if (gm.laserResultsText != null) gm.laserResultsText.text = "";
        UpdateScoreUI();
    }

    // =====================================================================
    //  TICK
    // =====================================================================
    public override void Tick()
    {
        double now = PhotonNetwork.Time;

        if (ended)
        {
            PlayerController l = GetLocalPlayer();
            if (l != null) l.canMove = false;
            return;
        }

        // El Master programa la largada cuando todos ya spawnearon
        if (PhotonNetwork.IsMasterClient && !startSent &&
            gm.playersInMatch.Count >= PhotonNetwork.CurrentRoom.PlayerCount)
        {
            startSent = true;
            Send(RpcTarget.All, "start", now + gm.laserCountdown);
        }

        bool running = startTime > 0 && now >= startTime;

        // Sin movimiento (ni disparo) hasta la largada
        PlayerController local = GetLocalPlayer();
        if (local != null) local.canMove = running;

        UpdateTimerUI(now);

        if (!running) return;

        // Dianas privadas: cada cliente las maneja solo
        if (!localInit)
        {
            localInit = true;
            for (int i = 0; i < gm.laserPrivateMax; i++) SpawnPrivate();
        }
        ProcessPrivateRespawns(now);

        if (PhotonNetwork.IsMasterClient) MasterTick(now);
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

    private void UpdateTimerUI(double now)
    {
        if (gm.laserTimerText == null) return;

        if (startTime <= 0)
        {
            gm.laserTimerText.text = "Waiting for players...";
            return;
        }

        double toStart = startTime - now;
        if (toStart > 0)
        {
            gm.laserTimerText.text = Mathf.CeilToInt((float)toStart).ToString();
            return;
        }

        double remaining = startTime + gm.laserDuration - now;
        gm.laserTimerText.text = Mathf.Max(0, Mathf.CeilToInt((float)remaining)).ToString();
    }

    private void UpdateScoreUI()
    {
        if (gm.laserScoreText == null) return;
        gm.laserScoreText.text = $"Score: {GetScore(PhotonNetwork.LocalPlayer.ActorNumber)}";
    }

    private int GetScore(int actor)
    {
        return scores.TryGetValue(actor, out int v) ? v : 0;
    }

    // =====================================================================
    //  DISPARO (solo el cliente dueño)
    // =====================================================================

    /// <summary>
    /// Lanza el rayo desde la cámara, procesa el impacto y devuelve el punto final
    /// hasta donde se dibuja el láser visual.
    /// </summary>
    public Vector3 LocalShoot(Vector3 origin, Vector3 dir)
    {
        Vector3 end = origin + dir * gm.laserRange;
        int mask = gm.laserTargetMask.value | gm.laserObstacleMask.value;

        if (Physics.Raycast(origin, dir, out RaycastHit hit, gm.laserRange, mask, QueryTriggerInteraction.Collide))
        {
            end = hit.point;

            bool isTarget = (gm.laserTargetMask.value & (1 << hit.collider.gameObject.layer)) != 0;
            if (isTarget && !ended)
            {
                LaserTarget t = hit.collider.GetComponentInParent<LaserTarget>();
                if (t != null) HandleLocalHit(t);
            }
        }

        return end;
    }

    private void HandleLocalHit(LaserTarget t)
    {
        if (t.Consumed) return;

        if (t.Kind == LaserTargetKind.Private)
        {
            t.Consumed = true;
            privateSlots[t.SlotIndex] = null;
            Object.Destroy(t.gameObject);
            privateRespawns.Add(PhotonNetwork.Time + gm.laserPrivateRespawn);

            // A todos, para que todos lleven la misma tabla de puntos
            Send(RpcTarget.All, "private", PhotonNetwork.LocalPlayer.ActorNumber, gm.laserPrivatePoints);
        }
        else
        {
            // Compartida: no se destruye acá, el Master decide quién la ganó
            Send(RpcTarget.MasterClient, "claim", t.Id);
        }
    }

    // =====================================================================
    //  DIANAS PRIVADAS
    // =====================================================================
    private void SpawnPrivate()
    {
        GameObject prefab = GetPrivatePrefab();
        if (prefab == null) return;

        var free = new List<int>();
        for (int i = 0; i < privateSlots.Length; i++)
            if (privateSlots[i] == null) free.Add(i);

        if (free.Count == 0) return;

        int slot = free[Random.Range(0, free.Count)];
        privateSlots[slot] = CreateTarget(prefab, gm.laserPrivateSpawns[slot],
                                          LaserTargetKind.Private, 0, slot);
    }

    // El prefab depende de qué jugador sos (mismo ID que usa playerPrefabs)
    private GameObject GetPrivatePrefab()
    {
        if (gm.laserPrivatePrefabs == null || gm.laserPrivatePrefabs.Count == 0) return null;

        PlayerController local = GetLocalPlayer();
        int id = local != null ? local.ID : 0;

        return gm.laserPrivatePrefabs[Mathf.Clamp(id, 0, gm.laserPrivatePrefabs.Count - 1)];
    }

    private void ProcessPrivateRespawns(double now)
    {
        for (int i = privateRespawns.Count - 1; i >= 0; i--)
        {
            if (privateRespawns[i] > now) continue;

            privateRespawns.RemoveAt(i);
            SpawnPrivate();
        }
    }

    private LaserTarget CreateTarget(GameObject prefab, Transform spawn, LaserTargetKind kind, int id, int slot)
    {
        GameObject go = Object.Instantiate(prefab, spawn.position, spawn.rotation);
        LaserTarget t = go.GetComponent<LaserTarget>();
        if (t == null) t = go.AddComponent<LaserTarget>();
        t.Setup(kind, id, slot);
        return t;
    }

    // =====================================================================
    //  MASTER: spawn, desempate y fin
    // =====================================================================
    private void MasterTick(double now)
    {
        if (endSent) return;

        // Dianas compartidas iniciales
        if (!sharedInit)
        {
            sharedInit = true;
            for (int i = 0; i < gm.laserGenericSpawns.Count; i++)
                MasterSpawn(LaserTargetKind.Generic, i);
            MasterSpawn(LaserTargetKind.Exclusive, -1);
        }

        ResolveClaims(now);

        // Reapariciones pendientes
        for (int i = respawns.Count - 1; i >= 0; i--)
        {
            if (respawns[i].time > now) continue;

            Respawn r = respawns[i];
            respawns.RemoveAt(i);
            MasterSpawn(r.kind, r.slot);
        }

        if (now >= startTime + gm.laserDuration)
            FinishMatch();
    }

    private void MasterSpawn(LaserTargetKind kind, int slot)
    {
        if (kind == LaserTargetKind.Exclusive)
        {
            slot = PickExclusiveSlot();
            if (slot < 0) return;
        }
        else if (slot < 0 || slot >= gm.laserGenericSpawns.Count)
        {
            return;
        }

        int id = nextTargetId++;
        masterShared[id] = new SharedInfo { kind = kind, slot = slot };
        Send(RpcTarget.All, "spawn", (int)kind, slot, id);
    }

    private int PickExclusiveSlot()
    {
        int count = gm.laserExclusiveSpawns.Count;
        if (count == 0) return -1;
        if (count == 1) return 0;

        int r;
        do { r = Random.Range(0, count); } while (r == lastExclusiveSlot); // no repite la última posición
        lastExclusiveSlot = r;
        return r;
    }

    private void HandleClaim(int targetId, PhotonMessageInfo info)
    {
        if (endSent || !masterShared.ContainsKey(targetId)) return; // ya resuelta o inexistente

        if (!pendingClaims.TryGetValue(targetId, out List<Claim> list))
        {
            list = new List<Claim>();
            pendingClaims[targetId] = list;
            claimDeadlines[targetId] = PhotonNetwork.Time + gm.laserTieWindow; // abre la ventana de desempate
        }

        int actor = info.Sender.ActorNumber;
        if (list.Exists(c => c.actor == actor)) return;

        list.Add(new Claim { actor = actor, time = info.SentServerTime });
    }

    private void ResolveClaims(double now)
    {
        List<int> due = null;
        foreach (var kv in claimDeadlines)
        {
            if (kv.Value <= now)
            {
                if (due == null) due = new List<int>();
                due.Add(kv.Key);
            }
        }
        if (due == null) return;

        foreach (int id in due)
        {
            List<Claim> list = pendingClaims[id];
            pendingClaims.Remove(id);
            claimDeadlines.Remove(id);

            // Gana el mensaje enviado primero (reloj del servidor). Si empatan, el menor ActorNumber
            Claim best = list[0];
            foreach (Claim c in list)
            {
                if (c.time < best.time || (c.time == best.time && c.actor < best.actor))
                    best = c;
            }

            SharedInfo info = masterShared[id];
            masterShared.Remove(id);

            bool exclusive = info.kind == LaserTargetKind.Exclusive;
            int points = exclusive ? gm.laserExclusivePoints : gm.laserGenericPoints;

            Send(RpcTarget.All, "resolved", id, best.actor, points);

            respawns.Add(new Respawn
            {
                time = now + (exclusive ? gm.laserExclusiveRespawn : gm.laserGenericRespawn),
                kind = info.kind,
                slot = exclusive ? -1 : info.slot
            });
        }
    }

    private void FinishMatch()
    {
        endSent = true;

        var data = new List<object>();
        foreach (Player p in PhotonNetwork.PlayerList)
        {
            data.Add(p.ActorNumber);
            data.Add(GetScore(p.ActorNumber));
        }

        Send(RpcTarget.All, "end", data.ToArray());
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
                startSent = true; // todos lo recuerdan: si cambia el Master, el nuevo no vuelve a largar
                break;

            case "spawn": // [kind, slot, targetId]
                HandleSpawn((LaserTargetKind)(int)args[0], (int)args[1], (int)args[2]);
                break;

            case "claim": // solo llega al Master. args[0] = targetId
                HandleClaim((int)args[0], info);
                break;

            case "resolved": // [targetId, actorGanador, puntos]
                HandleResolved((int)args[0], (int)args[1], (int)args[2]);
                break;

            case "private": // [actor, puntos]
                if (ended) return;
                AddScore((int)args[0], (int)args[1]);
                break;

            case "end": // [actor0, puntos0, actor1, puntos1, ...] enviado por el Master
                HandleEnd(args);
                break;
        }
    }

    // ---- Reconexión: estado que el Master le manda a quien vuelve ----
    public override object[] GetSyncState()
    {
        var sc = new List<int>();
        foreach (var kv in scores) { sc.Add(kv.Key); sc.Add(kv.Value); }

        var sh = new List<int>();
        foreach (var kv in masterShared) { sh.Add(kv.Key); sh.Add((int)kv.Value.kind); sh.Add(kv.Value.slot); }

        return new object[] { startTime, endSent ? 1 : 0, sc.ToArray(), sh.ToArray() };
    }

    public override void ApplySyncState(object[] state)
    {
        if (state == null || state.Length < 4) return;

        double t = (double)state[0];
        if (t > 0) { startTime = t; startSent = true; }

        bool masterEnded = (int)state[1] == 1;
        int[] sc = (int[])state[2];
        int[] sh = (int[])state[3];

        // Tabla de puntos oficial
        for (int i = 0; i + 1 < sc.Length; i += 2) scores[sc[i]] = sc[i + 1];
        UpdateScoreUI();

        // La partida terminó mientras no estaba: se le muestran los resultados
        if (masterEnded)
        {
            if (!ended)
            {
                var args = new object[sc.Length];
                for (int i = 0; i < sc.Length; i++) args[i] = sc[i];
                HandleEnd(args);
            }
            return;
        }

        // Dianas compartidas: se igualan a las que existen en el Master
        var keep = new HashSet<int>();
        for (int i = 0; i + 2 < sh.Length; i += 3)
        {
            int id = sh[i];
            keep.Add(id);

            if (!sharedTargets.TryGetValue(id, out LaserTarget existing) || existing == null)
                HandleSpawn((LaserTargetKind)sh[i + 1], sh[i + 2], id);
        }

        var stale = new List<int>();
        foreach (var kv in sharedTargets)
            if (!keep.Contains(kv.Key)) stale.Add(kv.Key);

        foreach (int id in stale)
        {
            if (sharedTargets[id] != null) Object.Destroy(sharedTargets[id].gameObject);
            sharedTargets.Remove(id);
        }
    }

    private void RemovePendingRespawn(LaserTargetKind kind, int slot)
    {
        for (int i = 0; i < respawns.Count; i++)
        {
            bool sameKind = respawns[i].kind == kind;
            bool sameSlot = kind == LaserTargetKind.Exclusive || respawns[i].slot == slot;

            if (sameKind && sameSlot) { respawns.RemoveAt(i); return; }
        }
    }

    private void HandleSpawn(LaserTargetKind kind, int slot, int id)
    {
        if (ended) return;

        // Todos los clientes llevan el registro de las dianas compartidas: si el Master se cae,
        // el que lo reemplaza sigue desde acá sin duplicar nada
        sharedInit = true;
        nextTargetId = Mathf.Max(nextTargetId, id + 1);
        masterShared[id] = new SharedInfo { kind = kind, slot = slot };
        if (kind == LaserTargetKind.Exclusive) lastExclusiveSlot = slot;
        if (!PhotonNetwork.IsMasterClient) RemovePendingRespawn(kind, slot);

        GameObject prefab = kind == LaserTargetKind.Exclusive ? gm.laserExclusivePrefab : gm.laserGenericPrefab;
        List<Transform> spawns = kind == LaserTargetKind.Exclusive ? gm.laserExclusiveSpawns : gm.laserGenericSpawns;

        if (prefab == null || slot < 0 || slot >= spawns.Count) return;

        sharedTargets[id] = CreateTarget(prefab, spawns[slot], kind, id, slot);
    }

    private void HandleResolved(int targetId, int winnerActor, int points)
    {
        if (sharedTargets.TryGetValue(targetId, out LaserTarget t))
        {
            sharedTargets.Remove(targetId);
            if (t != null) Object.Destroy(t.gameObject);
        }

        // Los clientes que no son Master llevan el mismo registro (por si les toca reemplazarlo)
        if (!PhotonNetwork.IsMasterClient && masterShared.TryGetValue(targetId, out SharedInfo resolvedInfo))
        {
            masterShared.Remove(targetId);

            bool exclusive = resolvedInfo.kind == LaserTargetKind.Exclusive;
            respawns.Add(new Respawn
            {
                time = PhotonNetwork.Time + (exclusive ? gm.laserExclusiveRespawn : gm.laserGenericRespawn),
                kind = resolvedInfo.kind,
                slot = exclusive ? -1 : resolvedInfo.slot
            });
        }

        if (!ended) AddScore(winnerActor, points);
    }

    private void AddScore(int actor, int points)
    {
        scores[actor] = GetScore(actor) + points;
        UpdateScoreUI();
    }

    private void HandleEnd(object[] args)
    {
        if (ended) return;
        ended = true;
        endSent = true; // todos lo recuerdan (si cambia el Master no vuelve a terminar la partida)

        DestroyAllTargets();

        var entries = new List<KeyValuePair<int, int>>();
        for (int i = 0; i + 1 < args.Length; i += 2)
            entries.Add(new KeyValuePair<int, int>((int)args[i], (int)args[i + 1]));

        // Se pisa la tabla local con la oficial del Master
        foreach (var e in entries) scores[e.Key] = e.Value;
        UpdateScoreUI();

        ShowResults(entries);
    }

    private void DestroyAllTargets()
    {
        foreach (var t in sharedTargets.Values)
            if (t != null) Object.Destroy(t.gameObject);
        sharedTargets.Clear();

        for (int i = 0; i < privateSlots.Length; i++)
        {
            if (privateSlots[i] != null) Object.Destroy(privateSlots[i].gameObject);
            privateSlots[i] = null;
        }
    }

    // =====================================================================
    //  RESULTADOS
    // =====================================================================
    private void ShowResults(List<KeyValuePair<int, int>> entries)
    {
        // Más puntos primero. Si empatan, por ActorNumber para que todos vean el mismo orden
        entries.Sort((a, b) => b.Value != a.Value ? b.Value.CompareTo(a.Value) : a.Key.CompareTo(b.Key));

        var lines = new List<string>();
        int lastScore = -1;
        int lastPoints = 0;

        for (int i = 0; i < entries.Count; i++)
        {
            int actorNumber = entries[i].Key;
            int score = entries[i].Value;
            int position = i + 1;

            // Los empatados reciben los mismos puntos de posición
            int points;
            if (i > 0 && score == lastScore)
                points = lastPoints;
            else
                points = gm.laserPoints[Mathf.Min(i, gm.laserPoints.Length - 1)];

            lastScore = score;
            lastPoints = points;

            Player p = PhotonNetwork.CurrentRoom.GetPlayer(actorNumber);
            string nick = p != null ? p.NickName : $"Player {actorNumber}";

            string line = $"{position}. {nick}  {score} pts  +{points}";

            bool isLocal = actorNumber == PhotonNetwork.LocalPlayer.ActorNumber;
            if (isLocal) line = $"<color=#FFD700>{line}</color>";

            lines.Add(line);

            if (isLocal)
            {
                PlayerScores.AddToLocal(points);

                // Gana quien tiene más puntos (con al menos uno)
                if (score == entries[0].Value && score > 0)
                    PlayerDataManager.Instance.AddWin(MiniGame.Laser);
            }
        }

        if (gm.laserResultsText != null)
            gm.laserResultsText.text = "<b>Results</b>\n" + string.Join("\n", lines);

        if (gm.laserTimerText != null) gm.laserTimerText.text = "";

        if (PhotonNetwork.IsMasterClient)
            gm.StartCoroutine(ReturnToWaitingScene());
    }

    private IEnumerator ReturnToWaitingScene()
    {
        yield return new WaitForSeconds(gm.laserReturnDelay);

        PhotonNetwork.AutomaticallySyncScene = true;
        PhotonNetwork.LoadLevel("WaitingScene");
    }
}