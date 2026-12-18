using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class WindowsStoreBuild : IProcessSceneWithReport
{
	private const string Intro = "Assets/PocketHero/Scenes/IntroScene.unity";
	private const string Output = "Builds/WindowsStore/x64";

	[MenuItem("Tools/Windows Store/Export UWP x64")]
	public static void Export()
	{
		if (Application.platform != RuntimePlatform.WindowsEditor ||
			!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WSA, BuildTarget.WSAPlayer))
			throw new BuildFailedException("Install Universal Windows Platform Build Support in Unity Hub on Windows.");
		if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WSAPlayer)
			throw new BuildFailedException("Switch the active platform to Universal Windows Platform first.");
		if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
			throw new BuildFailedException("Exit Play mode and wait for Unity to finish importing and compiling.");

		var scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
		if (scenes.FirstOrDefault() != Intro || scenes.Any(path => !File.Exists(path)))
			throw new BuildFailedException("Check the enabled game scenes. IntroScene must come first.");
		if (!Version.TryParse(PlayerSettings.bundleVersion, out var version) ||
			version.Major < 1 || version.Build < 0 || version.Revision > 0 ||
			version.Major > 65535 || version.Minor > 65535 || version.Build > 65535)
			throw new BuildFailedException("Use a Store-compatible Player version such as 1.1.16 (revision reserved by Microsoft).");

		EditorUserBuildSettings.wsaArchitecture = "x64";
		EditorUserBuildSettings.wsaUWPBuildType = WSAUWPBuildType.D3D;
		PlayerSettings.SetScriptingBackend(NamedBuildTarget.WindowsStoreApps, ScriptingImplementation.IL2CPP);
		PlayerSettings.WSA.SetTargetDeviceFamily(PlayerSettings.WSATargetFamily.Desktop, true);
		PlayerSettings.WSA.SetCapability(PlayerSettings.WSACapability.InternetClient, true);
		if (string.IsNullOrWhiteSpace(PlayerSettings.WSA.packageName))
			PlayerSettings.WSA.packageName = "HeroClash";
		PlayerSettings.WSA.packageVersion = new Version(version.Major, version.Minor, version.Build, 0);
		AssetDatabase.SaveAssets();

		Directory.CreateDirectory(Output);
		var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
		{
			target = BuildTarget.WSAPlayer,
			targetGroup = BuildTargetGroup.WSA,
			scenes = scenes,
			locationPathName = Output,
			options = BuildOptions.None
		});
		if (report.summary.result != BuildResult.Succeeded || !Directory.EnumerateFiles(Output, "*.sln").Any())
			throw new BuildFailedException("UWP Visual Studio export failed. Check the Unity Console.");
		Debug.Log("UWP x64 solution exported to " + Path.GetFullPath(Output));
	}

	public int callbackOrder => 0;

	public void OnProcessScene(Scene scene, BuildReport report)
	{
		if (report == null || report.summary.platform != BuildTarget.WSAPlayer || scene.path != Intro) return;

		// LogoMgr normally treats every non-mobile player as an Editor test session.
		var logos = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<LogoMgr>(true)).ToArray();
		if (logos.Length != 1) throw new BuildFailedException("Expected exactly one LogoMgr in IntroScene.");
		using (var settings = new SerializedObject(logos[0]))
		{
			settings.FindProperty("EditorServerLive").boolValue = true;
			settings.FindProperty("localBootstrapUrl").stringValue = GameEnvironment.ProductionUrl;
			var clear = (GameObject)settings.FindProperty("Obj_ClearGsn").objectReferenceValue;
			if (clear == null) throw new BuildFailedException("Missing LogoMgr account reset button in IntroScene.");
			settings.ApplyModifiedPropertiesWithoutUndo();

			// Start briefly activates this control even when the live server is selected.
			var group = clear.GetComponent<CanvasGroup>() ?? clear.AddComponent<CanvasGroup>();
			group.alpha = 0f;
			group.interactable = false;
			group.blocksRaycasts = false;
		}
	}
}
