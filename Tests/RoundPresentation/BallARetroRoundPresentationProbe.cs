#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Inject only into a disposable project. This is a rendering fixture, not a
// gameplay test: scene behaviour is suspended so the authored cameras, materials
// and geometry can be compared with the same image fully open in every view.
[InitializeOnLoad]
public static class BallARetroRoundPresentationAudit
{
    const string Phase = "BallARetro.RoundPresentation.Phase";
    public const string Output = "BallARetro.RoundPresentation.Output";
    static BallARetroRoundPresentationAudit() { EditorApplication.playModeStateChanged += OnState; }
    public static void Run()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-auditOutput");
        if (index < 0 || index + 1 == args.Length) throw new ArgumentException("Missing -auditOutput");
        SessionState.SetString(Output, args[index + 1]);
        SessionState.SetInt(Phase, 1);
        EditorSceneManager.OpenScene("Assets/MainScenes/Main_Scene_Game.unity");
        foreach (var behaviour in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (behaviour != null && behaviour.GetType().Assembly == typeof(KHS_Script_UIImgFunc).Assembly
                && !(behaviour is KHS_Script_UIImgFunc)) behaviour.enabled = false;
        // Unity delivers trigger callbacks to disabled scripts before the audit
        // component starts. This visual fixture must suspend those contacts too.
        foreach (var collider in Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            collider.enabled = false;
        if (args.Contains("-auditNativeEditor"))
        {
            Type gameView = typeof(Editor).Assembly.GetType("UnityEditor.GameView");
            EditorWindow.GetWindow(gameView, false, "Game", false).Repaint();
        }
        EditorApplication.isPlaying = true;
    }
    static void OnState(PlayModeStateChange state)
    {
        if (SessionState.GetInt(Phase, 0) == 1 && state == PlayModeStateChange.EnteredPlayMode)
        {
            SessionState.SetInt(Phase, 2);
            new GameObject("Round presentation audit").AddComponent<BallARetroRoundPresentationProbe>();
        }
    }
    public static void Exit(int code) { SessionState.SetInt(Phase, 0); EditorApplication.Exit(code); }
}

public sealed class BallARetroRoundPresentationProbe : MonoBehaviour
{
    [Serializable] sealed class CaptureState
    {
        public string capture, mode, canvasCamera, viewCamera, material, materialAsset, shader, texture;
        public float planeDistance, progress;
        public int round, sortingOrder, frame, nativeWidth, nativeHeight;
        public bool canvasCameraEnabled, nativeSaved, cameraOnlySaved;
        public Vector3 localPosition;
        public Color imageColor;
    }
    [Serializable] sealed class Report
    {
        public bool success, nativeCapturesAvailable;
        public string[] checks, errors, limitations;
        public CaptureState[] captures;
        public string instrumentation = "Actual game scene render fixture; gameplay scripts, physics contacts and unrelated canvases suspended. Real UIImgFunc.StartRoundFunc opens each authored material. Reference and regression modes are explicit scenarios. Capture never changes Canvas render mode or camera binding. Native ScreenCapture is attempted; camera-only fallback excludes Overlay and is clearly named. This does not replace gameplay/frame-order tests.";
    }
    readonly List<string> checks = new(), errors = new(), limitations = new();
    readonly List<CaptureState> captures = new();
    KHS_Script_UIImgFunc banner;
    KHS_Script_CameraManager manager;
    CJS_Script_CameraSwitcher switcher;
    Canvas canvas;
    Image[] images;
    Material[] materials;
    string output;
    float started, authoredDistance;
    int authoredSort;
    bool finished, tryNative = true;
    RenderMode productionMode;

    void Awake()
    {
        // Disabled gameplay scripts still receive physics trigger callbacks.
        // Freeze before the fixture's first yielded frame, before their Start.
        Time.timeScale = 0f;
        output = SessionState.GetString(BallARetroRoundPresentationAudit.Output, "");
        Directory.CreateDirectory(output);
        started = Time.realtimeSinceStartup;
        Application.logMessageReceived += OnLog;
        StartCoroutine(Guarded());
    }
    void OnLog(string message, string stack, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            errors.Add(message + "\n" + stack);
    }
    void Update()
    {
        if (!finished && Time.realtimeSinceStartup - started > 180)
        { errors.Add("Presentation audit exceeded 180 seconds."); Finish(); }
    }
    IEnumerator Guarded()
    {
        var stack = new Stack<IEnumerator>(); stack.Push(Execute());
        while (!finished && stack.Count > 0)
        {
            var routine = stack.Peek(); bool next;
            try { next = routine.MoveNext(); }
            catch (Exception ex) { errors.Add(ex.ToString()); Finish(); yield break; }
            if (!next) { stack.Pop(); continue; }
            if (routine.Current is IEnumerator nested) stack.Push(nested); else yield return routine.Current;
        }
        if (!finished) Finish();
    }
    void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks.Add(label); }
    static void Write(object target, string field, object value) => target.GetType()
        .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

