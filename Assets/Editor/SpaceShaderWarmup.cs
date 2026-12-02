#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class SpaceShaderWarmup
{
    private const string HlslFileName = "SpaceShadows.hlsl";
    private const string WarmupMarkerFile = "Library/SpaceShaderWarmupComplete.txt";
    private const string PrefKeyAutoWarmup = "SpaceLighting_AutoShaderWarmup";
    private const string MenuTogglePath = "Tools/Space Lighting/Auto Warm-Up Shader Cache";
    private const string MenuRunNowPath = "Tools/Space Lighting/Run Warm-Up Now";

    private static readonly int[] StepSizes = { 4, 8, 12, 16 };

    public static bool IsAutoWarmupEnabled
    {
        get => EditorPrefs.GetBool(PrefKeyAutoWarmup, true); // Default ON
        set => EditorPrefs.SetBool(PrefKeyAutoWarmup, value);
    }

    static SpaceShaderWarmup()
    {
        EditorApplication.delayCall += AutoWarmupIfNeeded;
    }

    private static void AutoWarmupIfNeeded()
    {
        if (!IsAutoWarmupEnabled) return;

        // Only run if the marker inside Library/ is missing (e.g. fresh clone or cleared ShaderCache)
        if (!File.Exists(WarmupMarkerFile))
        {
            RunSteppedWarmup();
        }
    }

    [MenuItem(MenuTogglePath)]
    private static void ToggleAutoWarmup()
    {
        IsAutoWarmupEnabled = !IsAutoWarmupEnabled;
        Debug.Log($"[SpaceShaderWarmup] Automatic cache warm-up is now {(IsAutoWarmupEnabled ? "ENABLED" : "DISABLED")}.");
    }

    [MenuItem(MenuTogglePath, true)]
    private static bool ToggleAutoWarmupValidate()
    {
        Menu.SetChecked(MenuTogglePath, IsAutoWarmupEnabled);
        return true;
    }

    [MenuItem(MenuRunNowPath)]
    public static void RunSteppedWarmup()
    {
        string hlslPath = FindHlslAssetPath();
        if (string.IsNullOrEmpty(hlslPath) || !File.Exists(hlslPath))
        {
            Debug.LogWarning($"[SpaceShaderWarmup] Could not find '{HlslFileName}' anywhere in Assets.");
            return;
        }

        List<string> dependentGraphs = FindDependentShaderGraphs(HlslFileName);
        string originalContent = File.ReadAllText(hlslPath);

        try
        {
            for (int i = 0; i < StepSizes.Length; i++)
            {
                int size = StepSizes[i];
                EditorUtility.DisplayProgressBar(
                    "Warming Up Space Shader Cache",
                    $"Compiling {size}x{size} variants across {dependentGraphs.Count} Shader Graph(s)...",
                    (float)(i + 1) / StepSizes.Length
                );

                string steppedContent = ReplaceLoopDefines(originalContent, size, size);
                File.WriteAllText(hlslPath, steppedContent);

                // Synchronously compile the HLSL first
                AssetDatabase.ImportAsset(hlslPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);

                // Synchronously compile every Shader Graph that references SpaceShadows.hlsl
                foreach (string graphPath in dependentGraphs)
                {
                    AssetDatabase.ImportAsset(graphPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                }
            }

            // Write completion marker inside Library/ (automatically resets if Library is deleted)
            File.WriteAllText(WarmupMarkerFile, $"Warmup completed at 16x16 for {dependentGraphs.Count} graph(s).");
            Debug.Log($"[SpaceShaderWarmup] Completed stepped warm-up (16x16) for {dependentGraphs.Count} Shader Graph(s).");
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    private static string FindHlslAssetPath()
    {
        string[] guids = AssetDatabase.FindAssets(Path.GetFileNameWithoutExtension(HlslFileName));
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.EndsWith(HlslFileName, System.StringComparison.OrdinalIgnoreCase))
            {
                return path;
            }
        }
        return null;
    }

    private static List<string> FindDependentShaderGraphs(string hlslFileName)
    {
        var results = new List<string>();
        string[] graphGuids = AssetDatabase.FindAssets("t:ShaderGraphAsset");

        // Fallback search by file extension in case Unity's asset type filter varies across versions
        if (graphGuids.Length == 0)
        {
            string[] allFiles = Directory.GetFiles("Assets", "*.shadergraph", SearchOption.AllDirectories);
            foreach (string file in allFiles)
            {
                string normalizedPath = file.Replace('\\', '/');
                if (File.ReadAllText(normalizedPath).Contains(hlslFileName))
                {
                    results.Add(normalizedPath);
                }
            }
            return results;
        }

        foreach (string guid in graphGuids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (File.Exists(path) && File.ReadAllText(path).Contains(hlslFileName))
            {
                results.Add(path);
            }
        }
        return results;
    }

    private static string ReplaceLoopDefines(string hlsl, int maxLights, int maxOccluders)
    {
        hlsl = Regex.Replace(hlsl, @"#define\s+MAX_LIGHTS\s+\d+", $"#define MAX_LIGHTS {maxLights}");
        hlsl = Regex.Replace(hlsl, @"#define\s+MAX_OCCLUDERS\s+\d+", $"#define MAX_OCCLUDERS {maxOccluders}");
        return hlsl;
    }
}
#endif
