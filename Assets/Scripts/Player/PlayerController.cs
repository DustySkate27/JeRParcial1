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
    private bool isJumping;
    private bool isFalling;
    private bool hasMovementAnimationState;
    private bool isMovementAnimationRunning;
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

    private bool isHoldingObject;
    private bool isPlayingInteractionAnimation;

    private AnimationController animController;
    private string currentAnimationName = "idle";
    private string lastReceivedAnimationName;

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
        rb.constraints = RigidbodyConstraints.FreezeRotation;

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

        var cfg = new BalanceConfig { playerSpeed = speed, playerJump = jumpForces, playerAttackCD = attackCD };
        RemoteBalance.Overwrite(cfg);
        speed = cfg.playerSpeed;
        jumpForces = cfg.playerJump;
        attackCD = cfg.playerAttackCD;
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
            UpdateMovementAnimation(false, true);
            return;
        }

        if (waitScene == true && Input.GetKeyDown(KeyCode.F))
        {
            wm.TransitionIsReady();
        }

        hMove = Input.GetAxisRaw("Horizontal");
        vMove = Input.GetAxisRaw("Vertical");
        UpdateMovementAnimation(hMove != 0f || vMove != 0f);

        counterCD += Time.deltaTime;

        if (waitScene == false && gm != null)
        {
            if (Input.GetMouseButtonDown(0) && counterCD > attackCD && gm.modeToPlay == "targetLaserMode")
            {
                Attack();
            }

            if (gm.CurrentMode is DodgeballMode dodgeball)
            {
                if (Input.GetKeyDown(KeyCode.F)) dodgeball.LocalTryGrab();
                if (Input.GetMouseButtonDown(0)) dodgeball.LocalTryThrow();
            }


        }

        if (Input.GetKeyDown(KeyCode.Space))
        {
            jump = true;
        }

        canJump = Physics.CheckSphere(checkFloor.position, checkFloorDistance, floorLayer);
    }

    public bool IsEliminated { get; private set; }

    public void SetEliminated(Transform spectatorPoint)
    {
        if (IsEliminated) return;
        IsEliminated = true;
        canMove = false;

        if (photonView.IsMine)
        {
            // Primero la cámara, por si colgara del modelo que se va a desactivar
            GetComponentInChildren<CameraManager>()?.EnterSpectatorMode(spectatorPoint);
            if (rb != null) { rb.linearVelocity = Vector3.zero; rb.isKinematic = true; }
        }

        if (playerModel != null) playerModel.SetActive(false);
        if (userText != null) userText.gameObject.SetActive(false);
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
    }

    private void FixedUpdate()
    {
        if (!photonView.IsMine) return;

        if (rb == null) return;

        Move();

        if (isJumping)
        {
            if (!isFalling && rb.linearVelocity.y < -0.1f)
            {
                isFalling = true;
                PlayFallAnimation();
            }

            if (isFalling
                && Physics.CheckSphere(checkFloor.position, checkFloorDistance, floorLayer)
                && rb.linearVelocity.y <= 0.05f)
                FinishJumpAnimation();
        }

        if (!isJumping && canJump && jump)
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
        if (!canMove)
        {
            rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
            return;
        }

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

    private void UpdateMovementAnimation(bool hasMovementInput, bool forceIdle = false)
    {
        if (isPlayingInteractionAnimation || (isJumping && !forceIdle))
            return;

        bool shouldRun = hasMovementInput && !forceIdle;
        if (hasMovementAnimationState && isMovementAnimationRunning == shouldRun)
            return;

        hasMovementAnimationState = true;
        isMovementAnimationRunning = shouldRun;

        if (shouldRun)
        {
            if (isHoldingObject)
                PlayRunBallAnimation();
            else
                PlayRunAnimation();
        }
        else if (isHoldingObject)
            PlayChargeAttackAnimation();
        else
            PlayIdleAnimation();
    }

    public void OnDodgeballGrabbed()
    {
        if (!photonView.IsMine) return;

        isHoldingObject = true;
        isPlayingInteractionAnimation = true;
        hasMovementAnimationState = false;
        PlayPrepareAttackAnimation();
    }

    public void OnDodgeballReleased(bool thrown)
    {
        if (!photonView.IsMine) return;

        isHoldingObject = false;
        hasMovementAnimationState = false;

        if (thrown)
        {
            isPlayingInteractionAnimation = true;
            PlayAttackAnimation();
        }
        else
        {
            FinishInteractionAnimation();
        }
    }

    public void Jump()
    {
        rb.AddForce(Vector3.up * jumpForces, ForceMode.Impulse);
        jump = false;
        isJumping = true;
        isFalling = false;
        hasMovementAnimationState = false;
        PlayJumpAnimation();
    }

    public void Attack()
    {
        counterCD = 0;

        if (waitScene) return;

        Camera cam = CameraManager.Local;
        Vector3 aimOrigin = cam != null ? cam.transform.position : transform.position;
        Vector3 aimDir = cam != null ? cam.transform.forward : transform.forward;

        // El modo hace el raycast y procesa el impacto; devuelve dónde termina el láser visual
        Vector3 endPoint = aimOrigin + aimDir * 100f;
        var laserMode = gm.CurrentMode as LaserModeScript;
        if (laserMode != null)
            endPoint = laserMode.LocalShoot(aimOrigin, aimDir);

        photonView.RPC(nameof(Shot), RpcTarget.All, endPoint);
        PlayLaserAnimation();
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
            stream.SendNext(currentAnimationName);
        }
        else
        {
            points = (int)stream.ReceiveNext();
            netRotation = (float)stream.ReceiveNext();
            ApplyRemoteAnimation((string)stream.ReceiveNext());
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
    private void Shot(Vector3 endPoint)
    {
        laser.ActivateLaser(endPoint);
    }

    [PunRPC]
    private void SyncAnimation(string animationName)
    {
        ApplyRemoteAnimation(animationName);
    }

    [PunRPC]
    private void PlayerDeath(int id)
    {
        if (!photonView.IsMine) return;
        Destroy(gameObject);
        gm.SpawnPlayer(id);
    }


    #endregion

    #region Animation

    private void Awake()
    {
        animController = GetComponent<AnimationController>();
    }

    private void PlayJumpAnimation() => PlayAnimation("jump");
    private void PlayFallAnimation() => PlayAnimation("fall");
    private void FinishJumpAnimation()
    {
        isJumping = false;
        isFalling = false;
        PlayIdleAnimation();
        hasMovementAnimationState = false;
    }
    private void PlayPrepareAttackAnimation() => PlayAnimationThen("windUpAttack", PlayChargeAttackIfStillHoldingObject);
    private void PlayChargeAttackAnimation() => PlayAnimation("chargeAttack");
    private void PlayAttackAnimation() => PlayAnimationThen("attack", FinishInteractionAnimation);
    private void PlayStruckAnimation() => PlayAnimationThen("struck", PlayIdleAnimation);
    private void PlayRunAnimation() => PlayAnimation("run");
    private void PlayRunBallAnimation() => PlayAnimation("runBall");
    private void PlayIdleAnimation() => PlayAnimation("idle");

    private void PlayLaserAnimation() => PlayAnimationThen("laserAttack", FinishInteractionAnimation);

    private void PlayChargeAttackIfStillHoldingObject()
    {
        if (isHoldingObject)
        {
            isPlayingInteractionAnimation = false;
            hasMovementAnimationState = false;
            UpdateMovementAnimation(hMove != 0f || vMove != 0f);
        }
    }

    private void FinishInteractionAnimation()
    {
        PlayIdleAnimation();
        isPlayingInteractionAnimation = false;
        hasMovementAnimationState = false;
    }

    private void PlayAnimationThen(string animationName, Action onExit)
    {
        if (animController == null) return;

        animController.OnExitOnce(animationName, onExit);
        PlayAnimation(animationName);
    }

    private void PlayAnimation(string animationName)
    {
        currentAnimationName = animationName;
        if (animController == null) return;

        animController.CrossFade(animationName, 0.1f);

        if (photonView.IsMine)
            photonView.RPC(nameof(SyncAnimation), RpcTarget.Others, animationName);
    }

    private void ApplyRemoteAnimation(string animationName)
    {
        if (animationName == lastReceivedAnimationName)
            return;

        lastReceivedAnimationName = animationName;
        currentAnimationName = animationName;

        if (animController != null)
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