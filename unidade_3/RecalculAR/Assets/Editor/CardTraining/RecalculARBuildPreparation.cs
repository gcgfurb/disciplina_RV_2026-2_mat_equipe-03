using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using Unity.InferenceEngine;
using Vuforia;

[InitializeOnLoad]
public static class RecalculARBuildPreparation
{
    const string ScenePath="Assets/Scenes/SampleScene.unity";
    const string ModelPath="Assets/Resources/RecalculAR/cards.onnx";
    const string Pending="RecalculAR.AndroidPreparationPending";
    const string Smoke="RecalculAR.PlaySmokePending";
    static double smokeStart;
    static int smokeFrame;
    static string Root=>Directory.GetParent(Application.dataPath).FullName;
    static RecalculARBuildPreparation() {
        EditorApplication.playModeStateChanged+=PlayChanged;
        EditorApplication.delayCall+=FinishPending;
    }
    [Serializable] sealed class Readiness {
        public bool configured,modelAssigned,licenseConfigured,androidToolsInstalled,development;
        public string scene,activeTarget,backend,architecture,graphicsAPI;
        public string[] errors;
    }
    [Serializable] sealed class SmokeReport {
        public bool passed,framesAdvancing,modelLoaded,canvasPresent,textValid;
        public int controllers,recognizers,interfaces,frameStart,frameEnd;
        public string[] buttons;
    }
    static void Write(string name,object value) {
        Directory.CreateDirectory(Path.Combine(Root,"Logs"));
        File.WriteAllText(Path.Combine(Root,"Logs",name),JsonUtility.ToJson(value,true));
    }
    static BoardMovementRules Board() {
        if(SceneManager.GetActiveScene().path!=ScenePath) throw new InvalidOperationException("Open SampleScene before preparing the test build.");
        var boards=UnityEngine.Object.FindObjectsByType<BoardMovementRules>(FindObjectsInactive.Include,FindObjectsSortMode.None);
        if(boards.Length!=1) throw new InvalidOperationException("Expected exactly one board movement controller.");
        return boards[0];
    }
    static void RequireReferences(UnityEngine.Object component,List<string> errors,params string[] names) {
        var so=new SerializedObject(component);
        foreach(var name in names) {
            var property=so.FindProperty(name);
            if(property==null) {errors.Add(component.name+": missing field "+name);continue;}
            if(property.isArray && property.propertyType!=SerializedPropertyType.String) {
                if(property.arraySize!=2) errors.Add(component.name+": "+name+" must contain both characters.");
                for(int i=0;i<property.arraySize;i++) if(!property.GetArrayElementAtIndex(i).objectReferenceValue) errors.Add(component.name+": unassigned "+name+"["+i+"]");
            } else if(!property.objectReferenceValue) errors.Add(component.name+": unassigned "+name);
        }
    }
    static Readiness Inspect() {
        var errors=new List<string>();var board=Board();var recognizer=board.GetComponent<SentisCardRecognizer>();
        var model=AssetDatabase.LoadAssetAtPath<ModelAsset>(ModelPath);
        bool assigned=recognizer && new SerializedObject(recognizer).FindProperty("modelAsset").objectReferenceValue==model && model;
        RequireReferences(board,errors,"tabuleiro","personagens","colisores","painelAviso","textoAviso");
        if(!board.GetComponent<BoardGrid>() || !board.GetComponent<CommandTurnController>() || !recognizer || !board.GetComponent<CommandTurnUI>()) errors.Add("Missing command/board components.");
        if(!assigned) errors.Add("The trained model is not assigned.");
        if(!UnityEngine.Object.FindAnyObjectByType<VuforiaBehaviour>(FindObjectsInactive.Include)) errors.Add("Missing Vuforia camera.");
        if(!UnityEngine.Object.FindAnyObjectByType<EventSystem>(FindObjectsInactive.Include)) errors.Add("Missing UI EventSystem.");
        var coins=board.GetComponentsInChildren<CoinRoundController>(true);
        if(coins.Length!=1) errors.Add("Expected one coin round controller.");
        foreach(var coin in coins) RequireReferences(coin,errors,"tabuleiro","personagens","colisoresPersonagens","painelConclusao","botaoReiniciar","regrasMovimento");
        bool license=false;
        string config=Path.Combine(Root,"Assets/Resources/VuforiaConfiguration.asset");
        if(File.Exists(config)) {var match=Regex.Match(File.ReadAllText(config),@"(?im)^\s*(?:vuforiaLicenseKey|licenseKey):\s*(\S+)");license=match.Success;}
        if(!license) errors.Add("Vuforia license key is missing.");
        string android=Path.Combine(EditorApplication.applicationContentsPath,"PlaybackEngines/AndroidPlayer");
        bool tools=new[]{"SDK","NDK","OpenJDK"}.All(name=>Directory.Exists(Path.Combine(android,name)));
        if(!tools) errors.Add("Bundled Android tools are missing.");
        return new Readiness {configured=errors.Count==0,modelAssigned=assigned,licenseConfigured=license,androidToolsInstalled=tools,
            scene=ScenePath,activeTarget=EditorUserBuildSettings.activeBuildTarget.ToString(),
            backend=PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android).ToString(),architecture=PlayerSettings.Android.targetArchitectures.ToString(),
            graphicsAPI=string.Join(",",PlayerSettings.GetGraphicsAPIs(BuildTarget.Android).Select(a=>a.ToString())),development=EditorUserBuildSettings.development,errors=errors.ToArray()};
    }
    static void PrepareScene() {
        if(EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play mode before preparing the scene.");
        var board=Board();
        var model=AssetDatabase.LoadAssetAtPath<ModelAsset>(ModelPath);
        if(!model) throw new InvalidOperationException("Trained cards.onnx must be imported first.");
        if(!board.GetComponent<CommandTurnController>()) Undo.AddComponent<CommandTurnController>(board.gameObject);
        var source=board.GetComponent<SentisCardRecognizer>();
        if(!source) source=Undo.AddComponent<SentisCardRecognizer>(board.gameObject);
        var serialized=new SerializedObject(source);serialized.FindProperty("modelAsset").objectReferenceValue=model;serialized.ApplyModifiedProperties();
        if(!board.GetComponent<CommandTurnUI>()) Undo.AddComponent<CommandTurnUI>(board.gameObject);
        var scenes=EditorBuildSettings.scenes.ToList();int index=scenes.FindIndex(s=>s.path==ScenePath);
        if(index<0) scenes.Insert(0,new EditorBuildSettingsScene(ScenePath,true));else scenes[index].enabled=true;
        EditorBuildSettings.scenes=scenes.ToArray();
        EditorSceneManager.MarkSceneDirty(board.gameObject.scene);EditorSceneManager.SaveScene(board.gameObject.scene);
        AssetDatabase.SaveAssets();
    }
    [MenuItem("RecalculAR/Prepare test scene")]
    public static void PrepareTestScene() {
        PrepareScene();var result=Inspect();Write("RecalculAR-build-readiness.json",result);
        if(!result.configured) throw new InvalidOperationException(string.Join("\n",result.errors));
        Debug.Log("RecalculAR test scene saved with model, turn controller and UI components assigned.");
    }
    [MenuItem("RecalculAR/Prepare Android test build")]
    public static void PrepareAndroid() {
        PrepareScene();
        if(!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android,BuildTarget.Android)) throw new InvalidOperationException("Android Build Support is not installed.");
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android,ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures=AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion=(AndroidSdkVersions)Math.Max(29,(int)PlayerSettings.Android.minSdkVersion);
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android,false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,new[]{GraphicsDeviceType.OpenGLES3});
        EditorUserBuildSettings.development=true;EditorUserBuildSettings.buildAppBundle=false;EditorUserBuildSettings.exportAsGoogleAndroidProject=false;
        AssetDatabase.SaveAssets();SessionState.SetBool(Pending,true);
        if(EditorUserBuildSettings.activeBuildTarget!=BuildTarget.Android) {
            if(!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android,BuildTarget.Android)) throw new InvalidOperationException("Android target switch failed.");
        }
        FinishPending();
    }
    static void FinishPending() {
        if(!SessionState.GetBool(Pending,false)) return;
        if(EditorApplication.isCompiling || EditorApplication.isUpdating) {EditorApplication.delayCall+=FinishPending;return;}
        var result=Inspect();result.configured&=EditorUserBuildSettings.activeBuildTarget==BuildTarget.Android;
        Write("RecalculAR-build-readiness.json",result);SessionState.SetBool(Pending,false);
        if(!result.configured) Debug.LogError("RecalculAR Android preparation requires attention: "+string.Join("; ",result.errors));
        else Debug.Log("RecalculAR ready: Android, ARM64, IL2CPP, OpenGL ES 3, Development Build.");
    }
    [MenuItem("RecalculAR/Run Play Mode smoke check")]
    public static void StartSmoke() {
        if(EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("An existing Play session belongs to the user; stop it before starting this check.");
        PrepareScene();SessionState.SetBool(Smoke,true);EditorApplication.isPlaying=true;
    }
    static void PlayChanged(PlayModeStateChange state) {
        if(state==PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Smoke,false)) {
            smokeStart=EditorApplication.timeSinceStartup;smokeFrame=Time.frameCount;EditorApplication.update+=CheckSmoke;
        }
        if(state==PlayModeStateChange.ExitingPlayMode) {EditorApplication.update-=CheckSmoke;SessionState.SetBool(Smoke,false);}
    }
    static void CheckSmoke() {
        if(EditorApplication.timeSinceStartup-smokeStart<3 || Time.frameCount<smokeFrame+3) return;
        EditorApplication.update-=CheckSmoke;
        var controllers=UnityEngine.Object.FindObjectsByType<CommandTurnController>(FindObjectsSortMode.None);
        var recognizers=UnityEngine.Object.FindObjectsByType<SentisCardRecognizer>(FindObjectsSortMode.None);
        var interfaces=UnityEngine.Object.FindObjectsByType<CommandTurnUI>(FindObjectsSortMode.None);
        var canvas=GameObject.Find("CommandCanvas");
        var labels=canvas ? canvas.GetComponentsInChildren<TMPro.TextMeshProUGUI>(true).Select(t=>t.text).ToArray() : Array.Empty<string>();
        var buttons=canvas ? canvas.GetComponentsInChildren<UnityEngine.UI.Button>(true).Select(b=>b.GetComponentInChildren<TMPro.TextMeshProUGUI>().text).ToArray() : Array.Empty<string>();
        var report=new SmokeReport {controllers=controllers.Length,recognizers=recognizers.Length,interfaces=interfaces.Length,
            framesAdvancing=Time.frameCount>smokeFrame+2,modelLoaded=recognizers.Length==1 && recognizers[0].ModelLoaded,
            canvasPresent=canvas,frameStart=smokeFrame,frameEnd=Time.frameCount,buttons=buttons,
            textValid=labels.All(t=>t.IndexOf((char)0x00c3)<0 && t.IndexOf((char)0x00c2)<0)};
        report.passed=report.controllers==1 && report.recognizers==1 && report.interfaces==1 && report.framesAdvancing && report.modelLoaded && report.canvasPresent && report.textValid && buttons.Contains("Executar") && buttons.Contains("Verificar");
        Write("RecalculAR-play-smoke.json",report);SessionState.SetBool(Smoke,false);
        Debug.Log(report.passed ? "RecalculAR Play smoke passed: frames advance, model loaded, command UI present." : "RecalculAR Play smoke FAILED; see Logs/RecalculAR-play-smoke.json.");
        // Leave Play visible for visual inspection; the initiating agent/user stops this session afterward.
    }
    [MenuItem("RecalculAR/Build Android development APK")]
    public static void BuildAPK() {
        var readiness=Inspect();
        if(!readiness.configured || EditorUserBuildSettings.activeBuildTarget!=BuildTarget.Android) throw new InvalidOperationException("Run Prepare Android test build first.");
        string path=Path.Combine(Root,"Builds/Android/RecalculAR-development.apk");Directory.CreateDirectory(Path.GetDirectoryName(path));
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {scenes=EditorBuildSettings.scenes.Where(s=>s.enabled).Select(s=>s.path).ToArray(),locationPathName=path,target=BuildTarget.Android,options=BuildOptions.Development});
        if(report.summary.result!=BuildResult.Succeeded) throw new InvalidOperationException("Android APK build failed: "+report.summary.result);
        Debug.Log("RecalculAR APK built: "+path);
    }
}
