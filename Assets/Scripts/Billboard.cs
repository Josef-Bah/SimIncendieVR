using UnityEngine;

public class Billboard : MonoBehaviour
{
    Transform cam;
    void Start() { cam = Camera.main.transform; }
    void LateUpdate() { transform.forward = transform.position - cam.position; }
}