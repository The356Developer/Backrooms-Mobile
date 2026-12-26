using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Headless Editor PlayMode smoke tester & Android Development APK builder.
/// Survives PlayMode Domain Reload cleanly via SessionState + [InitializeOnLoad].
/// </summary>
[InitializeOnLoad]
public static class AutomatedBuildAndPlayTest
{
    private const string ReportPath = @"C:\Users\Youssef356\.gemini\antigravity\brain\09306cf5-8b1e-42db-b897-64a885cb2588\scratch\playtest_report.txt";
    private const string ApkOutputPath = "Builds/Android/BackroomsMobile_DevTest.apk";

    private const string KeyActive = "AutomatedPlayTest_Active";
    private const string KeySceneIdx = "AutomatedPlayTest_SceneIdx";
    private const string KeyErrorCount = "AutomatedPlayTest_ErrorCount";
    private const string KeyAdTested = "AutomatedPlayTest_AdTested";

    private static readonly string[] ScenesToTest =
    {
        "Assets/_Project/Scenes/Menu.unity",
        "Assets/_Project/Scenes/MainLevel.unity",
        "Assets/_Project/Scenes/Level94.unity"
    };

    private static double sceneEnterTime = -1;
    private static double domainStartTime = -1;

    static AutomatedBuildAndPlayTest()
    {
        if (SessionState.GetBool(KeyActive, false))
        {
            domainStartTime = EditorApplication.timeSinceStartup;
            sceneEnterTime = -1;
            Application.logMessageReceived += OnLogReceived;
            EditorApplication.update += OnPlayTestUpdate;
        }
    }

    public static void RunPlayModeSmokeTest()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
        File.WriteAllText(ReportPath, "=== BACKROOMS MOBILE AUTOMATED PLAYTEST REPORT ===\n");

        SessionState.SetBool(KeyActive, true);
        SessionState.SetInt(KeySceneIdx, 0);
        SessionState.SetInt(KeyErrorCount, 0);
        SessionState.SetBool(KeyAdTested, false);

        domainStartTime = EditorApplication.timeSinceStartup;
        sceneEnterTime = -1;

        Application.logMessageReceived += OnLogReceived;
        EditorApplication.update += OnPlayTestUpdate;

        AppendReport("[PlayTest] Opening Menu.unity and entering PlayMode...");
        EditorSceneManager.OpenScene(ScenesToTest[0], OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }

    private static void AppendReport(string line)
    {
        try
        {
            File.AppendAllText(ReportPath, line + "\n");
        }
        catch { }
    }

    private static void OnLogReceived(string condition, string stackTrace, LogType type)
    {
        if (!SessionState.GetBool(KeyActive, false)) return;

        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
        {
            int count = SessionState.GetInt(KeyErrorCount, 0) + 1;
            SessionState.SetInt(KeyErrorCount, count);
            AppendReport($"[ERROR #{count} | {type}] {condition}\n{stackTrace}\n---");
        }
        else if (condition.Contains("[AdManager]") || condition.Contains("[Objective Setup]") || condition.Contains("[Level94]") || condition.Contains("[Backrooms"))
        {
            AppendReport($"[INFO] {condition}");
        }
    }

    private static void OnPlayTestUpdate()
    {
        if (!SessionState.GetBool(KeyActive, false)) return;

        if (EditorApplication.timeSinceStartup - domainStartTime > 90.0)
        {
            int count = SessionState.GetInt(KeyErrorCount, 0) + 1;
            SessionState.SetInt(KeyErrorCount, count);
            AppendReport("[ERROR] Watchdog timeout reached (90s).");
            FinishPlayTest();
            return;
        }

        if (!EditorApplication.isPlaying) return;

        int idx = SessionState.GetInt(KeySceneIdx, 0);
        if (sceneEnterTime < 0)
        {
            sceneEnterTime = EditorApplication.timeSinceStartup;
            AppendReport($"[PlayTest] Active in PlayMode scene #{idx}: {SceneManager.GetActiveScene().name}");
            return;
        }

        double elapsed = EditorApplication.timeSinceStartup - sceneEnterTime;

        // In MainLevel (index 1), test AdManager + Revive flow after 2.0s
        if (idx == 1 && !SessionState.GetBool(KeyAdTested, false) && elapsed >= 2.0)
        {
            SessionState.SetBool(KeyAdTested, true);
            if (AdManager.Instance != null)
            {
                AppendReport($"[PlayTest] AdManager.Instance ready. CanShowRevive={AdManager.Instance.CanShowRevive}");
                AdManager.Instance.ShowRewardedRevive(
                    onReward: () => AppendReport("[PlayTest] ShowRewardedRevive -> onReward callback fired cleanly!"),
                    onFailedOrSkipped: () => AppendReport("[PlayTest] ShowRewardedRevive -> onFailedOrSkipped callback fired.")
                );
            }
            else
            {
                int count = SessionState.GetInt(KeyErrorCount, 0) + 1;
                SessionState.SetInt(KeyErrorCount, count);
                AppendReport("[ERROR] AdManager.Instance was NULL in MainLevel!");
            }
        }

        // Wait 4.5s per scene (allows 2.4s simulated ad to complete in MainLevel too)
        if (elapsed >= 4.5)
        {
            idx++;
            if (idx >= ScenesToTest.Length)
            {
                FinishPlayTest();
                return;
            }

            SessionState.SetInt(KeySceneIdx, idx);
            sceneEnterTime = -1;
            string nextSceneName = Path.GetFileNameWithoutExtension(ScenesToTest[idx]);
            AppendReport($"[PlayTest] Loading scene #{idx}: {nextSceneName}");
            SceneManager.LoadScene(nextSceneName);
        }
    }

