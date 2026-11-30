using UnityEngine;

public class LaserShot : MonoBehaviour
{
    public LineRenderer line;
    public Transform startPoint;
    [SerializeField] private float duration = 0.1f;

    private bool act;
    private float timeAlive;

    private void Update()
    {
        if (!act) return;

        timeAlive += Time.deltaTime;
        if (timeAlive > duration)
            DeactivateLaser();
    }

    /// <summary>
    /// Dibuja el láser desde la boca del arma hasta endPoint (coordenadas del mundo).
    /// Cada cliente lo llama con su propia copia del jugador.
    /// </summary>
    public void ActivateLaser(Vector3 endPoint)
    {
        line.gameObject.SetActive(true);
        act = true;
        timeAlive = 0f;

        line.useWorldSpace = true;
        line.positionCount = 2;
        line.SetPosition(0, startPoint.position);
        line.SetPosition(1, endPoint);
    }

    private void DeactivateLaser()
    {
        line.gameObject.SetActive(false);
        act = false;
        timeAlive = 0f;
    }
}