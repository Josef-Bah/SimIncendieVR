using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Small helpers shared by the Flood editor tools.</summary>
public static class FloodEditorUtil
{
    public const string PrefabDir = "Assets/Prefabs/Flood";
    public const string CharacterDir = "Assets/Prefabs/Flood/Characters";
    public const string GeneratedDir = "Assets/Generated";

    public static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    public static Shader Lit { get { return Shader.Find("Universal Render Pipeline/Lit"); } }

    /// <summary>Creates (or updates) an opaque URP/Lit material saved in Assets/Generated.</summary>
    public static Material MakeMaterial(string name, Color color, float smoothness = 0.25f, float metallic = 0f)
    {
        EnsureFolder(GeneratedDir);
        string path = $"{GeneratedDir}/{name}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Lit); AssetDatabase.CreateAsset(m, path); }
        m.shader = Lit;
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_Metallic", metallic);
        EditorUtility.SetDirty(m);
        return m;
    }

    public static Material MakeEmissiveMaterial(string name, Color color, Color emission)
    {
        Material m = MakeMaterial(name, color, 0.3f);
        m.EnableKeyword("_EMISSION");
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        m.SetColor("_EmissionColor", emission);
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>Semi transparent URP/Lit material (the flood water).</summary>
    public static Material MakeTransparentMaterial(string name, Color color, Texture2D tex)
    {
        Material m = MakeMaterial(name, color, 0.92f, 0f);
        m.SetFloat("_Surface", 1f);             // transparent
        m.SetFloat("_Blend", 0f);               // alpha
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Cull", 2f);                // back-face cull avoids double-sided overlap
        m.SetFloat("_ReceiveShadows", 0f);
        m.EnableKeyword("_RECEIVE_SHADOWS_OFF");
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetShaderPassEnabled("ShadowCaster", false);
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        if (tex != null) { m.SetTexture("_BaseMap", tex); m.mainTexture = tex; }
        EditorUtility.SetDirty(m);
        return m;
    }

    public static Material MakeUnlitParticleMaterial(string name, Color color)
    {
        EnsureFolder(GeneratedDir);
        string path = $"{GeneratedDir}/{name}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (m == null) { m = new Material(s); AssetDatabase.CreateAsset(m, path); }
        m.shader = s;
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        m.SetColor("_BaseColor", color);
        Texture2D soft = SoftDotTexture();
        m.SetTexture("_BaseMap", soft);
        m.mainTexture = soft;
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>A soft round particle sprite (white with a radial alpha fall-off), saved in Assets/Generated.</summary>
    public static Texture2D SoftDotTexture()
    {
        EnsureFolder(GeneratedDir);
        string path = $"{GeneratedDir}/SoftDot.png";
        Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (existing != null) return existing;

        const int N = 64;
        var t = new Texture2D(N, N, TextureFormat.RGBA32, false);
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(N / 2f - 0.5f, N / 2f - 0.5f)) / (N / 2f);
                float a = Mathf.Clamp01(1f - d);
                a = a * a * (3f - 2f * a);                      // smoothstep fall-off
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        t.Apply();
        File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.alphaIsTransparency = true;
        imp.mipmapEnabled = false;
        imp.wrapMode = TextureWrapMode.Clamp;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    /// <summary>
    /// Asset-store packs are often made for the built-in pipeline (shader "Standard") and render magenta in URP.
    /// This does what Edit > Rendering > Materials > Convert does: moves colour / textures / smoothness / emission
    /// of every Standard material under <paramref name="folder"/> to URP/Lit. Returns the number converted.
    /// </summary>
    public static int UpgradeMaterialsToUrp(string folder)
    {
        int count = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null || m.shader == null || !m.shader.name.StartsWith("Standard")) continue;

            Color color = m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
            Texture main = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
            Vector2 tiling = m.HasProperty("_MainTex") ? m.GetTextureScale("_MainTex") : Vector2.one;
            Vector2 offset = m.HasProperty("_MainTex") ? m.GetTextureOffset("_MainTex") : Vector2.zero;
            Texture bump = m.HasProperty("_BumpMap") ? m.GetTexture("_BumpMap") : null;
            float smooth = m.HasProperty("_Glossiness") ? m.GetFloat("_Glossiness") : 0.4f;
            float metal = m.HasProperty("_Metallic") ? m.GetFloat("_Metallic") : 0f;
            bool emissive = m.IsKeywordEnabled("_EMISSION");
            Color emission = m.HasProperty("_EmissionColor") ? m.GetColor("_EmissionColor") : Color.black;
            Texture emissionMap = m.HasProperty("_EmissionMap") ? m.GetTexture("_EmissionMap") : null;
            float mode = m.HasProperty("_Mode") ? m.GetFloat("_Mode") : 0f;     // 0 opaque, 1 cutout, 2 fade, 3 transparent
            float cutoff = m.HasProperty("_Cutoff") ? m.GetFloat("_Cutoff") : 0.5f;

            m.shader = Lit;
            m.SetColor("_BaseColor", color);
            m.SetTexture("_BaseMap", main);
            m.SetTextureScale("_BaseMap", tiling);
            m.SetTextureOffset("_BaseMap", offset);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            if (bump != null) { m.SetTexture("_BumpMap", bump); m.EnableKeyword("_NORMALMAP"); }
            if (emissive)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission);
                if (emissionMap != null) m.SetTexture("_EmissionMap", emissionMap);
            }
            if (mode >= 2f)           // glass / fade: alpha blended
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
                m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.SetShaderPassEnabled("ShadowCaster", false);
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            else if (mode == 1f)      // cut-out
            {
                m.SetFloat("_AlphaClip", 1f);
                m.SetFloat("_Cutoff", cutoff);
                m.EnableKeyword("_ALPHATEST_ON");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }
            EditorUtility.SetDirty(m);
            count++;
        }
        AssetDatabase.SaveAssets();
        return count;
    }

    /// <summary>Combined renderer bounds of a hierarchy (world space).</summary>
    public static Bounds GetBounds(GameObject go)
    {
        Renderer[] rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }
}
