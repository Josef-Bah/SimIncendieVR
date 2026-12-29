using UnityEngine;

/// <summary>Makes a Rigidbody float when the flood reaches it (Archimedes, simplified).</summary>
[RequireComponent(typeof(Rigidbody))]
public class Buoyant : MonoBehaviour
{
    [Tooltip(">1 floats, <1 sinks slowly")]
    public float floatFactor = 1.6f;
    public float waterDrag = 2.5f;

    Rigidbody rb;
    Collider col;
    float airDrag;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        col = GetComponentInChildren<Collider>();
        airDrag = rb.linearDamping;
    }

    void FixedUpdate()
    {
        if (FloodManager.Instance == null || col == null || rb.isKinematic) return;

        Bounds b = col.bounds;
        float waterY = FloodManager.Instance.waterY;
        float submerged = Mathf.Clamp01((waterY - b.min.y) / Mathf.Max(0.05f, b.size.y));

        if (submerged > 0f)
        {
            // upward force proportional to the submerged volume
            rb.AddForce(Vector3.up * (-Physics.gravity.y) * rb.mass * floatFactor * submerged, ForceMode.Force);
            rb.linearDamping = Mathf.Lerp(airDrag, waterDrag, submerged);
        }
        else rb.linearDamping = airDrag;
    }
}
