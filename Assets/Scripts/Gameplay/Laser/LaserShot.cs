using Photon.Pun;
using System;
using UnityEngine;

public class LaserShot : MonoBehaviour
{
    public LineRenderer line;
    public Transform startPoint;
    public int distance = 10;
    public bool act = false;
    private float timeAlive = 0;

    [SerializeField] private LayerMask wallDetectionLayer;

    [Header("Hit detection")]
    [Tooltip("Layer en la que están los jugadores (la que detecta el láser)")]
    [SerializeField] private LayerMask playerLayer;
    [Tooltip("Muestra en consola qué golpea cada disparo (para depurar)")]
    [SerializeField] private bool debugHits = false;

    private void Awake()
    {
        if (playerLayer.value == 0)
        {
            Debug.LogWarning("LaserShot: 'Player Layer' está en Nothing, el láser no podrá detectar impactos.", this);
        }
    }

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

    /// <summary>
    /// Lanza un Raycast desde la cámara hacia donde apuntás (centro de la pantalla) y detecta,
    /// en la layer "Player", al primer jugador que NO seas vos. Devuelve true si le diste.
    /// shotDirection es la dirección con la que se dibuja el láser (hacia el jugador si le diste).
    /// Se llama SOLO en el cliente del que dispara.
    /// </summary>
    public bool ResolveShot(Vector3 aimOrigin, Vector3 aimDirection, PlayerController shooter, out Vector3 shotDirection, out PlayerController target)
    {
        aimDirection.Normalize();
        shotDirection = aimDirection;
        target = null;

        Vector3 muzzle = startPoint.position;

        // La cámara está detrás del jugador, así que se suma esa distancia al alcance
        float maxDist = distance + Vector3.Distance(aimOrigin, muzzle);

        RaycastHit[] results = Physics.RaycastAll(
            aimOrigin, aimDirection, maxDist, playerLayer, QueryTriggerInteraction.Ignore);

        Array.Sort(results, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in results)
        {
            PlayerController pc = hit.collider.GetComponentInParent<PlayerController>();

            if (pc == null || pc == shooter) continue; // ignora al propio jugador

            bool inRange = Vector3.Distance(muzzle, hit.point) <= distance;

            if (debugHits)
            {
                Debug.Log($"[Laser] Golpeó al jugador '{pc.name}', al alcance: {inRange}");
            }

            if (inRange)
            {
                // El láser visual apunta al jugador golpeado
                shotDirection = (hit.point - muzzle).normalized;
                target = pc;
            }

            return inRange;
        }

        if (debugHits)
        {
            Debug.Log("[Laser] El disparo no golpeó a ningún otro jugador.");
        }

        return false;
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