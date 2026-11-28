using Photon.Pun;
using UnityEngine;

public class LaserShot : MonoBehaviour
{
    public LineRenderer line;
    public Transform startPoint;
    public int distance = 10;
    public bool act = false;
    private float timeAlive = 0;

    [SerializeField] private LayerMask wallDetectionLayer;

    void Update()
    {
        if (act)
        {
            timeAlive += Time.deltaTime;
        }
        if (timeAlive > 0.1f)
        {
            DeactivateLaser();
        }
    }

    public void ActivateLaser(Vector3 direction)
    {
        direction.Normalize();

        line.gameObject.SetActive(true);
        act = true;
        timeAlive = 0f;

        line.useWorldSpace = true; 
        line.SetPosition(0, startPoint.position);
        line.SetPosition(1, startPoint.position + direction * distance);
    }

    private void DeactivateLaser()
    {
        line.gameObject.SetActive(false);
        act = false;
        timeAlive = 0;
    }

    private void OnTriggerEnter(Collider other)
    {
        if ((wallDetectionLayer.value & (1 << other.gameObject.layer)) != 0)
        {
            Debug.Log(other.gameObject.name);
        }
    }
}
