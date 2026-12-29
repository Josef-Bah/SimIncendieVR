using TMPro;
using UnityEngine;

/// <summary>Floating sign above a staircase. Turns red when the surge blocks the way.</summary>
public class RefugeSign : MonoBehaviour
{
    public TMP_Text label;
    public bool blockedBySurge;
    Vector3 startPos;

    void Start() { startPos = transform.position; }

    void Update()
    {
        transform.position = startPos + Vector3.up * Mathf.Sin(Time.time * 2f) * 0.08f; // bobbing
        if (blockedBySurge && GameManager.Instance.surgeActive)
        {
            label.text = "X BLOCKED";
            label.color = Color.red;
        }
    }
}
