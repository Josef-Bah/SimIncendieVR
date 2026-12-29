using UnityEngine;

/// <summary>
/// Reusable perception for an agent (course "AI Agent", chapter 5): three filters, cheapest first.
///   1) distance  (OverlapSphere)   2) angle (field of view)   3) line of sight (Raycast)
/// The scan only runs every scanInterval seconds - never every frame.
/// Here the agent looks for burst leaks: seeing one makes a waiting person leave without waiting for the alarm.
/// </summary>
public class VisionSensor : MonoBehaviour
{
    public float viewRadius = 12f;
    [Range(0f, 360f)] public float viewAngle = 120f;
    public float scanInterval = 0.3f;
    public float eyeHeight = 1.6f;
    public LayerMask obstacleMask = ~0;           // what blocks the view (walls, furniture...)

    [Header("Result (read-only)")]
    public FloodLeak visibleLeak;
    public Vector3 lastKnownPosition;
    public float lastSeenTime = -999f;

    readonly Collider[] buffer = new Collider[48];   // no allocation per scan (NonAlloc)
    float nextScan;

    public Vector3 Eye { get { return transform.position + Vector3.up * eyeHeight; } }

    void Update()
    {
        if (Time.time < nextScan) return;
        nextScan = Time.time + scanInterval + Random.Range(0f, 0.1f);   // desynchronise the agents
        visibleLeak = FindVisibleLeak();
        if (visibleLeak != null) { lastKnownPosition = visibleLeak.transform.position; lastSeenTime = Time.time; }
    }

    FloodLeak FindVisibleLeak()
    {
        int n = Physics.OverlapSphereNonAlloc(Eye, viewRadius, buffer, ~0, QueryTriggerInteraction.Ignore);   // filter 1: distance
        FloodLeak best = null;
        float bestDist = float.MaxValue;

        for (int i = 0; i < n; i++)
        {
            FloodLeak leak = buffer[i].GetComponentInParent<FloodLeak>();
            if (leak == null) continue;

            Vector3 target = leak.transform.position + Vector3.up * 0.5f;
            Vector3 to = target - Eye;
            if (Vector3.Angle(transform.forward, to) > viewAngle * 0.5f) continue;                       // filter 2: angle

            if (Physics.Raycast(Eye, to.normalized, out RaycastHit hit, to.magnitude, obstacleMask, QueryTriggerInteraction.Ignore)
                && hit.collider.GetComponentInParent<FloodLeak>() != leak) continue;                      // filter 3: line of sight

            if (to.sqrMagnitude < bestDist) { bestDist = to.sqrMagnitude; best = leak; }
        }
        return best;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.9f, 0.2f, 0.6f);
        Gizmos.DrawWireSphere(Eye, viewRadius);
        Vector3 left = Quaternion.Euler(0f, -viewAngle * 0.5f, 0f) * transform.forward;
        Vector3 right = Quaternion.Euler(0f, viewAngle * 0.5f, 0f) * transform.forward;
        Gizmos.DrawLine(Eye, Eye + left * viewRadius);
        Gizmos.DrawLine(Eye, Eye + right * viewRadius);
        if (visibleLeak != null) { Gizmos.color = Color.red; Gizmos.DrawLine(Eye, visibleLeak.transform.position + Vector3.up * 0.5f); }
    }
}
