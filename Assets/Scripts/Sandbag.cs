using UnityEngine;

/// <summary>Thrown sandbag (replaces Foam). Seals a leak on impact, then destroys itself.</summary>
public class Sandbag : MonoBehaviour
{
    public float sealPower = 7f;
    public float landingRadius = 0.9f;     // a bag landing this close to a leak still counts

    void Start() { Destroy(gameObject, 4f); }   // safety: never lives more than 4s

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
        if (leak != null) leak.Plug(sealPower);
        Destroy(gameObject);
    }
}
