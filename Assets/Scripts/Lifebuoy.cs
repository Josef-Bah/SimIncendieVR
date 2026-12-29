using UnityEngine;

/// <summary>
/// A thrown lifebuoy. If it hits someone who is in trouble in the water, that person is rescued.
/// If it misses it floats around and disappears after a while.
/// </summary>
public class Lifebuoy : MonoBehaviour
{
    public float lifetime = 12f;

    void Start() { Destroy(gameObject, lifetime); }

    void OnCollisionEnter(Collision c)
    {
        Evacuee person = c.collider.GetComponentInParent<Evacuee>();
        if (person == null) return;

        if (person.Rescue())
        {
            GameManager.Instance.Say("Rescued! Hold on, swim to the high ground!", 3f);
            Destroy(gameObject);
        }
    }
}
