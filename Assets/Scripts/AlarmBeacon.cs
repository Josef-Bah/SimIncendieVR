using UnityEngine;

public class AlarmBeacon : MonoBehaviour
{
    Renderer rend;
    void Start() { rend = GetComponent<Renderer>(); }

    void Update()
    {
        if (GameManager.Instance == null || !GameManager.Instance.alarmOn) return;
        transform.Rotate(0f, 360f * Time.deltaTime, 0f);
        rend.material.color = Mathf.PingPong(Time.time * 4f, 1f) > 0.5f ? Color.red : Color.yellow;
    }
}