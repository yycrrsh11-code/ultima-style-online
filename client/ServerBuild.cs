using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Injected into the pinned MobileUO checkout by GitHub Actions. No game assets
// or signing material are stored in this repository.
public static class ServerBuild
{
    private const string DefaultProduct = "Ultima Style Online Community";
    private const string DefaultPackage = "com.yycrrsh11.ultimastyleonline";

    public static void BuildAndroid()
    {
        ConfigureCommon();
        ConfigureAndroidSigning();
        Build(BuildTarget.Android, "dist/UltimaStyleOnline.apk");
    }

    public static void BuildWindows()
    {
        ConfigureCommon();
        Build(BuildTarget.StandaloneWindows64, "dist/UltimaStyleOnline.exe");
    }

    private static void ConfigureCommon()
    {
        PlayerSettings.productName = Environment.GetEnvironmentVariable("CLIENT_PRODUCT_NAME") ?? DefaultProduct;
        PlayerSettings.companyName = "yycrrsh11-code community";
        PlayerSettings.bundleVersion = Environment.GetEnvironmentVariable("CLIENT_VERSION") ?? "1.0.0";
        PlayerSettings.SetApplicationIdentifier(
            NamedBuildTarget.Android,
            Environment.GetEnvironmentVariable("CLIENT_PACKAGE_ID") ?? DefaultPackage);
        PlayerSettings.SetApplicationIdentifier(
            NamedBuildTarget.Standalone,
            Environment.GetEnvironmentVariable("CLIENT_PACKAGE_ID") ?? DefaultPackage);
    }

    private static void ConfigureAndroidSigning()
    {
        string keystore = Environment.GetEnvironmentVariable("ANDROID_KEYSTORE_PATH");
        string keystorePassword = Environment.GetEnvironmentVariable("ANDROID_KEYSTORE_PASSWORD");
        string alias = Environment.GetEnvironmentVariable("ANDROID_KEY_ALIAS");
        string aliasPassword = Environment.GetEnvironmentVariable("ANDROID_KEY_ALIAS_PASSWORD");

        if (String.IsNullOrWhiteSpace(keystore) || String.IsNullOrWhiteSpace(keystorePassword) ||
            String.IsNullOrWhiteSpace(alias) || String.IsNullOrWhiteSpace(aliasPassword) || !File.Exists(keystore))
        {
            throw new BuildFailedException("Android signing secrets or keystore are missing.");
        }

        PlayerSettings.Android.useCustomKeystore = true;
        PlayerSettings.Android.keystoreName = keystore;
        PlayerSettings.Android.keystorePass = keystorePassword;
        PlayerSettings.Android.keyaliasName = alias;
        PlayerSettings.Android.keyaliasPass = aliasPassword;
        PlayerSettings.Android.bundleVersionCode = Int32.Parse(
            Environment.GetEnvironmentVariable("ANDROID_VERSION_CODE") ?? "1");
    }

    private static void Build(BuildTarget target, string output)
    {
        string[] scenes = EditorBuildSettings.scenes
            .Where(scene => scene.enabled)
            .Select(scene => scene.path)
            .ToArray();

        if (scenes.Length == 0)
            throw new BuildFailedException("No enabled scenes are configured in EditorBuildSettings.");

        string outputPath = Path.GetFullPath(output);
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
        BuildReport report = BuildPipeline.BuildPlayer(scenes, outputPath, target, BuildOptions.None);
        if (report.summary.result != BuildResult.Succeeded)
            throw new BuildFailedException($"Unity build failed: {report.summary.result}");

        Debug.Log($"Built {target}: {outputPath} ({report.summary.totalSize} bytes)");
    }
}
