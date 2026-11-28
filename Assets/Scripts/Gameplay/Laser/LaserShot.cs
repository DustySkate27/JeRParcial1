using Photon.Pun;
using UnityEngine;

public class LaserShot : MonoBehaviourPun
{
    public LineRenderer line;
    public Transform startPoint;
    public int distance = 10;
    public bool act = false;
    private float timeAlive = 0;

    [SerializeField] private LayerMask wallDetectionLayer;

    void Update()
    {
        if (!photonView.IsMine) return;
        if (act)
        {
            timeAlive += Time.deltaTime;
        }
        if (timeAlive > 0.1f)
        {
            DeactivateLaser();
        }
    }

    public void ActivateLaser()
    {
        line.gameObject.SetActive(true);
        act = true;
        line.SetPosition(0, startPoint.position);
        line.SetPosition(1, startPoint.position + startPoint.forward * distance);
    }

    private void DeactivateLaser()
    {
        line.gameObject.SetActive(false);
        act = false;
        timeAlive = 0;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!photonView.IsMine) return;

        if ((wallDetectionLayer.value & (1 << other.gameObject.layer)) != 0)
        {
            Debug.Log(other.gameObject.name);
        }
    }
}
