#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public static class SplashScreenSetupUtility
{
    const string LogoPath = "Assets/_Project/Art/UI/Logo/game_logo_level0_bacteria_1920x1080.png";

    [MenuItem("Tools/Backrooms/Build & Mobile/Configure Native Splash Screen")]
    public static void ConfigureNativeSplashScreen()
    {
        Sprite logoSprite = AssetDatabase.LoadAssetAtPath<Sprite>(LogoPath);
        Texture2D logoTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(LogoPath);

        if (logoSprite == null && logoTexture == null)
        {
            Debug.LogError($"[SplashScreenSetup] Failed to load logo at '{LogoPath}'.");
            return;
        }

        // Configure PlayerSettings.SplashScreen
        PlayerSettings.SplashScreen.show = true;
        PlayerSettings.SplashScreen.showUnityLogo = false;
        PlayerSettings.SplashScreen.backgroundColor = Color.black;
        PlayerSettings.SplashScreen.animationMode = PlayerSettings.SplashScreen.AnimationMode.Dolly;
        PlayerSettings.SplashScreen.drawMode = PlayerSettings.SplashScreen.DrawMode.AllSequential;

        if (logoSprite != null)
        {
            PlayerSettings.SplashScreenLogo gameLogo = PlayerSettings.SplashScreenLogo.Create(2.5f, logoSprite);
            PlayerSettings.SplashScreen.logos = new PlayerSettings.SplashScreenLogo[] { gameLogo };
            Debug.Log($"[SplashScreenSetup] Set native splash logo with duration 2.5s using {logoSprite.name} (showUnityLogo = false).");
        }

        // Configure native Android Splash Screen through SerializedObject to ensure exact engine property mapping
        Object[] projectSettingsAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
        if (projectSettingsAssets != null && projectSettingsAssets.Length > 0)
        {
            SerializedObject serializedSettings = new SerializedObject(projectSettingsAssets[0]);

            // Ensure showUnitySplashLogo is disabled in ProjectSettings
            SerializedProperty showUnityLogoProp = serializedSettings.FindProperty("m_ShowUnitySplashLogo");
            if (showUnityLogoProp != null)
            {
                showUnityLogoProp.boolValue = false;
            }

            SerializedProperty splashColorProp = serializedSettings.FindProperty("m_SplashScreenBackgroundColor");
            if (splashColorProp != null)
            {
                splashColorProp.colorValue = Color.black;
            }

            SerializedProperty drawModeProp = serializedSettings.FindProperty("m_SplashScreenDrawMode");
            if (drawModeProp != null)
            {
                drawModeProp.intValue = 1; // AllSequential
            }

            // Set Android native splash screen texture and scale
            SerializedProperty androidSplashProp = serializedSettings.FindProperty("androidSplashScreen");
            if (androidSplashProp != null && logoTexture != null)
            {
                androidSplashProp.objectReferenceValue = logoTexture;
            }

            SerializedProperty androidScaleProp = serializedSettings.FindProperty("AndroidSplashScreenScale");
            if (androidScaleProp != null)
            {
                // 0: Center, 1: Scale to fit (letterbox)
                androidScaleProp.intValue = 1;
            }

            serializedSettings.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
            Debug.Log("[SplashScreenSetup] Successfully configured native splash screen (Unity logo removed, Backrooms Bacteria logo active).");

            if (!EditorApplication.isUpdating && !EditorApplication.isCompiling)
            {
                EditorUtility.DisplayDialog(
                    "Native Splash Screen Configured",
                    "The native Android & engine splash screen is configured with the 'Backrooms No Exit' transparent logo!\n\nYou can inspect or preview it anytime in:\nEdit > Project Settings > Player > Splash Image",
                    "OK"
                );
            }
        }
    }
}
#endif
