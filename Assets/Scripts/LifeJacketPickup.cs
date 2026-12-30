using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class LifeJacketPickup : MonoBehaviour
{
    public bool IsXrGrabbed { get; private set; }

    XRGrabInteractable grab;
    Rigidbody rb;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        grab = GetComponent<XRGrabInteractable>();
        if (grab != null)
        {
            grab.selectEntered.AddListener(OnXrGrab);
            grab.selectExited.AddListener(OnXrRelease);
            grab.activated.AddListener(OnXrActivate);
        }
    }

    void OnXrGrab(SelectEnterEventArgs _)
    {
        IsXrGrabbed = true;
        if (rb != null) { rb.isKinematic = false; rb.useGravity = true; }
    }

    void OnXrRelease(SelectExitEventArgs _)
    {
        IsXrGrabbed = false;
    }

    void OnXrActivate(ActivateEventArgs _)
    {
        PlayerController player = FindAnyObjectByType<PlayerController>();
        if (player != null) Collect(player);
    }

    void OnCollisionEnter(Collision c)
    {
        if (!IsXrGrabbed) return;
        Evacuee ev = c.collider.GetComponentInParent<Evacuee>();
        if (ev != null && ev.GiveLifeJacket())
            Destroy(gameObject);
    }

    public bool Collect(PlayerController player)
    {
        if (player == null || !player.AcquireLifeJacket()) return false;
        Destroy(gameObject);
        return true;
    }
}
