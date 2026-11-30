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

    [Header("Object interaction")]
    [SerializeField] private float interactDistance = 3f;
    [SerializeField] private float throwForce = 10f;
    private PhotonView heldObjectView;
    private bool isHoldingObject;
    private bool isPlayingInteractionAnimation;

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

        if (!waitScene && gm != null && gm.modeToPlay == "dodgeballMode" && Input.GetMouseButtonUp(0))
            ReleaseInteract();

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

        if (waitScene == false && gm != null)
        {
            if (gm.modeToPlay == "dodgeballMode" && Input.GetMouseButtonDown(0))
            {
                TryInteractWithObject();
            }
            else if (Input.GetMouseButtonDown(0) && counterCD > attackCD && gm.modeToPlay == "targetLaserMode")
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
        if (!isPlayingInteractionAnimation)
            PlayRunAnimation();
    }

    public void Jump()
    {
        //PlayJumpAnimation();
        rb.AddForce(Vector3.up * jumpForces, ForceMode.Impulse);
        jump = false;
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

    }

    public void Interact(GameObject target)
    {
        if (!photonView.IsMine || waitScene || gm == null || gm.modeToPlay != "dodgeballMode" || heldObjectView != null) return;

        if (!IsPickableObject(target))
        {
            Debug.LogWarning("Cannot pick up this object: it needs a PhotonView and Rigidbody.", this);
            return;
        }

        PhotonView targetView = target.GetComponent<PhotonView>();
        if (targetView.ViewID == 0)
        {
            Debug.LogWarning("Cannot pick up an object that is not instantiated over the network.", target);
            return;
        }

        heldObjectView = targetView;
        photonView.RPC(nameof(RpcPickUpObject), RpcTarget.All, targetView.ViewID);
    }

    private void TryInteractWithObject()
    {
        Camera cam = CameraManager.Local;
        if (cam == null) return;

        if (Physics.Raycast(
                cam.transform.position,
                cam.transform.forward,
                out RaycastHit hit,
                interactDistance))
        {
            Interactable interactable = hit.collider.GetComponentInParent<Interactable>();
            if (interactable != null)
                interactable.Interact(this);
        }
    }

    public void ReleaseInteract()
    {
        if (!photonView.IsMine || gm == null || gm.modeToPlay != "dodgeballMode" || heldObjectView == null) return;

        Camera cam = CameraManager.Local;
        Vector3 throwDirection = cam != null ? cam.transform.forward : transform.forward;
        photonView.RPC(
            nameof(RpcThrowObject),
            RpcTarget.All,
            heldObjectView.ViewID,
            throwDirection,
            throwForce);
    }

    private static bool IsPickableObject(GameObject target)
    {
        return target != null
            && target.GetComponent<PhotonView>() != null
            && target.GetComponent<Rigidbody>() != null;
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
    private void Shot(Vector3 endPoint)
    {
        laser.ActivateLaser(endPoint);
    }

    [PunRPC]
    private void PlayerDeath(int id)
    {
        if (!photonView.IsMine) return;
        Destroy(gameObject);
        gm.SpawnPlayer(id);
    }

        [PunRPC]
    private void RpcPickUpObject(int viewID)
    {
        PhotonView targetView = PhotonView.Find(viewID);
        if (targetView == null)
        {
            if (heldObjectView != null && heldObjectView.ViewID == viewID)
                heldObjectView = null;

            Debug.LogWarning($"Cannot pick up network object {viewID}: it was not found on this client.", this);
            return;
        }

        Rigidbody targetBody = targetView.GetComponent<Rigidbody>();
        if (targetBody == null)
        {
            if (heldObjectView != null && heldObjectView.ViewID == viewID)
                heldObjectView = null;

            Debug.LogWarning($"Cannot pick up network object {viewID}: it has no Rigidbody.", targetView);
            return;
        }

        heldObjectView = targetView;
        isHoldingObject = true;
        isPlayingInteractionAnimation = true;

        targetBody.linearVelocity = Vector3.zero;
        targetBody.angularVelocity = Vector3.zero;
        targetBody.isKinematic = true;
        targetView.transform.SetParent(transform, true);

        PlayPrepareAttackAnimation();
    }

    [PunRPC]
    private void RpcThrowObject(int viewID, Vector3 direction, float force)
    {
        PhotonView targetView = PhotonView.Find(viewID);
        if (targetView == null)
        {
            Debug.LogWarning($"Cannot throw network object {viewID}: it was not found on this client.", this);
        }
        else
        {
            targetView.transform.SetParent(null, true);

            Rigidbody targetBody = targetView.GetComponent<Rigidbody>();
            if (targetBody == null)
            {
                Debug.LogWarning($"Cannot throw network object {viewID}: it has no Rigidbody.", targetView);
            }
            else
            {
                targetBody.isKinematic = false;
                targetBody.AddForce(direction.normalized * force, ForceMode.Impulse);
            }
        }

        heldObjectView = null;
        isHoldingObject = false;
        isPlayingInteractionAnimation = true;
        PlayAttackAnimation();
    }



    #endregion

    #region Animation

    private void Awake()
    {
        animController = GetComponent<AnimationController>();
    }

    private void PlayJumpAnimation() => PlayAnimationThen("jump", PlayFallAnimation);
    private void PlayFallAnimation() => PlayAnimation("fall");
    private void PlayPrepareAttackAnimation() => PlayAnimationThen("windUpAttack", PlayChargeAttackIfStillHoldingObject);
    private void PlayChargeAttackAnimation() => PlayAnimation("chargeAttack");
    private void PlayAttackAnimation() => PlayAnimationThen("attack", FinishInteractionAnimation);
    private void PlayStruckAnimation() => PlayAnimationThen("struck", PlayIdleAnimation);
    private void PlayRunAnimation() => PlayAnimation("run");
    private void PlayRunBallAnimation() => PlayAnimation("runBall");
    private void PlayIdleAnimation() => PlayAnimation("idle");

    private void PlayChargeAttackIfStillHoldingObject()
    {
        if (isHoldingObject)
            PlayChargeAttackAnimation();
    }

    private void FinishInteractionAnimation()
    {
        PlayIdleAnimation();
        isPlayingInteractionAnimation = false;
    }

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