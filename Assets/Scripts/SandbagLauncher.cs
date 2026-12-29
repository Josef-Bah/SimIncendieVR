using UnityEngine;

/// <summary>Pick-up-able launcher that throws sandbags at leaks (replaces the Extinguisher).</summary>
public class SandbagLauncher : MonoBehaviour
{
    public GameObject sandbagPrefab;
    public Transform nozzle;
    public float charge = 100f;
    public float usePerSecond = 8f;
    public float throwSpeed = 14f;
    public float fireRate = 0.12f;

    Rigidbody rb;
    Collider col;
    float nextShot;
    Collider[] ownerColliders;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        col = GetComponent<Collider>();
    }

    public void PickUp(Transform hand)
    {
        rb.isKinematic = true;
        col.enabled = false;
        transform.SetParent(hand);
        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;
        ownerColliders = hand.GetComponentsInParent<Collider>();
        if (AudioManager.Instance != null) AudioManager.Instance.PlayPickup();
    }

    public void Drop()
    {
        transform.SetParent(null);
        col.enabled = true;
        rb.isKinematic = false;
        rb.AddForce(transform.forward * 2f, ForceMode.Impulse);
    }

    public void Shoot()
    {
        if (charge <= 0f || Time.time < nextShot) return;
        nextShot = Time.time + fireRate;
        charge = Mathf.Max(0f, charge - usePerSecond * fireRate);

        GameObject bag = Instantiate(sandbagPrefab, nozzle.position, nozzle.rotation);
        Collider bagCol = bag.GetComponent<Collider>();
        if (ownerColliders != null && bagCol != null)
            foreach (Collider c in ownerColliders) Physics.IgnoreCollision(bagCol, c);   // do not hit the thrower

        Vector3 dir = nozzle.forward + Vector3.up * 0.08f + Random.insideUnitSphere * 0.03f;
        bag.GetComponent<Rigidbody>().AddForce(dir * throwSpeed, ForceMode.VelocityChange);
    }
}
