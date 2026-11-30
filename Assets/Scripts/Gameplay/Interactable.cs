using UnityEngine;

public class Interactable : MonoBehaviour
{
    public void Interact(PlayerController player)
    {
        if (player == null)
        {
            Debug.LogWarning("Cannot interact with this object without a player.", this);
            return;
        }

        player.Interact(gameObject);
    }
}
