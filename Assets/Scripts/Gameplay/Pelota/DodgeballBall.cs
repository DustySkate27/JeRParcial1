using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;

/// <summary>
/// Pelota del Dodgeball.
///
/// AUTORIDAD: el Rigidbody solo es dinámico en el Master Client. En el resto de clientes es
/// cinemático y la pelota se mueve a partir de los snapshots que llegan por red:
///   - INTERPOLACIÓN: se dibuja la pelota "interpolationBackTime" segundos en el pasado,
///     entre los dos snapshots que rodean ese instante (spline de Hermite usando la velocidad,
///     que reproduce bien las parábolas).
///   - EXTRAPOLACIÓN: si no llegó ningún snapshot más nuevo, se predice con posición + velocidad
///     (+ gravedad si está en vuelo) durante como máximo "maxExtrapolationTime".
///
/// Los cambios de estado (agarrar, lanzar, fin de vuelo, reposo) van por RPC fiable desde el Master;
/// el movimiento continuo va por OnPhotonSerializeView (Unreliable On Change).
/// Cuando la pelota está agarrada no se envía posición: cada cliente la pega al jugador que la tiene.
/// </summary>
[DefaultExecutionOrder(100)] // después de PlayerController, para seguir la rotación ya actualizada
[RequireComponent(typeof(Rigidbody), typeof(Collider))]
public class DodgeballBall : MonoBehaviourPun, IPunObservable
{
    public enum BallState { Idle = 0, Held = 1, Flying = 2 }

    /// <summary>Todas las pelotas de la escena (se registran solas).</summary>
    public static readonly List<DodgeballBall> All = new List<DodgeballBall>();

    [Header("Red - interpolación / extrapolación")]
    [SerializeField] private float interpolationBackTime = 0.12f; // ~2 intervalos de serialización
    [SerializeField] private float maxExtrapolationTime = 0.25f;
    [SerializeField] private float positionSmoothing = 25f;       // suaviza el paso extrapolación -> snapshot nuevo
    [SerializeField] private float teleportDistance = 4f;         // por encima de esto se corrige de golpe

    [Header("Master")]
    [SerializeField] private float restDelay = 0.5f;              // tiempo quieta para avisar "en reposo"
    [SerializeField] private float ignoreThrowerTime = 0.25f;     // no choca con quien la lanza al salir

    private struct Snapshot
    {
        public double time;
        public Vector3 pos;
        public Vector3 vel;
        public Quaternion rot;
    }

    public BallState State { get; private set; } = BallState.Idle;
    public int HolderActor { get; private set; }   // ActorNumber de quien la tiene (0 = nadie)
    public int ThrowerActor { get; private set; }  // ActorNumber de quien la lanzó (solo en vuelo)

    private GameManager gm;
    private Rigidbody rb;
    private Collider col;
    private Vector3 home;
    private PlayerController holder;

    private bool authorityApplied;
    private bool wasAuthority;

    // Cliente no-master
    private readonly List<Snapshot> snapshots = new List<Snapshot>();
    private const int MaxSnapshots = 20;
    private bool atRest;

    // Master
    private float restTimer;
    private bool restSent;

    private static bool HasAuthority => PhotonNetwork.IsMasterClient;

