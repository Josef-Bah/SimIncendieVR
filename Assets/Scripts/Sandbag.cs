using UnityEngine;

/// <summary>Portable emergency sandbag. Place or throw it onto a burst pipe to seal that source.</summary>
public class Sandbag : MonoBehaviour
{
    public float sealPower = 100f;
    public float landingRadius = 0.9f;     // a bag landing this close to a leak still counts

    Rigidbody body;
    Collider bagCollider;
    bool held;

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        bagCollider = GetComponent<Collider>();
    }

    public void PickUp(Transform hand)
    {
        held = true;
        body.isKinematic = true;
        bagCollider.enabled = false;
        transform.SetParent(hand, false);
        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;
        if (AudioManager.Instance != null) AudioManager.Instance.PlayPickup();
    }

    public void Drop(Vector3 impulse = default)
    {
        if (!held) return;
        held = false;
        transform.SetParent(null);
        bagCollider.enabled = true;
        body.isKinematic = false;
        if (impulse.sqrMagnitude > 0f) body.AddForce(impulse, ForceMode.VelocityChange);
    }

    public static string lastHit;    // debug / tests: name of the last thing a sandbag hit

    void OnCollisionEnter(Collision c)
    {
        lastHit = c.collider.name + (c.collider.attachedRigidbody != null ? " (rb)" : "");
        FloodLeak leak = c.collider.GetComponentInParent<FloodLeak>();
        if (leak == null)
        {
            // forgiving: a leak shrinks (and so does its collider) while it is plugged, so a bag that lands
            // right next to it still seals it
            foreach (Collider h in Physics.OverlapSphere(transform.position, landingRadius, ~0, QueryTriggerInteraction.Ignore))
            {
                leak = h.GetComponentInParent<FloodLeak>();
                if (leak != null) break;
            }
        }
        if (leak != null)
        {
            leak.Plug(Mathf.Max(sealPower, leak.health));
            Destroy(gameObject);
        }
    }
}
