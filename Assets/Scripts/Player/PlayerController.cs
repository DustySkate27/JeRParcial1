using Photon.Pun;
using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class PlayerController : MonoBehaviourPunCallbacks, IPunObservable
{
    private GameplayPhotonManager phMan;
    private WaitingPhotonManager phWait;
    private GameManager gm;
    private WaitManager wm;
    private bool waitScene = false;

    private float rtPoints;
    public int points = 0;
    public int ID;

    [SerializeField] private LayerMask deathZoneLayer;
    [SerializeField] private LayerMask winZoneLayer;

    [Header("Movement configuration")]
    [SerializeField] public float speed;
    [SerializeField] private float jumpForces;
    [SerializeField] private LayerMask floorLayer;
    [SerializeField] private Transform checkFloor;
    [SerializeField] private float checkFloorDistance;
    public bool canMove = true;
    private float hMove;
    private float vMove;
    private bool canJump = false;
    private bool jump = false;
    private Rigidbody rb;

    [Header("Render")]
    [SerializeField] private Renderer render;
    [SerializeField] private GameObject playerModel;
    private float netRotation; // Rotación Y del modelo recibida por red (jugadores remotos)
    private const float remoteRotationSpeed = 720f; // grados/seg, solo para suavizar a los remotos

    [Header("Username")]
    [SerializeField] private TextMeshProUGUI userText;

    [Header("Laser")]
    [SerializeField] private LaserShot laser;
    [SerializeField] private float attackCD;

    [Header("Hit feedback")]
    [Tooltip("Material blanco sin iluminación (Unlit) que se usa para el parpadeo")]
    [SerializeField] private Material hitFlashMaterial;
    [SerializeField] private float hitFlashDuration = 0.1f;

    private Renderer[] flashRenderers;
    private Material[][] originalMaterials;
    private Coroutine flashRoutine;

    private AnimationController animController;

    private float counterCD;

    public void InitializeWait(WaitingPhotonManager ph, WaitManager wm, int ID)
    {
        if (!photonView.IsMine) return;

        rb = gameObject.GetComponent<Rigidbody>();


        phWait = ph;
        this.wm = wm;
        this.ID = ID;
        waitScene = true;
    }

    public void InitializeGame(GameplayPhotonManager ph, GameManager gm, int ID)
    {
        if (!photonView.IsMine) return;

        rb = gameObject.GetComponent<Rigidbody>();

        phMan = ph;
        this.gm = gm;
        this.ID = ID;
        waitScene = false;
    }

    private void Start()
    {
        if (playerModel != null)
            netRotation = transform.eulerAngles.y;

        // Se ejecuta para TODOS los jugadores (antes del return de IsMine)
        UpdateUserName();

        if (!photonView.IsMine) return;
        userText.gameObject.SetActive(false);
    }

    // Update is called once per frame
    void Update()
    {
        if (!photonView.IsMine) return;

        if (!canMove)
        {
            hMove = 0f;
            vMove = 0f;
            jump = false;
            return;
        }

        if (waitScene == true && Input.GetKeyDown(KeyCode.F))
        {
            wm.TransitionIsReady();
        }

        hMove = Input.GetAxisRaw("Horizontal");
        vMove = Input.GetAxisRaw("Vertical");

        counterCD += Time.deltaTime;

        if (waitScene == false)
        {
            if (Input.GetMouseButtonDown(0) && counterCD > attackCD && gm.modeToPlay == "targetLaserMode")
            {
                Attack();
            }
        }

        if (Input.GetKeyDown(KeyCode.Space))
        {
            jump = true;
        }

        canJump = Physics.CheckSphere(checkFloor.position, checkFloorDistance, floorLayer);
    }

    private void FixedUpdate()
    {
        if (!photonView.IsMine) return;

        if (rb == null) return;

        Move();

        if (canJump && jump)
        {
            Jump();
        }
    }

    private void LateUpdate()
    {
        if (playerModel != null)
        {
            if (photonView.IsMine)
                RotateModelToCamera();
            else
                ApplyRemoteRotation();
        }

        // El nickname mira a la cámara local (no se sincroniza, cada cliente lo calcula)
        Camera localCam = CameraManager.Local;
        if (userText != null && localCam != null)
        {
            userText.transform.forward = userText.transform.position - localCam.transform.position;
        }
    }

    #region Rotation

    // Jugador local: el modelo mira al mismo lado que la cámara, al instante (solo eje Y)
    private void RotateModelToCamera()
    {
        Camera localCam = CameraManager.Local;
        if (localCam == null) return;

        transform.rotation = Quaternion.Euler(0f, localCam.transform.eulerAngles.y, 0f);
    }

    // Jugadores remotos: suavizan la rotación recibida por red (no usa cámara)
    private void ApplyRemoteRotation()
    {
        Quaternion target = Quaternion.Euler(0f, netRotation, 0f);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, target, remoteRotationSpeed * Time.deltaTime);
    }

    #endregion

    #region Username

    private void UpdateUserName()
    {
        if (userText == null || photonView.Owner == null) return;

        userText.text = photonView.Owner.NickName;
    }

    // Se llama cuando cambian las propiedades de un jugador (incluido el NickName)
    public override void OnPlayerPropertiesUpdate(Photon.Realtime.Player targetPlayer, ExitGames.Client.Photon.Hashtable changedProps)
    {
        if (targetPlayer == photonView.Owner)
        {
            UpdateUserName();
        }
    }

    #endregion

    public void Move()
    {

        Camera localCam = CameraManager.Local;
        // Como el objeto raíz ya no rota, el movimiento se calcula con la dirección de la cámara
        Vector3 forward = transform.forward;
        Vector3 right = transform.right;

        if (localCam != null)
        {
            forward = localCam.transform.forward;
            right = localCam.transform.right;
            forward.y = 0f;
            right.y = 0f;
            forward.Normalize();
            right.Normalize();
        }

        Vector3 moveDir = (right * hMove + forward * vMove);

        if (moveDir.sqrMagnitude > 1f)
            moveDir.Normalize();

        Vector3 velocity = moveDir * speed;
        velocity.y = rb.linearVelocity.y;

        rb.linearVelocity = velocity;
    }

    public void Jump()
    {
        rb.AddForce(Vector3.up * jumpForces, ForceMode.Impulse);
        jump = false;
    }

    public void Attack()
    {
        counterCD = 0;

        if (!waitScene)
        {
            Camera cam = CameraManager.Local;
            Vector3 aimOrigin = cam != null ? cam.transform.position : transform.position;
            Vector3 aimDir = cam != null ? cam.transform.forward : transform.forward;

            // Solo el que dispara detecta el impacto y avisa al modo de juego
            bool hitPlayer = laser.ResolveShot(aimOrigin, aimDir, this, out Vector3 shotDir, out PlayerController target);

            if (hitPlayer)
            {
                (gm.CurrentMode as LaserMode)?.LocalPlayerHit();

                // Feedback: el jugador golpeado parpadea en blanco en TODOS los clientes
                target.photonView.RPC(nameof(HitFlash), RpcTarget.All);
            }

            photonView.RPC(nameof(Shot), RpcTarget.All, shotDir);
        }

    }
    private void AddPoint()
    {
        rtPoints += Time.deltaTime;
        points = Convert.ToInt32(rtPoints);
    }

    public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
    {
        if (stream.IsWriting)
        {
            stream.SendNext(points);
            stream.SendNext(playerModel != null ? transform.eulerAngles.y : 0f);
        }
        else
        {
            points = (int)stream.ReceiveNext();
            netRotation = (float)stream.ReceiveNext();
        }
    }

    private void OnDrawGizmosSelected()
    {
        if (checkFloor == null) return;
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(checkFloor.position, checkFloorDistance);
    }

    #region RPCMethods

    [PunRPC]
    private void Shot(Vector3 direction)
    {
        laser.ActivateLaser(direction);
    }

    [PunRPC]
    private void HitFlash()
    {
        if (hitFlashMaterial == null || flashRenderers == null || flashRenderers.Length == 0) return;

        if (flashRoutine != null) StopCoroutine(flashRoutine);
        flashRoutine = StartCoroutine(HitFlashRoutine());
    }

    [PunRPC]
    private void PlayerDeath(int id)
    {
        if (!photonView.IsMine) return;
        Destroy(gameObject);
        gm.SpawnPlayer(id);
    }

    #endregion

    #region Hit feedback

    // Guarda los renderers del modelo y sus materiales originales (solo mallas, no el láser ni partículas)
    private void CacheFlashRenderers()
    {
        GameObject root = playerModel != null ? playerModel : gameObject;
        var list = new List<Renderer>();

        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r is MeshRenderer || r is SkinnedMeshRenderer)
                list.Add(r);
        }

        flashRenderers = list.ToArray();
        originalMaterials = new Material[flashRenderers.Length][];

        for (int i = 0; i < flashRenderers.Length; i++)
        {
            originalMaterials[i] = flashRenderers[i].sharedMaterials;
        }
    }

    private void SetFlash(bool on)
    {
        for (int i = 0; i < flashRenderers.Length; i++)
        {
            if (flashRenderers[i] == null) continue;

            if (on)
            {
                var mats = new Material[originalMaterials[i].Length];
                for (int m = 0; m < mats.Length; m++) mats[m] = hitFlashMaterial;
                flashRenderers[i].sharedMaterials = mats;
            }
            else
            {
                flashRenderers[i].sharedMaterials = originalMaterials[i];
            }
        }
    }

    private IEnumerator HitFlashRoutine()
    {
        SetFlash(true);
        yield return new WaitForSecondsRealtime(hitFlashDuration); // realtime: no queda blanco si se pausa el juego
        SetFlash(false);
        flashRoutine = null;
    }

    #endregion

    #region Animation

    private void Awake()
    {
        animController = GetComponent<AnimationController>();
        CacheFlashRenderers();
    }


    private void PlayJumpAnimation() => PlayAnimationThen("jump", PlayFallAnimation);
    private void PlayFallAnimation() => PlayAnimation("fall");
    private void PlayPrepareAttackAnimation() => PlayAnimationThen("windUpAttack", PlayChargeAttackAnimation);
    private void PlayChargeAttackAnimation() => PlayAnimation("chargeAttack");
    private void PlayAttackAnimation() => PlayAnimationThen("attack", PlayIdleAnimation);
    private void PlayStruckAnimation() => PlayAnimationThen("struck", PlayIdleAnimation);
    private void PlayRunAnimation() => PlayAnimation("run");
    private void PlayRunBallAnimation() => PlayAnimation("runBall");
    private void PlayIdleAnimation() => PlayAnimation("idle");

    private void PlayAnimationThen(string animationName, Action onExit)
    {
        if (animController == null) return;

        animController.OnExitOnce(animationName, onExit);
        animController.CrossFade(animationName, 0.1f);
    }

    private void PlayAnimation(string animationName)
    {
        if (animController == null) return;

        animController.CrossFade(animationName, 0.1f);
    }

    #endregion
    private void OnTriggerEnter(Collider other)
    {
        if (!photonView.IsMine) return;

        if ((winZoneLayer.value & (1 << other.gameObject.layer)) != 0)
        {
            (gm.CurrentMode as ParkourMode)?.LocalPlayerReachedGoal();
        }

        if ((deathZoneLayer.value & (1 << other.gameObject.layer)) != 0)
        {
            photonView.RPC(nameof(PlayerDeath), RpcTarget.All, ID);
        }
    }
}