    private static void FinishPlayTest()
    {
        SessionState.SetBool(KeyActive, false);
        EditorApplication.update -= OnPlayTestUpdate;
        Application.logMessageReceived -= OnLogReceived;

        int errors = SessionState.GetInt(KeyErrorCount, 0);
        AppendReport($"\n=== PLAYTEST COMPLETE | Total Errors/Exceptions: {errors} ===");

        EditorApplication.isPlaying = false;
        EditorApplication.delayCall += () => EditorApplication.Exit(errors > 0 ? 1 : 0);
    }

    public static void BuildAndroidReleaseAab()
    {
        const string aabPath = "Builds/Android/BackroomsNoExit_Release.aab";
        bool prevAppBundle = EditorUserBuildSettings.buildAppBundle;
        bool prevCustomKeystore = PlayerSettings.Android.useCustomKeystore;

        string storePass = Environment.GetEnvironmentVariable("KEYSTORE_PASS");
        string keyPass = Environment.GetEnvironmentVariable("KEY_PASS");
        if (string.IsNullOrEmpty(storePass))
        {
            Debug.LogError("[AndroidRelease] KEYSTORE_PASS environment variable is not set.");
            EditorApplication.Exit(1);
            return;
        }
        if (string.IsNullOrEmpty(keyPass)) keyPass = storePass;

        try
        {
            EditorUserBuildSettings.buildAppBundle = true;
            EditorUserBuildSettings.development = false;
            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = "H:/Development/Secret keys/user.keystore";
            PlayerSettings.Android.keystorePass = storePass;
            PlayerSettings.Android.keyaliasName = "backrooms";
            PlayerSettings.Android.keyaliasPass = keyPass;
            Directory.CreateDirectory(Path.GetDirectoryName(aabPath));

            var options = new BuildPlayerOptions
            {
                scenes = ScenesToTest,
                locationPathName = aabPath,
                target = BuildTarget.Android,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            Debug.Log($"[AndroidRelease] Result={summary.result}, Size={summary.totalSize / (1024f * 1024f):F1} MB, Errors={summary.totalErrors}, Output={summary.outputPath}");
            EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
        }
        finally
        {
            EditorUserBuildSettings.buildAppBundle = prevAppBundle;
            PlayerSettings.Android.useCustomKeystore = prevCustomKeystore;
        }
    }

    public static void BuildAndroidDevApk()
    {
        bool prevAppBundle = EditorUserBuildSettings.buildAppBundle;
        bool prevCustomKeystore = PlayerSettings.Android.useCustomKeystore;

        try
        {
            EditorUserBuildSettings.buildAppBundle = false;
            PlayerSettings.Android.useCustomKeystore = false; // Sign dev test APK with Android debug key
            Directory.CreateDirectory(Path.GetDirectoryName(ApkOutputPath));

            var options = new BuildPlayerOptions
            {
                scenes = ScenesToTest,
                locationPathName = ApkOutputPath,
                target = BuildTarget.Android,
                options = BuildOptions.Development | BuildOptions.AllowDebugging
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            Debug.Log($"[AndroidBuild] Result={summary.result}, Size={summary.totalSize / (1024f * 1024f):F1} MB, Errors={summary.totalErrors}, Warnings={summary.totalWarnings}, Output={summary.outputPath}");

            EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
        }
        finally
        {
            EditorUserBuildSettings.buildAppBundle = prevAppBundle;
            PlayerSettings.Android.useCustomKeystore = prevCustomKeystore;
        }
    }
}
