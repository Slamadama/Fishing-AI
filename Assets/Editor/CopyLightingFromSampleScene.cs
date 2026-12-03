// Unity stores fog and environment lighting per scene, so a new loading-screen scene starts
// with the defaults. This copies SampleScene's fog, ambient light, skybox, reflection and sun
// into whichever scene is open, without opening or touching SampleScene.
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class CopyLightingFromSampleScene
{
    private const string SourcePath = "Assets/Scenes/SampleScene.unity";
    private const string Number = @"[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?";

    [MenuItem("Tools/Fishing AI/Copy Fog And Lighting From SampleScene")]
    private static void CopyFromSampleScene()
    {
        Scene target = SceneManager.GetActiveScene();

        if (!target.IsValid() || string.IsNullOrEmpty(target.path))
        {
            Debug.LogError("[Lighting] There is no saved scene open to copy into.");
            return;
        }

        if (target.path == SourcePath)
        {
            Debug.LogWarning("[Lighting] Open the loading screen scene first, then run this.");
            return;
        }

        if (!File.Exists(SourcePath))
        {
            Debug.LogError("[Lighting] Could not find " + SourcePath);
            return;
        }

        string yaml = File.ReadAllText(SourcePath);
        string settings = ExtractBlock(yaml, "RenderSettings:");

        if (string.IsNullOrEmpty(settings))
        {
            Debug.LogError("[Lighting] Could not read the RenderSettings block from SampleScene.");
            return;
        }

        ApplyRenderSettings(settings);

        Light sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None)
            .FirstOrDefault(light => light.type == LightType.Directional);

        long sunId = ReadLong(settings, "m_Sun", 0);
        string lightBlock = sunId != 0 ? ExtractBlock(yaml, "--- !u!108 &" + sunId) : null;

        if (sun == null)
        {
            Debug.LogWarning("[Lighting] No Directional Light in this scene, so the sun was not copied.");
        }
        else if (string.IsNullOrEmpty(lightBlock))
        {
            Debug.LogWarning("[Lighting] Could not read the sun from SampleScene; only fog and ambient were copied.");
        }
        else
        {
            ApplySun(yaml, lightBlock, sun);
        }

        EditorSceneManager.MarkSceneDirty(target);

        Debug.Log($"[Lighting] Copied fog, ambient light, skybox and sun from SampleScene into " +
                  $"'{target.name}'. Save the scene (Ctrl+S) to keep it.");
    }

    private static void ApplyRenderSettings(string block)
    {
        RenderSettings.fog = ReadBool(block, "m_Fog", RenderSettings.fog);
        RenderSettings.fogColor = ReadColor(block, "m_FogColor", RenderSettings.fogColor);
        RenderSettings.fogMode = (FogMode)ReadInt(block, "m_FogMode", (int)RenderSettings.fogMode);
        RenderSettings.fogDensity = ReadFloat(block, "m_FogDensity", RenderSettings.fogDensity);

        RenderSettings.ambientMode =
            (UnityEngine.Rendering.AmbientMode)ReadInt(block, "m_AmbientMode", (int)RenderSettings.ambientMode);
        RenderSettings.ambientSkyColor = ReadColor(block, "m_AmbientSkyColor", RenderSettings.ambientSkyColor);
        RenderSettings.ambientEquatorColor = ReadColor(block, "m_AmbientEquatorColor", RenderSettings.ambientEquatorColor);
        RenderSettings.ambientGroundColor = ReadColor(block, "m_AmbientGroundColor", RenderSettings.ambientGroundColor);
        RenderSettings.ambientIntensity = ReadFloat(block, "m_AmbientIntensity", RenderSettings.ambientIntensity);
        RenderSettings.subtractiveShadowColor =
            ReadColor(block, "m_SubtractiveShadowColor", RenderSettings.subtractiveShadowColor);

        RenderSettings.skybox = ReadMaterial(block, "m_SkyboxMaterial", RenderSettings.skybox);
        RenderSettings.haloStrength = ReadFloat(block, "m_HaloStrength", RenderSettings.haloStrength);
        RenderSettings.flareStrength = ReadFloat(block, "m_FlareStrength", RenderSettings.flareStrength);
        RenderSettings.flareFadeSpeed = ReadFloat(block, "m_FlareFadeSpeed", RenderSettings.flareFadeSpeed);

        RenderSettings.defaultReflectionMode =
            (UnityEngine.Rendering.DefaultReflectionMode)ReadInt(
                block, "m_DefaultReflectionMode", (int)RenderSettings.defaultReflectionMode);
        RenderSettings.defaultReflectionResolution =
            ReadInt(block, "m_DefaultReflectionResolution", RenderSettings.defaultReflectionResolution);
        RenderSettings.reflectionBounces = ReadInt(block, "m_ReflectionBounces", RenderSettings.reflectionBounces);
        RenderSettings.reflectionIntensity = ReadFloat(block, "m_ReflectionIntensity", RenderSettings.reflectionIntensity);
    }

    private static void ApplySun(string yaml, string block, Light sun)
    {
        string shadows = ExtractShadows(block);
        long gameObjectId = ReadLong(block, "m_GameObject", 0);

        Undo.RecordObject(sun, "Copy Fog And Lighting");
        Undo.RecordObject(sun.transform, "Copy Fog And Lighting");

        sun.color = ReadColor(block, "m_Color", sun.color);
        sun.intensity = ReadFloat(block, "m_Intensity", sun.intensity);
        sun.shadows = (LightShadows)ReadInt(shadows, "m_Type", (int)sun.shadows);
        sun.shadowStrength = ReadFloat(shadows, "m_Strength", sun.shadowStrength);
        sun.shadowBias = ReadFloat(shadows, "m_Bias", sun.shadowBias);
        sun.shadowNormalBias = ReadFloat(shadows, "m_NormalBias", sun.shadowNormalBias);
        sun.shadowNearPlane = ReadFloat(shadows, "m_NearPlane", sun.shadowNearPlane);
        sun.lightmapBakeType = (LightmapBakeType)ReadInt(block, "m_Lightmapping", (int)sun.lightmapBakeType);
        sun.bounceIntensity = ReadFloat(block, "m_BounceIntensity", sun.bounceIntensity);
        sun.colorTemperature = ReadFloat(block, "m_ColorTemperature", sun.colorTemperature);
        sun.useColorTemperature = ReadBool(block, "m_UseColorTemperature", sun.useColorTemperature);
        sun.shapeRadius = ReadFloat(block, "m_ShapeRadius", sun.shapeRadius);
        sun.shadowAngle = ReadFloat(block, "m_ShadowAngle", sun.shadowAngle);

        if (TryReadRotation(yaml, gameObjectId, out Quaternion rotation))
            sun.transform.rotation = rotation;

        RenderSettings.sun = sun;
    }

    private static string ExtractShadows(string lightBlock)
    {
        Match match = Regex.Match(
            lightBlock,
            @"^[ \t]*m_Shadows:[ \t]*\r?\n((?:[ \t]+.*\r?\n)+)",
            RegexOptions.Multiline);

        return match.Success ? match.Groups[1].Value : string.Empty;
    }

    private static bool TryReadRotation(string yaml, long gameObjectId, out Quaternion rotation)
    {
        rotation = Quaternion.identity;

        foreach (Match match in Regex.Matches(yaml, @"^--- !u!4 &-?\d+[ \t]*$", RegexOptions.Multiline))
        {
            string block = ExtractBlockAt(yaml, match.Index);

            if (!block.Contains($"m_GameObject: {{fileID: {gameObjectId}}}"))
                continue;

            Match q = Regex.Match(
                block,
                @"^[ \t]*m_LocalRotation:[ \t]*\{x:[ \t]*(" + Number + @"),[ \t]*y:[ \t]*(" + Number +
                @"),[ \t]*z:[ \t]*(" + Number + @"),[ \t]*w:[ \t]*(" + Number + @")\}",
                RegexOptions.Multiline);

            if (!q.Success)
                return false;

            rotation = new Quaternion(
                ToFloat(q.Groups[1].Value),
                ToFloat(q.Groups[2].Value),
                ToFloat(q.Groups[3].Value),
                ToFloat(q.Groups[4].Value));

            return true;
        }

        return false;
    }

    private static string ExtractBlock(string yaml, string header)
    {
        Match match = Regex.Match(yaml, "^" + Regex.Escape(header) + @"[ \t]*\r?$", RegexOptions.Multiline);
        return match.Success ? ExtractBlockAt(yaml, match.Index) : null;
    }

    private static string ExtractBlockAt(string yaml, int start)
    {
        int next = yaml.IndexOf("\n--- !u!", start, System.StringComparison.Ordinal);
        return next < 0 ? yaml.Substring(start) : yaml.Substring(start, next - start);
    }

    private static float ReadFloat(string block, string key, float fallback)
    {
        Match match = Regex.Match(
            block,
            "^[ \t]*" + Regex.Escape(key) + ":[ \t]*(" + Number + ")",
            RegexOptions.Multiline);

        return match.Success ? ToFloat(match.Groups[1].Value) : fallback;
    }

    private static int ReadInt(string block, string key, int fallback)
    {
        Match match = Regex.Match(
            block,
            "^[ \t]*" + Regex.Escape(key) + @":[ \t]*(-?\d+)",
            RegexOptions.Multiline);

        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : fallback;
    }

    private static long ReadLong(string block, string key, long fallback)
    {
        Match match = Regex.Match(
            block,
            "^[ \t]*" + Regex.Escape(key) + @":[ \t]*\{fileID:[ \t]*(-?\d+)\}",
            RegexOptions.Multiline);

        return match.Success ? long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : fallback;
    }

    private static bool ReadBool(string block, string key, bool fallback)
    {
        Match match = Regex.Match(
            block,
            "^[ \t]*" + Regex.Escape(key) + ":[ \t]*(\\d)",
            RegexOptions.Multiline);

        return match.Success ? match.Groups[1].Value != "0" : fallback;
    }

    private static Color ReadColor(string block, string key, Color fallback)
    {
        Match match = Regex.Match(
            block,
            "^[ \t]*" + Regex.Escape(key) + @":[ \t]*\{r:[ \t]*(" + Number + @"),[ \t]*g:[ \t]*(" + Number +
            @"),[ \t]*b:[ \t]*(" + Number + @"),[ \t]*a:[ \t]*(" + Number + @")\}",
            RegexOptions.Multiline);

        if (!match.Success)
            return fallback;

        return new Color(
            ToFloat(match.Groups[1].Value),
            ToFloat(match.Groups[2].Value),
            ToFloat(match.Groups[3].Value),
            ToFloat(match.Groups[4].Value));
    }

    private static Material ReadMaterial(string block, string key, Material fallback)
    {
        Match match = Regex.Match(
            block,
            "^[ \t]*" + Regex.Escape(key) +
            @":[ \t]*\{fileID:[ \t]*(-?\d+),[ \t]*guid:[ \t]*([0-9a-fA-F]+),[ \t]*type:[ \t]*\d+\}",
            RegexOptions.Multiline);

        if (!match.Success)
            return fallback;

        string guid = match.Groups[2].Value;

        if (guid.Trim('0').Length == 0)
            return null;

        string path = AssetDatabase.GUIDToAssetPath(guid);
        Material material = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<Material>(path);

        return material != null ? material : fallback;
    }

    private static float ToFloat(string value)
    {
        return float.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
