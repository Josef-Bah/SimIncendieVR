using UnityEngine;

/// <summary>A lifebuoy lying in the building. The player collects it with [E] (it is then Destroyed from the world).</summary>
public class LifebuoyPickup : MonoBehaviour
{
    public int amount = 1;
    float baseY;

    void Start() { baseY = transform.position.y; }

    void Update()
    {
        transform.Rotate(0f, 60f * Time.deltaTime, 0f, Space.World);    // slow spin so it is easy to spot
    }

    public void Collect(PlayerController player)
    {
        player.AddLifebuoy(amount);
        if (AudioManager.Instance != null) AudioManager.Instance.PlayPickup();
        Destroy(gameObject);
    }
}
