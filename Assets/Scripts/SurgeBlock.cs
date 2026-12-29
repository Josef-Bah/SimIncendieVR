using UnityEngine;

/// <summary>Debris carried by a water surge: it drops onto the west stairs when activated.</summary>
public class SurgeBlock : MonoBehaviour
{
    public float dropHeight = 5f;
    public float dropTime = 0.8f;

    Vector3 endPos;
    float t;

    void OnEnable()
    {
        endPos = transform.position;
        transform.position = endPos + Vector3.up * dropHeight;
        t = 0f;
    }

    void Update()
    {
        if (t >= 1f) return;
        t = Mathf.Min(1f, t + Time.deltaTime / dropTime);
        float eased = t * t;                                           // accelerates like a falling object
        transform.position = Vector3.Lerp(endPos + Vector3.up * dropHeight, endPos, eased);
    }
}