    // =====================================================================
    //  CICLO DE VIDA
    // =====================================================================
    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        col = GetComponent<Collider>();
        gm = FindFirstObjectByType<GameManager>();
        home = transform.position;
    }

    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);

    private void Start() => ApplyAuthority();

    private void Update()
    {
        // Si el master cambia (se fue el master anterior) esta pelota cambia de rol
        if (!authorityApplied || HasAuthority != wasAuthority) ApplyAuthority();

        if (!HasAuthority && State != BallState.Held) UpdateRemote();
    }

    private void LateUpdate()
    {
        if (State == BallState.Held) FollowHolder();
    }

    private void FixedUpdate()
    {
        if (!HasAuthority || State == BallState.Held) return;

        // Se cayó de la plataforma: vuelve a su lugar inicial
        if (gm != null && transform.position.y < gm.dodgeballFallY)
        {
            MasterRelease(home, Vector3.zero, false);
            return;
        }

        // Reposo: el flujo "unreliable on change" puede perder el último paquete,
        // así que se confirma la posición final con un RPC fiable.
        if (State == BallState.Idle)
        {
            bool slow = rb.linearVelocity.sqrMagnitude < 0.01f && rb.angularVelocity.sqrMagnitude < 0.05f;
            if (slow)
            {
                restTimer += Time.fixedDeltaTime;
                if (restTimer >= restDelay && !restSent)
                {
                    restSent = true;
                    photonView.RPC(nameof(RPC_Rest), RpcTarget.All, rb.position, rb.rotation);
                }
            }
            else
            {
                restTimer = 0f;
                restSent = false;
            }
        }
    }

    /// <summary>Configura el Rigidbody/Collider según si este cliente es el Master y el estado actual.</summary>
    private void ApplyAuthority()
    {
        authorityApplied = true;
        wasAuthority = HasAuthority;

        if (HasAuthority && State != BallState.Held)
        {
            bool wasKinematic = rb.isKinematic;
            rb.isKinematic = false;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            // Si acabamos de heredar la autoridad, seguimos con la última velocidad conocida
            if (wasKinematic && snapshots.Count > 0)
                rb.linearVelocity = snapshots[snapshots.Count - 1].vel;
        }
        else
        {
            rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
            rb.interpolation = RigidbodyInterpolation.None;
            rb.isKinematic = true;
        }

        // En los clientes remotos es trigger: sirve para el raycast de agarre pero no empuja a nadie
        col.isTrigger = !HasAuthority;
        col.enabled = State != BallState.Held;
    }

    // =====================================================================
    //  API DEL MASTER (la llama DodgeballMode)
    // =====================================================================
    public void MasterGrab(int actor)
    {
        photonView.RPC(nameof(RPC_Grab), RpcTarget.All, actor);
    }

    public void MasterThrow(Vector3 dir, float speed)
    {
        MasterRelease(transform.position, dir.normalized * speed, true);
    }

    /// <summary>Suelta la pelota. lethal = true cuando es un lanzamiento (elimina si pega antes de tocar el suelo).</summary>
    public void MasterRelease(Vector3 pos, Vector3 vel, bool lethal)
    {
        int thrower = lethal ? HolderActor : 0;
        photonView.RPC(nameof(RPC_Release), RpcTarget.All, pos, vel, lethal, thrower);
    }

    // =====================================================================
    //  HIT DETECTION (solo Master: es el único con física)
    // =====================================================================
    private void OnCollisionEnter(Collision c)
    {
        if (!HasAuthority || State != BallState.Flying) return;

        PlayerController victim = c.collider.GetComponentInParent<PlayerController>();
        if (victim != null)
        {
            int actor = victim.photonView.OwnerActorNr;
            if (actor == ThrowerActor) return; // tu propia pelota no te elimina

            (gm.CurrentMode as DodgeballMode)?.MasterBallHitPlayer(actor);
            photonView.RPC(nameof(RPC_EndFlight), RpcTarget.All);
            return;
        }

        // Tocó el suelo: deja de ser letal
        if (((1 << c.gameObject.layer) & gm.dodgeballGroundMask.value) != 0)
            photonView.RPC(nameof(RPC_EndFlight), RpcTarget.All);
    }

    // =====================================================================
    //  RPCs (reliable, ordenados)
    // =====================================================================
    [PunRPC]
    private void RPC_Grab(int actor)
    {
        State = BallState.Held;
        HolderActor = actor;
        ThrowerActor = 0;
        holder = FindPlayer(actor);
        if (holder != null && holder.photonView.IsMine)
            holder.OnDodgeballGrabbed();

        snapshots.Clear();
        atRest = false;
        restSent = false;
        restTimer = 0f;

        if (HasAuthority)
        {
            // Se frena antes de pasar a cinemática
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        ApplyAuthority(); // cinemática + collider apagado mientras está en la mano
    }

    [PunRPC]
    private void RPC_Release(Vector3 pos, Vector3 vel, bool lethal, int thrower, PhotonMessageInfo info)
    {
        PlayerController releasedHolder = holder;
        State = lethal ? BallState.Flying : BallState.Idle;
        ThrowerActor = thrower;
        HolderActor = 0;
        holder = null;

        snapshots.Clear();
        atRest = false;
        restSent = false;
        restTimer = 0f;

        ApplyAuthority();
        transform.position = pos;

        if (releasedHolder != null && releasedHolder.photonView.IsMine)
            releasedHolder.OnDodgeballReleased(lethal);

        if (HasAuthority)
        {
            rb.position = pos;
            rb.linearVelocity = vel;
            rb.angularVelocity = Random.onUnitSphere * 8f;

            if (lethal) StartCoroutine(IgnoreThrowerBriefly(thrower));
        }
        else
        {
            // Primer snapshot: la posición y velocidad exactas del lanzamiento
            snapshots.Add(new Snapshot
            {
                time = info.SentServerTime,
                pos = pos,
                vel = vel,
                rot = transform.rotation
            });
        }
    }

    [PunRPC]
    private void RPC_EndFlight()
    {
        if (State == BallState.Flying) State = BallState.Idle;
    }

    [PunRPC]
    private void RPC_Rest(Vector3 pos, Quaternion rot)
    {
        if (HasAuthority || State == BallState.Held) return;

        atRest = true;
        snapshots.Clear();
        transform.SetPositionAndRotation(pos, rot);
    }

    // =====================================================================
    //  SINCRONIZACIÓN CONTINUA
    // =====================================================================
    public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
    {
        if (stream.IsWriting)
        {
            // Agarrada: no se manda nada, cada cliente la pega al jugador
            if (State == BallState.Held) return;

            stream.SendNext(rb.position);
            stream.SendNext(rb.linearVelocity);
            stream.SendNext(rb.rotation);
        }
        else
        {
            Vector3 pos = (Vector3)stream.ReceiveNext();
            Vector3 vel = (Vector3)stream.ReceiveNext();
            Quaternion rot = (Quaternion)stream.ReceiveNext();

            if (HasAuthority || State == BallState.Held) return;

            AddSnapshot(info.SentServerTime, pos, vel, rot);
        }
    }

    private void AddSnapshot(double time, Vector3 pos, Vector3 vel, Quaternion rot)
    {
        atRest = false; // volvió a moverse

        // Paquete fuera de orden: se descarta
        if (snapshots.Count > 0 && time <= snapshots[snapshots.Count - 1].time) return;

        snapshots.Add(new Snapshot { time = time, pos = pos, vel = vel, rot = rot });
        if (snapshots.Count > MaxSnapshots) snapshots.RemoveAt(0);
    }

    /// <summary>Interpola / extrapola la posición en los clientes que no son Master.</summary>
    private void UpdateRemote()
    {
        int n = snapshots.Count;
        if (n == 0 || atRest) return;

        double renderTime = PhotonNetwork.Time - interpolationBackTime;
        Snapshot last = snapshots[n - 1];

        Vector3 targetPos;
        Quaternion targetRot;

        if (renderTime >= last.time)
        {
            // ---- EXTRAPOLACIÓN: no hay snapshot más nuevo, se predice con la última velocidad ----
            float dt = Mathf.Min((float)(renderTime - last.time), maxExtrapolationTime);
            targetPos = last.pos + last.vel * dt;
            if (State == BallState.Flying) targetPos += 0.5f * Physics.gravity * dt * dt;
            targetRot = last.rot;
        }
        else if (renderTime <= snapshots[0].time)
        {
            // Todavía no hay datos tan viejos: nos quedamos en el más antiguo
            targetPos = snapshots[0].pos;
            targetRot = snapshots[0].rot;
        }
        else
        {
            // ---- INTERPOLACIÓN entre los dos snapshots que rodean renderTime ----
            int i = 0;
            while (i < n - 2 && snapshots[i + 1].time < renderTime) i++;

            Snapshot a = snapshots[i];
            Snapshot b = snapshots[i + 1];

            float span = (float)(b.time - a.time);
            float t = span > 0.0001f ? (float)((renderTime - a.time) / span) : 1f;

            targetPos = Hermite(a.pos, a.vel * span, b.pos, b.vel * span, t);
            targetRot = Quaternion.Slerp(a.rot, b.rot, t);

            if (i > 0) snapshots.RemoveRange(0, i); // se descartan los ya usados
        }

        if ((targetPos - transform.position).sqrMagnitude > teleportDistance * teleportDistance)
        {
            transform.SetPositionAndRotation(targetPos, targetRot);
        }
        else
        {
            float k = 1f - Mathf.Exp(-positionSmoothing * Time.deltaTime);
            transform.SetPositionAndRotation(
                Vector3.Lerp(transform.position, targetPos, k),
                Quaternion.Slerp(transform.rotation, targetRot, k));
        }
    }

    private static Vector3 Hermite(Vector3 p0, Vector3 m0, Vector3 p1, Vector3 m1, float t)
    {
        float t2 = t * t;
        float t3 = t2 * t;
        return (2f * t3 - 3f * t2 + 1f) * p0
             + (t3 - 2f * t2 + t) * m0
             + (-2f * t3 + 3f * t2) * p1
             + (t3 - t2) * m1;
    }

    // =====================================================================
    //  AGARRADA
    // =====================================================================
    private void FollowHolder()
    {
        if (holder == null) holder = FindPlayer(HolderActor);

        if (holder == null)
        {
            // El dueño ya no existe (se fue o reapareció): el Master la suelta donde está
            if (HasAuthority) MasterRelease(transform.position, Vector3.zero, false);
            return;
        }

        transform.position = holder.transform.TransformPoint(gm.dodgeballHoldOffset);
    }

    private PlayerController FindPlayer(int actor)
    {
        if (gm == null || actor == 0) return null;

        foreach (PlayerController p in gm.playersInMatch.Values)
        {
            if (p != null && p.photonView.OwnerActorNr == actor) return p;
        }
        return null;
    }

    private IEnumerator IgnoreThrowerBriefly(int actor)
    {
        PlayerController p = FindPlayer(actor);
        if (p == null) yield break;

        Collider[] cols = p.GetComponentsInChildren<Collider>();
        foreach (Collider c in cols)
            if (c != null) Physics.IgnoreCollision(col, c, true);

        yield return new WaitForSeconds(ignoreThrowerTime);

        if (col == null) yield break;
        foreach (Collider c in cols)
            if (c != null) Physics.IgnoreCollision(col, c, false);
    }
}
