using UnityEngine;

public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance;

    [Header("Leave empty = generated placeholder")]
    public AudioClip alarmClip, pickupClip, surgeClip, plugClip, splashClip, rescueClip, winClip, loseClip, waterLoopClip;
    public AudioClip evacuationSirenClip;

    AudioSource alarmSource, sfxSource, waterSource;

    void Awake()
    {
        Instance = this;
        AudioListener.volume = PlayerPrefs.GetInt("muted", 0) == 1 ? 0f : PlayerPrefs.GetFloat("volume", 1f);   // set in the Options menu
        alarmSource = gameObject.AddComponent<AudioSource>();
        sfxSource = gameObject.AddComponent<AudioSource>();
        waterSource = gameObject.AddComponent<AudioSource>();
        alarmSource.loop = true;
        alarmSource.volume = 0.35f;
        waterSource.loop = true;
        waterSource.volume = 0f;

        if (alarmClip == null) alarmClip = MakeSiren(2f);
        if (pickupClip == null) pickupClip = MakeTone(900f, 0.12f);
        if (surgeClip == null) surgeClip = MakeRumble(1.4f);
        if (plugClip == null) plugClip = MakeTone(300f, 0.25f);
        if (splashClip == null) splashClip = MakeNoise(0.5f, 0.5f);
        if (rescueClip == null) rescueClip = MakeTone(880f, 0.35f);
        if (winClip == null) winClip = MakeTone(660f, 0.6f);
        if (loseClip == null) loseClip = MakeTone(180f, 0.9f);
        if (waterLoopClip == null) waterLoopClip = MakeNoise(2f, 0.25f);
        alarmSource.clip = alarmClip;
        waterSource.clip = waterLoopClip;
        waterSource.Play();
    }

    void Update()
    {
        // the louder the water, the higher the flood
        if (FloodManager.Instance != null)
            waterSource.volume = Mathf.Lerp(0.02f, 0.35f, FloodManager.Instance.waterY / Mathf.Max(0.1f, FloodManager.Instance.maxLevel));
    }

    public void StartAlarm()  { alarmSource.Play(); }
    public void StopAlarm()   { alarmSource.Stop(); waterSource.Stop(); }
    public void PlayPickup()  { sfxSource.PlayOneShot(pickupClip); }
    public void PlaySurge()   { sfxSource.PlayOneShot(surgeClip); }
    public void PlayPlug()    { sfxSource.PlayOneShot(plugClip); }
    public void PlaySplash()  { sfxSource.PlayOneShot(splashClip); }
    public void PlayRescue()  { sfxSource.PlayOneShot(rescueClip); }
    public void PlayWin()     { sfxSource.PlayOneShot(winClip); }
    public void PlayLose()    { sfxSource.PlayOneShot(loseClip); }
    public void PlayEvacuationSiren()
    {
        if (evacuationSirenClip == null)
        {
            Debug.LogError("[AudioManager] The evacuation firetruck siren clip is not assigned.");
            return;
        }
        sfxSource.PlayOneShot(evacuationSirenClip);
    }

    AudioClip MakeTone(float freq, float seconds)
    {
        int rate = 44100;
        float[] data = new float[(int)(rate * seconds)];
        for (int i = 0; i < data.Length; i++)
        {
            float env = 1f - (float)i / data.Length;
            data[i] = Mathf.Sin(2f * Mathf.PI * freq * i / rate) * 0.4f * env;
        }
        AudioClip c = AudioClip.Create("tone", data.Length, 1, rate, false);
        c.SetData(data, 0);
        return c;
    }

    // low-passed noise = water / rumble
    AudioClip MakeNoise(float seconds, float volume)
    {
        int rate = 22050;
        float[] data = new float[(int)(rate * seconds)];
        float lp = 0f;
        for (int i = 0; i < data.Length; i++)
        {
            lp = Mathf.Lerp(lp, Random.Range(-1f, 1f), 0.25f);
            data[i] = lp * volume;
        }
        // short cross-fade so that the loop does not click
        int fade = Mathf.Min(512, data.Length / 4);
        for (int i = 0; i < fade; i++)
        {
            float k = (float)i / fade;
            data[i] *= k;
            data[data.Length - 1 - i] *= k;
        }
        AudioClip c = AudioClip.Create("noise", data.Length, 1, rate, false);
        c.SetData(data, 0);
        return c;
    }

    AudioClip MakeRumble(float seconds)
    {
        int rate = 22050;
        float[] data = new float[(int)(rate * seconds)];
        float lp = 0f;
        for (int i = 0; i < data.Length; i++)
        {
            float env = Mathf.Sin(Mathf.PI * i / data.Length);
            lp = Mathf.Lerp(lp, Random.Range(-1f, 1f), 0.04f);
            data[i] = (lp * 1.6f + Mathf.Sin(2f * Mathf.PI * 55f * i / rate) * 0.3f) * 0.6f * env;
        }
        AudioClip c = AudioClip.Create("rumble", data.Length, 1, rate, false);
        c.SetData(data, 0);
        return c;
    }

    AudioClip MakeSiren(float seconds)
    {
        int rate = 44100;
        float[] data = new float[(int)(rate * seconds)];
        float phase = 0f;
        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / rate;
            float freq = Mathf.Lerp(600f, 1000f, Mathf.PingPong(t, 1f));
            phase += 2f * Mathf.PI * freq / rate;
            data[i] = Mathf.Sin(phase) * 0.3f;
        }
        AudioClip c = AudioClip.Create("siren", data.Length, 1, rate, false);
        c.SetData(data, 0);
        return c;
    }
}
