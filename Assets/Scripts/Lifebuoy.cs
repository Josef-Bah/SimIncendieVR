using UnityEngine;

/// <summary>Legacy buoy component retained for serialized assets; buoy rescues are no longer used.</summary>
public class Lifebuoy : MonoBehaviour
{
    public float lifetime = 12f;

    void Start() { Destroy(gameObject, lifetime); }
}
