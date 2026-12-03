// Adds a Play button to the active scene, beside the lamp in the main menu.
// It edits the open scene in memory, so unsaved work in Unity is kept.
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

internal static class CreateMainMenuPlayButton
{
    private const string ButtonPrefabPath = "Assets/Button.prefab";
    private const string MainMenuPath = "Assets/Scenes/Main Menu.unity";
    private const string AutoRunKey = "FishingAI.PlayButtonTextOnly";

    // Adds or updates the button on the first compile after these scripts change.
    [InitializeOnLoadMethod]
    private static void AutoAddOnce()
    {
        if (SessionState.GetBool(AutoRunKey, false))
            return;

        SessionState.SetBool(AutoRunKey, true);
        EditorApplication.delayCall += TryAutoAdd;
    }

    private static void TryAutoAdd()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        if (SceneManager.GetActiveScene().path != MainMenuPath)
            return;

        MainMenuPlayButton existing = Object.FindAnyObjectByType<MainMenuPlayButton>();

        // Already done: the Play button has no background image.
        if (existing != null && existing.GetComponent<Image>() == null)
            return;

        Create();
    }

    [MenuItem("Tools/Fishing AI/Create Play Button By Lamp")]
    private static void Create()
    {
        Scene scene = SceneManager.GetActiveScene();

        if (EditorApplication.isPlaying)
        {
            Debug.LogError("[Menu] Stop play mode first; the button would be lost when play ends.");
            return;
        }

        if (!scene.IsValid() || string.IsNullOrEmpty(scene.path))
        {
            Debug.LogError("[Menu] Open the main menu scene first.");
            return;
        }

        Camera camera = Camera.main;

        if (camera == null)
        {
            Debug.LogError("[Menu] The scene has no Main Camera, so the button cannot be placed.");
            return;
        }

        Light lamp = FindLamp();

        if (lamp == null)
        {
            Debug.LogError("[Menu] Could not find a lamp. Add the fonar prefab (its point light) first.");
            return;
        }

        Canvas canvas = FindCanvas();

        if (canvas == null)
            canvas = CreateCanvas();

        EnsureEventSystem();
        RemoveOldButton();

        GameObject button = CreateButton(canvas.transform);
        PlaceBeside(button.GetComponent<RectTransform>(), lamp.transform.position, camera);

        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = button;

        Debug.Log($"[Menu] Added a Play button beside '{lamp.transform.root.name}'. " +
                  "Save the scene (Ctrl+S) to keep it.");
    }

    // The lamp prefab's lantern light is a point light, so the directional sun is skipped.
    private static Light FindLamp()
    {
        Light fallback = null;

        foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (light.type == LightType.Directional)
                continue;

            string root = light.transform.root.name.ToLowerInvariant();

            if (root.Contains("lamp") || root.Contains("fonar") || root.Contains("lantern"))
                return light;

            if (fallback == null)
                fallback = light;
        }

        return fallback;
    }

    private static Canvas FindCanvas()
    {
        foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (canvas.isRootCanvas && canvas.renderMode == RenderMode.ScreenSpaceOverlay)
                return canvas;
        }

        return null;
    }

    private static Canvas CreateCanvas()
    {
        GameObject go = new GameObject(
            "Menu Canvas",
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster));

        Undo.RegisterCreatedObjectUndo(go, "Create Menu Canvas");

        Canvas canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        CanvasScaler scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        return canvas;
    }

    private static void EnsureEventSystem()
    {
        if (Object.FindAnyObjectByType<EventSystem>() != null)
            return;

        GameObject go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        Undo.RegisterCreatedObjectUndo(go, "Create EventSystem");
    }

    private static void RemoveOldButton()
    {
        foreach (MainMenuPlayButton old in Object.FindObjectsByType<MainMenuPlayButton>(FindObjectsSortMode.None))
        {
            if (old.gameObject.name == "Play Button")
                Undo.DestroyObjectImmediate(old.gameObject);
        }
    }

    private static GameObject CreateButton(Transform parent)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ButtonPrefabPath);
        GameObject button;

        if (prefab != null)
        {
            button = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            Undo.RegisterCreatedObjectUndo(button, "Create Play Button");
        }
        else
        {
            button = new GameObject(
                "Play Button",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image),
                typeof(Button));

            button.transform.SetParent(parent, false);
            Undo.RegisterCreatedObjectUndo(button, "Create Play Button");
        }

        button.name = "Play Button";

        RectTransform rect = (RectTransform)button.transform;
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(260f, 84f);

        TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);

        if (label != null)
        {
            label.text = "Play";
            label.fontSize = 56f;
            label.fontStyle = FontStyles.Bold;
            label.color = Color.white;
        }

        // Leave only the word: drop the button's background and tint the text instead.
        Image background = button.GetComponent<Image>();

        if (background != null && label != null)
            Undo.DestroyObjectImmediate(background);

        MainMenuPlayButton play = button.GetComponent<MainMenuPlayButton>();

        if (play == null)
            play = button.AddComponent<MainMenuPlayButton>();

        Button click = button.GetComponent<Button>();

        if (label != null)
            click.targetGraphic = label;

        UnityEventTools.AddPersistentListener(click.onClick, play.Play);

        return button;
    }

    private static void PlaceBeside(RectTransform button, Vector3 worldPoint, Camera camera)
    {
        Vector3 viewport = camera.WorldToViewportPoint(worldPoint);

        if (viewport.z <= 0f)
        {
            Debug.LogWarning("[Menu] The lamp is behind the camera, so the button was centered instead.");
            viewport = new Vector3(0.5f, 0.5f, 1f);
        }

        // Anchor to the lamp's spot on screen so the button stays beside it at any resolution.
        Vector2 anchor = new Vector2(viewport.x, viewport.y);
        button.anchorMin = anchor;
        button.anchorMax = anchor;
        button.anchoredPosition = new Vector2(button.sizeDelta.x * 0.5f + 60f, 0f);

        ClampToCanvas(button);
    }

    private static void ClampToCanvas(RectTransform button)
    {
        Canvas canvas = button.GetComponentInParent<Canvas>();
        RectTransform canvasRect = (RectTransform)canvas.transform;

        Canvas.ForceUpdateCanvases();

        Vector2 canvasSize = canvasRect.rect.size;

        if (canvasSize.x <= 0f || canvasSize.y <= 0f)
            canvasSize = new Vector2(1920f, 1080f);

        Vector2 anchor = (button.anchorMin + button.anchorMax) * 0.5f;
        Vector2 anchorPixels = (anchor - new Vector2(0.5f, 0.5f)) * canvasSize;
        Vector2 position = anchorPixels + button.anchoredPosition;

        Vector2 half = canvasSize * 0.5f;
        Vector2 halfButton = button.sizeDelta * 0.5f;
        const float margin = 24f;

        position.x = Mathf.Clamp(
            position.x, -half.x + halfButton.x + margin, half.x - halfButton.x - margin);
        position.y = Mathf.Clamp(
            position.y, -half.y + halfButton.y + margin, half.y - halfButton.y - margin);

        button.anchoredPosition = position - anchorPixels;
    }
}
