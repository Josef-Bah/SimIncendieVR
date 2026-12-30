using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A burst drain / water geyser. It replaces the old Fire: it grows, spreads (Instantiate),
/// feeds the flood, and is sealed by sandbags (Destroy).
/// </summary>
public class FloodLeak : MonoBehaviour
{
    public static readonly List<FloodLeak> All = new List<FloodLeak>();

    public float maxHealth = 100f;
    public float health = 100f;
    public float growPerSecond = 0.02f;
    public float maxScale = 2f;
    public float spreadInterval = 12f;
    public int maxLeaks = 5;
    public GameObject leakPrefab;
    public ParticleSystem jet;

    float baseScale;
    float jetBaseRate = 60f;
    bool sealedSource;

    /// <summary>How much this leak contributes to the flood (0..~2).</summary>
    public float Strength { get { return Mathf.Clamp01(health / maxHealth) * baseScale; } }

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    void Start()
    {
        baseScale = transform.localScale.x;
        InvokeRepeating(nameof(Spread), spreadInterval, spreadInterval);
    }

    void Update()
    {
        baseScale = Mathf.Min(baseScale + growPerSecond * Time.deltaTime, maxScale);
        float ratio = Mathf.Clamp01(health / maxHealth);
        float pulse = 1f + 0.06f * Mathf.Sin(Time.time * 12f);
        // geometric transform: a plugged leak shrinks, but never below 60% so it stays easy to hit
        transform.localScale = Vector3.one * Mathf.Lerp(0.6f, 1f, ratio) * baseScale * pulse;

        if (jet != null)
        {
            var em = jet.emission;
            em.rateOverTime = jetBaseRate * Mathf.Lerp(0.3f, 1f, ratio);
        }
    }

    public void Plug(float amount)
    {
        health -= amount;
        if (health <= 0f)
        {
            if (sealedSource) return;
            sealedSource = true;
            FloodManager.Instance?.RegisterLeakSealed();
            if (AudioManager.Instance != null) AudioManager.Instance.PlayPlug();
            GameManager.Instance?.Log("Burst pipe sealed with a sandbag. The water is receding.");
            GameManager.Instance?.Say("Pipe sealed. The flood is receding!", 3f);
            Destroy(gameObject);
        }
    }

    void Spread()
    {
        if (leakPrefab == null) return;
        FloodLeak[] leaks = FindObjectsByType<FloodLeak>();   // search
        if (leaks.Length >= maxLeaks) return;

        Vector3 pos = transform.position + new Vector3(Random.Range(-3f, 3f), 0f, Random.Range(-3f, 3f));
        if (FloodManager.Instance != null)
        {
            // stay inside the building
            pos.x = Mathf.Clamp(pos.x, FloodManager.Instance.roomMin.x + 1f, FloodManager.Instance.roomMax.x - 1f);
            pos.z = Mathf.Clamp(pos.z, FloodManager.Instance.roomMin.y + 1f, FloodManager.Instance.roomMax.y - 1f);
            pos.y = FloodManager.Instance.floorY;
        }
        GameObject g = Instantiate(leakPrefab, pos, Quaternion.identity);
        g.transform.localScale = Vector3.one * 0.5f;
        GameManager.Instance?.Say("Another drain just burst!", 2.5f);
    }
}
