using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

[CustomEditor(typeof(BuildingPrices))]
public sealed class BuildingPricesEditor : Editor
{
    private const int RulesVersion = 1;

    private bool showRepairs = true;
    private bool showUpgrades = true;

    [InitializeOnLoadMethod]
    private static void RegisterPlayModeSync()
    {
        EditorApplication.playModeStateChanged += SyncBeforePlay;
    }

    private static void SyncBeforePlay(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.ExitingEditMode)
        {
            return;
        }

        BuildingPrices[] catalogs = UnityEngine.Object.FindObjectsByType<BuildingPrices>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );

        if (catalogs.Length == 1 && catalogs[0].HasPrices)
        {
            SyncPrices(catalogs[0], catalogs[0].Prices);
        }
        else if (catalogs.Length > 1)
        {
            Debug.LogWarning("[Building prices] Keep one Building Prices component in the loaded scenes.");
        }
    }

    public override void OnInspectorGUI()
    {
        var catalog = (BuildingPrices)target;

        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            if (GUILayout.Button("Load Backend Rules (Keep Prices)"))
            {
                LoadRules(catalog);
            }

            if (!catalog.HasPrices)
            {
                EditorGUILayout.HelpBox(
                    "Load the existing prices and rules from the local backend first.",
                    MessageType.Info
                );
                return;
            }

            bool hasRules = catalog.Prices.rules_version == RulesVersion;
            if (!hasRules)
            {
                EditorGUILayout.HelpBox(
                    "Load the backend rules to edit durations and requirements. Saved prices will be kept.",
                    MessageType.Info
                );
            }

            var editedPrices = JsonUtility.FromJson<BuildingPrices.PriceList>(
                JsonUtility.ToJson(catalog.Prices)
            );

            EditorGUI.BeginChangeCheck();
            DrawRepairPrices(editedPrices, hasRules);
            DrawUpgradePrices(editedPrices, hasRules);

            if (EditorGUI.EndChangeCheck() && SyncPrices(catalog, editedPrices))
            {
                SaveToScene(catalog, editedPrices);
            }

            if (GUILayout.Button("Sync Prices and Rules to Local Backend"))
            {
                SyncPrices(catalog, catalog.Prices);
            }
        }
    }

    private void DrawRepairPrices(BuildingPrices.PriceList prices, bool hasRules)
    {
        showRepairs = EditorGUILayout.Foldout(showRepairs, "Repair Prices and Rules", true);
        if (!showRepairs)
        {
            return;
        }

        using (new EditorGUI.IndentLevelScope())
        {
            foreach (BuildingPrices.RepairPrice price in prices.repairs)
            {
                EditorGUILayout.LabelField(price.building_key, EditorStyles.boldLabel);
                DrawPriceFields(ref price.coins, ref price.resources);

                if (hasRules)
                {
                    price.duration_seconds = Mathf.Max(
                        0,
                        EditorGUILayout.DelayedIntField("Repair Seconds", price.duration_seconds)
                    );
                    price.required_completed_waves = Mathf.Max(
                        0,
                        EditorGUILayout.DelayedIntField("Completed Waves", price.required_completed_waves)
                    );
                }
            }
        }
    }

    private void DrawUpgradePrices(BuildingPrices.PriceList prices, bool hasRules)
    {
        showUpgrades = EditorGUILayout.Foldout(showUpgrades, "Upgrade Prices and Rules", true);
        if (!showUpgrades)
        {
            return;
        }

        using (new EditorGUI.IndentLevelScope())
        {
            string previousKey = null;

            foreach (BuildingPrices.UpgradePrice price in prices.upgrades)
            {
                if (price.building_key != previousKey)
                {
                    EditorGUILayout.LabelField(price.building_key, EditorStyles.boldLabel);
                    previousKey = price.building_key;
                }

                EditorGUILayout.LabelField($"Level {price.target_level - 1} → {price.target_level}");
                DrawPriceFields(ref price.coins, ref price.resources);

                if (hasRules)
                {
                    price.duration_seconds = Mathf.Max(
                        0,
                        EditorGUILayout.DelayedIntField("Upgrade Seconds", price.duration_seconds)
                    );
                    price.required_resort_level = Mathf.Max(
                        1,
                        EditorGUILayout.DelayedIntField("Minimum Resort Level", price.required_resort_level)
                    );
                }
            }
        }
    }

    private static void DrawPriceFields(ref int coins, ref int resources)
    {
        coins = Mathf.Max(0, EditorGUILayout.DelayedIntField("Coins", coins));
        resources = Mathf.Max(0, EditorGUILayout.DelayedIntField("Resources", resources));
    }

    private static void LoadRules(BuildingPrices catalog)
    {
        if (!RunPriceCommand(catalog, "--read", null, out string output))
        {
            return;
        }

        try
        {
            var imported = JsonUtility.FromJson<BuildingPrices.PriceList>(output);
            if (imported == null || imported.rules_version != RulesVersion ||
                imported.repairs == null || imported.upgrades == null)
            {
                Debug.LogWarning("[Building prices] Rebuild the backend to load prices and rules.", catalog);
                return;
            }

            if (catalog.HasPrices)
            {
                PreserveSavedPrices(catalog.Prices, imported);
            }

            if (SyncPrices(catalog, imported))
            {
                SaveToScene(catalog, imported);
            }
        }
        catch (ArgumentException error)
        {
            Debug.LogWarning($"[Building prices] Could not read the building rules. {error.Message}", catalog);
        }
    }

    private static void PreserveSavedPrices(
        BuildingPrices.PriceList saved,
        BuildingPrices.PriceList imported
    )
    {
        foreach (BuildingPrices.RepairPrice repair in imported.repairs)
        {
            BuildingPrices.RepairPrice previous = Array.Find(
                saved.repairs,
                entry => entry != null && entry.building_key == repair.building_key
            );

            if (previous != null)
            {
                repair.coins = previous.coins;
                repair.resources = previous.resources;
            }
        }

        foreach (BuildingPrices.UpgradePrice upgrade in imported.upgrades)
        {
            BuildingPrices.UpgradePrice previous = Array.Find(
                saved.upgrades,
                entry => entry != null &&
                    entry.building_key == upgrade.building_key &&
                    entry.target_level == upgrade.target_level
            );

            if (previous != null)
            {
                upgrade.coins = previous.coins;
                upgrade.resources = previous.resources;
            }
        }
    }

    private static void SaveToScene(BuildingPrices catalog, BuildingPrices.PriceList prices)
    {
        Undo.RecordObject(catalog, "Change building prices and rules");
        catalog.SetPrices(prices);
        EditorUtility.SetDirty(catalog);
        EditorSceneManager.MarkSceneDirty(catalog.gameObject.scene);
    }

    private static bool SyncPrices(BuildingPrices catalog, BuildingPrices.PriceList prices)
    {
        return RunPriceCommand(catalog, "", JsonUtility.ToJson(prices), out _);
    }

    private static bool RunPriceCommand(
        BuildingPrices catalog,
        string option,
        string input,
        out string output
    )
    {
        output = "";
        string backendDirectory = Path.GetFullPath(
            Path.Combine(Application.dataPath, "..", "backend")
        );

        var startInfo = new ProcessStartInfo
        {
            FileName = "docker",
            Arguments = "compose exec -T api php scripts/set_building_prices.php " + option,
            WorkingDirectory = backendDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        try
        {
            using (Process process = Process.Start(startInfo))
            {
                if (process == null)
                {
                    Debug.LogWarning("[Building prices] Could not start Docker.", catalog);
                    return false;
                }

                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();

                if (input != null)
                {
                    process.StandardInput.WriteLine(input);
                }

                process.StandardInput.Close();

                if (!process.WaitForExit(8000))
                {
                    if (!process.HasExited)
                    {
                        process.Kill();
                    }

                    Debug.LogWarning("[Building prices] The local backend sync timed out.", catalog);
                    return false;
                }

                string errorOutput = stderr.GetAwaiter().GetResult().Trim();
                if (process.ExitCode != 0)
                {
                    Debug.LogWarning($"[Building prices] Docker command failed. {errorOutput}", catalog);
                    return false;
                }

                output = stdout.GetAwaiter().GetResult();
                return true;
            }
        }
        catch (Exception error) when (
            error is Win32Exception || error is IOException || error is InvalidOperationException)
        {
            Debug.LogWarning($"[Building prices] Local backend sync failed. {error.Message}", catalog);
            return false;
        }
    }
}