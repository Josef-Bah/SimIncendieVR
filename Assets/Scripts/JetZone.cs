using UnityEngine;

/// <summary>
/// Trigger volume around a leak (it replaces HeatZone). The jet of water shoves
/// every Rigidbody that stands in it and hurts the player a little.
/// </summary>
public class JetZone : MonoBehaviour
{
    public float pushForce = 18f;
    public float damagePerSecond = 4f;

    void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
            GameManager.Instance.Say("Powerful water jet! Back off!", 2f);
    }

    void OnTriggerStay(Collider other)
    {
        Rigidbody rb = other.attachedRigidbody;
        if (rb == null || rb.isKinematic) return;

        Vector3 away = other.transform.position - transform.position;
        away.y = 0.3f;                                         // a bit upward
        rb.AddForce(away.normalized * pushForce, ForceMode.Force);   // physics

        if (other.CompareTag("Player"))
            GameManager.Instance.DamagePlayer(damagePerSecond * Time.fixedDeltaTime, "The water jet knocked you out.");
    }
}
