using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Seals the assigned flood leak when a compatible drain plug is seated in this socket.
/// Interaction-layer masks keep unrelated grabbable objects out of the socket.
/// </summary>
[RequireComponent(typeof(XRSocketInteractor))]
public sealed class XRDrainSealSocket : MonoBehaviour
{
    public FloodLeak targetLeak;

    XRSocketInteractor socket;

    void Awake()
    {
        socket = GetComponent<XRSocketInteractor>();
        socket.selectEntered.AddListener(OnPlugSeated);
    }

    void OnDestroy()
    {
        if (socket != null)
            socket.selectEntered.RemoveListener(OnPlugSeated);
    }

    void OnPlugSeated(SelectEnterEventArgs args)
    {
        if (targetLeak == null || args.interactableObject == null)
            return;

        if (args.interactableObject.transform.GetComponentInParent<XRDrainSealPlug>() == null)
            return;

        targetLeak.Plug(targetLeak.health);
        if (GameManager.Instance != null)
            GameManager.Instance.Say("Drain plug seated. The leak is sealed.", 4f);
    }
}
