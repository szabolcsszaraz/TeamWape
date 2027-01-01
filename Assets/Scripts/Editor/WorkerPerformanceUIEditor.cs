using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

[CustomEditor(typeof(WorkerPerformanceUI))]
public sealed class WorkerPerformanceUIEditor : Editor
{
    private const string PricesField = "upgradePrices";
    private const int FirstTargetLevel = WorkerData.MinPerformanceLevel + 1;
    private const int StepCount = WorkerData.MaxPerformanceLevel - WorkerData.MinPerformanceLevel;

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

        WorkerPerformanceUI[] panels = UnityEngine.Object.FindObjectsByType<WorkerPerformanceUI>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );

        if (panels.Length == 1)
        {
            SyncToLocalBackend(ReadPrices(panels[0]), panels[0]);
        }
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        DrawPropertiesExcluding(serializedObject, "m_Script", PricesField);
        serializedObject.ApplyModifiedProperties();

        var panel = (WorkerPerformanceUI)target;
        int[] prices = ReadPrices(panel);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Worker Upgrade Prices", EditorStyles.boldLabel);

        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            EditorGUI.BeginChangeCheck();
            for (int step = 0; step < StepCount; step++)
            {
                int targetLevel = FirstTargetLevel + step;
                int index = step * 2;

                EditorGUILayout.LabelField($"Level {targetLevel - 1} → {targetLevel}");
                prices[index] = Mathf.Max(
                    0,
                    EditorGUILayout.DelayedIntField("Coins", prices[index])
                );
                prices[index + 1] = Mathf.Max(
                    0,
                    EditorGUILayout.DelayedIntField("Resources", prices[index + 1])
                );
            }

            if (EditorGUI.EndChangeCheck() && SyncToLocalBackend(prices, panel))
            {
                WritePrices(prices);
            }

            if (GUILayout.Button("Sync Prices to Local Backend"))
            {
                SyncToLocalBackend(ReadPrices(panel), panel);
            }
        }
    }

    private static int[] ReadPrices(WorkerPerformanceUI panel)
    {
        int[] prices = new int[StepCount * 2];

        for (int step = 0; step < StepCount; step++)
        {
            panel.GetUpgradePrice(FirstTargetLevel + step, out int coins, out int resources);
            prices[step * 2] = coins;
            prices[step * 2 + 1] = resources;
        }

        return prices;
    }

    private void WritePrices(int[] prices)
    {
        serializedObject.Update();

        SerializedProperty priceList = serializedObject.FindProperty(PricesField);
        priceList.arraySize = StepCount;

        for (int step = 0; step < StepCount; step++)
        {
            SerializedProperty price = priceList.GetArrayElementAtIndex(step);
            price.FindPropertyRelative("coins").intValue = prices[step * 2];
            price.FindPropertyRelative("resources").intValue = prices[step * 2 + 1];
        }

        serializedObject.ApplyModifiedProperties();
    }

    private static bool SyncToLocalBackend(int[] prices, UnityEngine.Object context)
    {
        string backendDirectory = Path.GetFullPath(
            Path.Combine(Application.dataPath, "..", "backend")
        );

        string[] arguments = Array.ConvertAll(
            prices,
            price => price.ToString(CultureInfo.InvariantCulture)
        );

        var startInfo = new ProcessStartInfo
        {
            FileName = "docker",
            Arguments = "compose exec -T api php scripts/set_worker_upgrade_prices.php "
                + string.Join(" ", arguments),
            WorkingDirectory = backendDirectory,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        try
        {
            using (Process process = Process.Start(startInfo))
            {
                if (process != null)
                {
                    if (!process.WaitForExit(8000))
                    {
                        if (!process.HasExited)
                        {
                            process.Kill();
                        }

                        Debug.LogWarning(
                            "[Worker prices] Local backend sync timed out. " +
                            "Try Sync Prices to Local Backend again.",
                            context
                        );
                        return false;
                    }

                    if (process.ExitCode == 0)
                    {
                        return true;
                    }
                }
            }
        }
        catch (Win32Exception error)
        {
            Debug.LogWarning($"[Worker prices] Could not start Docker. {error.Message}", context);
            return false;
        }
        catch (InvalidOperationException error)
        {
            Debug.LogWarning($"[Worker prices] Could not complete Docker sync. {error.Message}", context);
            return false;
        }

        Debug.LogWarning(
            "[Worker prices] Sync failed. Start Docker and rebuild the backend " +
            "so migration 022 and the worker price command are available.",
            context
        );
        return false;
    }
}