using UnityEngine;

/// <summary>Legacy pickup compatibility: old buoy pickups now grant a life jacket.</summary>
public class LifebuoyPickup : MonoBehaviour
{
    void Update()
    {
        transform.Rotate(0f, 60f * Time.deltaTime, 0f, Space.World);
    }

    public void Collect(PlayerController player)
    {
        if (player == null || !player.AcquireLifeJacket()) return;
        if (AudioManager.Instance != null) AudioManager.Instance.PlayPickup();
        Destroy(gameObject);
    }
}
