using UnityEngine;

/// <summary>
/// Owns the water level. The water is a big box whose height (scale Y) follows waterY.
/// Everything that needs to know "how deep is the water here?" asks GetDepth().
/// </summary>
public class FloodManager : MonoBehaviour
{
    public static FloodManager Instance;

    [Header("Water volume (a scaled cube covering the ground floor)")]
    public Transform waterVolume;
    public float floorY = 0f;
    public Vector2 roomMin = new Vector2(-15f, -8f);   // x,z corners of the flooded area
    public Vector2 roomMax = new Vector2(15f, 8f);

    [Header("Flood speed")]
    public float startDelay = 4f;           // seconds before water starts to come in
    public float maxLevel = 3f;             // water never goes above this (refuges are higher)
    public float baseRise = 0.008f;         // m/s coming from the river outside
    public float risePerLeak = 0.006f;      // m/s added by one full-size leak
    public float drainPerSealedLeak = 0.025f; // m/s removed after a pipe is sealed

    [Header("State (read-only)")]
    public float waterY;
    public float currentRise;
    public bool cameraUnderwater;

    Material waterMat;
    Vector2 uvOffset;
    float elapsed;
    bool fogWasOn;
    Color oldFogColor;
    FogMode oldFogMode;
    float oldFogDensity;
    int sealedLeaks;
    bool floodStarted;

    public void RegisterLeakSealed() { sealedLeaks++; }

    void Awake()
    {
        Instance = this;
        waterY = floorY;
        if (waterVolume != null)
        {
            Renderer r = waterVolume.GetComponent<Renderer>();
            if (r != null)
            {
                waterMat = r.material;
                waterMat.SetFloat("_Cull", 2f);
                waterMat.SetFloat("_ReceiveShadows", 0f);
                waterMat.EnableKeyword("_RECEIVE_SHADOWS_OFF");
            }
        }
        fogWasOn = RenderSettings.fog;
        oldFogColor = RenderSettings.fogColor;
        oldFogMode = RenderSettings.fogMode;
        oldFogDensity = RenderSettings.fogDensity;
        ApplyVolume();
    }

    void Update()
    {
        if (GameManager.Instance != null && GameManager.Instance.gameOver) return;

        elapsed += Time.deltaTime;
        currentRise = 0f;
        if (elapsed >= startDelay)
        {
            if (!floodStarted)
            {
                floodStarted = true;
                if (GameManager.Instance != null) GameManager.Instance.OnFloodStarted();
            }
            currentRise = baseRise;
            foreach (FloodLeak leak in FloodLeak.All) currentRise += risePerLeak * leak.Strength;
            currentRise -= drainPerSealedLeak * sealedLeaks;
            waterY = Mathf.Clamp(waterY + currentRise * Time.deltaTime, floorY, maxLevel);
        }

        ApplyVolume();
        UpdateUnderwaterLook();

        // slow scrolling of the water texture = cheap ripples
        if (waterMat != null)
        {
            uvOffset += new Vector2(0.015f, 0.010f) * Time.deltaTime;
            waterMat.mainTextureOffset = uvOffset;
        }
    }

    void ApplyVolume()
    {
        if (waterVolume == null) return;
        float h = Mathf.Max(0.02f, waterY - floorY);
        Vector3 size = new Vector3(roomMax.x - roomMin.x, h, roomMax.y - roomMin.y);
        waterVolume.localScale = size;                                              // geometric transform
        waterVolume.position = new Vector3((roomMax.x + roomMin.x) * 0.5f, floorY + h * 0.5f, (roomMax.y + roomMin.y) * 0.5f);
        if (waterMat != null) waterMat.mainTextureScale = new Vector2(size.x / 4f, size.z / 4f);
    }

    /// <summary>Depth of water above a given feet height (0 if dry).</summary>
    public float GetDepth(float feetY) { return Mathf.Max(0f, waterY - feetY); }

    public bool IsUnderwater(Vector3 worldPoint)
    {
        return worldPoint.y < waterY &&
               worldPoint.x > roomMin.x && worldPoint.x < roomMax.x &&
               worldPoint.z > roomMin.y && worldPoint.z < roomMax.y;
    }

    void UpdateUnderwaterLook()
    {
        Camera cam = Camera.main;
        bool under = cam != null && IsUnderwater(cam.transform.position);
        if (under == cameraUnderwater) return;
        cameraUnderwater = under;

        if (under)
        {
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.06f, 0.28f, 0.38f);
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.12f;
        }
        else
        {
            RenderSettings.fog = fogWasOn;
            RenderSettings.fogColor = oldFogColor;
            RenderSettings.fogMode = oldFogMode;
            RenderSettings.fogDensity = oldFogDensity;
        }
    }

    void OnDestroy()
    {
        // never leave the underwater fog on when the scene reloads
        RenderSettings.fog = fogWasOn;
        RenderSettings.fogColor = oldFogColor;
        RenderSettings.fogMode = oldFogMode;
        RenderSettings.fogDensity = oldFogDensity;
    }
}
