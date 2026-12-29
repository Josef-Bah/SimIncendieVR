using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// High ground (replaces ExitZone). Anyone standing here is out of reach of the flood.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class RefugeZone : MonoBehaviour
{
    public bool blockedBySurge;   // tick this on the west refuge: the surge debris cuts its stairs

    BoxCollider box;

    void Awake() { box = GetComponent<BoxCollider>(); }

    /// <summary>A random walkable point inside the zone, so rescued people do not stack on one spot.</summary>
    public bool TryGetStandPoint(out Vector3 point)
    {
        Bounds b = box.bounds;
        for (int i = 0; i < 8; i++)
        {
            Vector3 p = new Vector3(Random.Range(b.min.x, b.max.x), b.min.y + 0.5f, Random.Range(b.min.z, b.max.z));
            if (NavMesh.SamplePosition(p, out NavMeshHit hit, 2f, NavMesh.AllAreas)) { point = hit.position; return true; }
        }
        point = transform.position;
        return false;
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Evacuee"))
        {
            Evacuee ev = other.GetComponentInParent<Evacuee>();
            if (ev != null) ev.ReachSafety(this);
        }
        else if (other.CompareTag("Player"))
        {
            GameManager.Instance.SetPlayerSafe(true);
        }
    }

    void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player")) GameManager.Instance.SetPlayerSafe(false);
    }
}