    IEnumerator Execute()
    {
        yield return null; yield return null;
        Time.timeScale = 0;
        banner = Object.FindFirstObjectByType<KHS_Script_UIImgFunc>();
        manager = Object.FindFirstObjectByType<KHS_Script_CameraManager>(FindObjectsInactive.Include);
        switcher = manager.GetComponent<CJS_Script_CameraSwitcher>();
        canvas = banner.GetComponent<Canvas>();
        images = banner.GetComponentsInChildren<Image>(true).OrderBy(i => i.name).ToArray();
        materials = images.Select(i => i.material).ToArray();
        Check(images.Length == 3 && materials.All(m => m != null), "Three authored round images/materials are present");
        foreach (var other in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (other != canvas) other.enabled = false;
        canvas.enabled = true;
        foreach (var behaviour in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (behaviour != this && behaviour != banner && behaviour.GetType().Assembly == GetType().Assembly)
                behaviour.StopAllCoroutines();
        Write(banner, "holdDuration", 1000f);
        authoredDistance = canvas.planeDistance;
        authoredSort = canvas.sortingOrder;
        productionMode = canvas.renderMode;
        Camera main = manager.cameraGos[0].GetComponent<Camera>();

        // Deliberate comparison scenarios. Capture itself must not convert them.
        for (int round = 0; round < 3; round++)
        {
            yield return Open(round, main);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = main;
            yield return Capture("reference-main-round-" + (round + 1), round, main);
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.worldCamera = null;
            yield return Capture("regression-overlay-round-" + (round + 1), round, main);
        }
        Camera[] views = { main, switcher.mazeCam, manager.cameraGos[1].GetComponent<Camera>(), manager.cameraGos[3].GetComponent<Camera>() };
        string[] labels = { "main", "upper-floor", "plinko", "roulette" };
        for (int view = 0; view < views.Length; view++)
            for (int round = 0; round < 3; round++)
            {
                canvas.renderMode = productionMode;
                canvas.worldCamera = main;
                yield return Open(round, views[view]);
                Check(canvas.renderMode == RenderMode.ScreenSpaceCamera, labels[view] + " round " + (round + 1) + " preserves authored ScreenSpaceCamera rendering");
                Check(canvas.worldCamera == views[view] && canvas.worldCamera.isActiveAndEnabled,
                    labels[view] + " round " + (round + 1) + " binds the active gameplay camera");
                Check(Mathf.Approximately(canvas.planeDistance, authoredDistance) && canvas.sortingOrder == authoredSort,
                    labels[view] + " round " + (round + 1) + " preserves authored distance and sorting");
                Check(images[round].material == materials[round], labels[view] + " round " + (round + 1) + " preserves authored material");
                yield return Capture("fixed-" + labels[view] + "-round-" + (round + 1), round, views[view]);
            }
    }

    IEnumerator Open(int round, Camera view)
    {
        banner.StopAllCoroutines();
        foreach (var image in images) image.gameObject.SetActive(false);
        for (int index = 0; index < manager.cameraGos.Length; index++)
        {
            GameObject go = manager.cameraGos[index];
            go.SetActive(go.GetComponent<Camera>() == view || (view == switcher.mazeCam && index == 0));
            go.GetComponent<Camera>().enabled = go.GetComponent<Camera>() == view;
        }
        switcher.mazeCam.enabled = view == switcher.mazeCam;
        view.gameObject.SetActive(true);
        view.enabled = true;
        var resolver = manager.GetType().GetMethod("GetGameplayCamera", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Camera selected = resolver != null ? (Camera)resolver.Invoke(manager, null) : view;
        Check(selected == view, "Gameplay camera resolver selects " + view.name);
        MethodInfo start = banner.GetType().GetMethod("StartRoundFunc");
        start.Invoke(banner, start.GetParameters().Length == 2 ? new object[] { round, selected } : new object[] { round });
        yield return new WaitForSecondsRealtime(1.15f);
        Check(images[round].gameObject.activeInHierarchy && Mathf.Approximately(materials[round].GetFloat("_Progress"), 1f),
            "Round " + (round + 1) + " opens completely in " + view.name);
    }

    IEnumerator Capture(string name, int round, Camera view)
    {
        Canvas.ForceUpdateCanvases();
        yield return null; yield return null;
        var material = materials[round];
        var state = new CaptureState {
            capture = name, round = round + 1, frame = Time.frameCount,
            mode = canvas.renderMode.ToString(), canvasCamera = canvas.worldCamera != null ? canvas.worldCamera.name : null,
            canvasCameraEnabled = canvas.worldCamera != null && canvas.worldCamera.isActiveAndEnabled,
            viewCamera = view.name, planeDistance = canvas.planeDistance, sortingOrder = canvas.sortingOrder,
            material = material.name, materialAsset = AssetDatabase.GetAssetPath(material), shader = material.shader.name,
            texture = material.GetTexture("_MainTex").name, progress = material.GetFloat("_Progress"),
            localPosition = images[round].rectTransform.localPosition, imageColor = images[round].color
        };
        captures.Add(state);
        if (tryNative)
        {
            string path = Path.Combine(output, name + "-native.png");
            ScreenCapture.CaptureScreenshot(path);
            float deadline = Time.realtimeSinceStartup + 2f;
            while (!File.Exists(path) && Time.realtimeSinceStartup < deadline) yield return null;
            yield return null;
            state.nativeSaved = File.Exists(path) && new FileInfo(path).Length > 100;
            if (state.nativeSaved)
            {
                var texture = new Texture2D(2, 2);
                texture.LoadImage(File.ReadAllBytes(path));
                state.nativeWidth = texture.width; state.nativeHeight = texture.height;
                Object.Destroy(texture);
            }
            else
            {
                tryNative = false;
                limitations.Add("Native ScreenCapture produced no PNG in this batch-mode editor. Overlay appearance is not represented by camera-only captures; no render-mode conversion was used to manufacture a comparison.");
            }
        }
        if (canvas.renderMode == RenderMode.ScreenSpaceCamera)
        {
            CaptureCameraOnly(name, view);
            state.cameraOnlySaved = true;
        }
        File.WriteAllText(Path.Combine(output, name + "-state.json"), JsonUtility.ToJson(state, true));
    }

    void CaptureCameraOnly(string name, Camera camera)
    {
        var target = RenderTexture.GetTemporary(1920, 1080, 24);
        var previousTarget = camera.targetTexture;
        var previousActive = RenderTexture.active;
        float previousAspect = camera.aspect;
        Texture2D pixels = null;
        RenderPipelineManager.beginCameraRendering += EmitUI;
        try
        {
            camera.targetTexture = target;
            camera.aspect = 1920f / 1080f;
            Canvas.ForceUpdateCanvases();
            RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
            RenderTexture.active = target;
            pixels = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            pixels.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); pixels.Apply();
            File.WriteAllBytes(Path.Combine(output, name + "-camera-only.png"), pixels.EncodeToPNG());
        }
        finally
        {
            RenderPipelineManager.beginCameraRendering -= EmitUI;
            camera.targetTexture = previousTarget; camera.aspect = previousAspect;
            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(target);
            if (pixels) Object.Destroy(pixels);
            Canvas.ForceUpdateCanvases();
        }
    }
    static void EmitUI(ScriptableRenderContext context, Camera camera) => ScriptableRenderContext.EmitGeometryForCamera(camera);
    void Finish()
    {
        if (finished) return;
        finished = true;
        Application.logMessageReceived -= OnLog;
        File.WriteAllText(Path.Combine(output, "round-presentation-audit.json"), JsonUtility.ToJson(new Report {
            success = errors.Count == 0, nativeCapturesAvailable = captures.Count > 0 && captures.All(c => c.nativeSaved),
            checks = checks.ToArray(), errors = errors.ToArray(), limitations = limitations.ToArray(), captures = captures.ToArray()
        }, true));
        BallARetroRoundPresentationAudit.Exit(errors.Count == 0 ? 0 : 1);
    }
}
#endif
