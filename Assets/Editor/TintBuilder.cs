using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

public static class TintBuilder{
    static void SetApplicationIcon(){
        const string importPath="Assets/Editor/ApplicationIcon.png";
        var icon=AssetDatabase.LoadAssetAtPath<Texture2D>(importPath);
        if(!icon)throw new FileNotFoundException("Missing application icon",importPath);
        PlayerSettings.SetIcons(NamedBuildTarget.Unknown,new[]{icon},IconKind.Any);
    }
    public static void Configure(){
        SetApplicationIcon();
        PlayerSettings.companyName="Tint Studio";
        PlayerSettings.productName="TINT";
        PlayerSettings.bundleVersion="3.2";
        PlayerSettings.colorSpace=ColorSpace.Linear;
        PlayerSettings.fullScreenMode=FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth=1760;
        PlayerSettings.defaultScreenHeight=990;
        PlayerSettings.resizableWindow=true;
        PlayerSettings.runInBackground=false;
        PlayerSettings.SplashScreen.show=false;
        PlayerSettings.usePlayerLog=true;
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone,ScriptingImplementation.Mono2x);
        PlayerSettings.SetApiCompatibilityLevel(NamedBuildTarget.Standalone,ApiCompatibilityLevel.NET_Standard);
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64,false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,new[]{GraphicsDeviceType.Direct3D11});
        AssetDatabase.SaveAssets();
        Debug.Log("TINT configured for Windows standalone. Supported: "+BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone,BuildTarget.StandaloneWindows64));
    }
    [MenuItem("Tools/TINT/Build Windows")]
    public static void Build(){BuildPlayer(false);}
    public static void BuildChecks(){BuildPlayer(true);}

    static void BuildPlayer(bool checks){
        Configure();
        string output=Path.GetFullPath(Path.Combine(Application.dataPath,"..","Build",checks?"Checks":"Windows","TINT.exe"));
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        // The scene, materials and icon ship with the project. Check them here
        // so a build never regenerates or overwrites a hand-edited scene.
        const string scene="Assets/Counter.unity";
        if(!AssetDatabase.LoadAssetAtPath<SceneAsset>(scene))throw new FileNotFoundException("Missing counter scene",scene);
        foreach(string key in new[]{"Standard","TINT/SoftContact","TINT/WetCoating","TINT/WetTransport","Unlit/Color","Unlit/Texture","Legacy Shaders/Transparent/Diffuse"}){
            var shader=Shader.Find(key);
            if(shader==null||ShaderUtil.ShaderHasError(shader))throw new Exception("Missing or invalid shader "+key);
            var path="Assets/Resources/"+key.Replace('/','-')+".mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!material||material.shader!=shader)throw new Exception("Check retained material "+path);
        }
        BuildPlayerOptions build=new BuildPlayerOptions{
            scenes=new[]{scene},locationPathName=output,target=BuildTarget.StandaloneWindows64,
            options=BuildOptions.StrictMode
        };
        if(checks)build.extraScriptingDefines=new[]{"TINT_QA"};
        var result=BuildPipeline.BuildPlayer(build);
        Debug.Log("TINT windows build result "+result.summary.result+" / "+result.summary.totalSize);
        if(result.summary.result!=BuildResult.Succeeded)throw new Exception("Windows player build failed");
    }
}
