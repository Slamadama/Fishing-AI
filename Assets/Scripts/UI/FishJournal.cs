// Builds the journal button and collection page, and lights up a species the first time one is speared.
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class FishJournal : MonoBehaviour
{
    // The rest of the game reads the journal through these.
    public static FishJournal Instance { get; private set; }
    public static bool IsOpen { get; private set; }

    // True while the player has released the mouse to click UI; mouselook pauses with it.
    public static bool CursorFree { get; private set; }

    public bool AllCollected { get { return m_Entries.Count > 0 && m_Collected.Count >= m_Entries.Count; } }
    public int CollectedCount { get { return m_Collected.Count; } }
    public int SpeciesCount { get { return m_Entries.Count; } }

    private const string JournalResourcePath = "UI/Journal";

    private static readonly Color Ink = new Color(0.20f, 0.15f, 0.10f, 1f);
    private static readonly Color FadedInk = new Color(0.30f, 0.24f, 0.17f, 0.72f);
    private static readonly Color Parchment = new Color(0.91f, 0.86f, 0.73f, 0.97f);
    private static readonly Color SlotLocked = new Color(0.06f, 0.05f, 0.04f, 0.05f);
    private static readonly Color SlotFound = new Color(1f, 0.94f, 0.70f, 0.55f);

    private class Entry
    {
        public string Name;
        public Sprite Sprite;
        public Image Icon;
        public Image Slot;
        public TMP_Text Label;
    }

    private FishSpawner m_Spawner;
    private readonly HashSet<string> m_Collected = new HashSet<string>();
    private readonly List<Entry> m_Entries = new List<Entry>();

    private GameObject m_Panel;
    private GameObject m_Button;
    private RectTransform m_Book;
    private TMP_Text m_Progress;
    private TMP_Text m_Footer;
    private bool m_CursorWasFree;

    // No scene edits: the UI is created after the scene loads, but only where a lake spawner exists.
    // AfterSceneLoad only fires for the first scene, so later scene loads are handled by the event.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        TryCreate();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        TryCreate();
    }

    private static void TryCreate()
    {
        if (Instance != null) return;
        if (FindAnyObjectByType<FishSpawner>() == null) return;

        Canvas canvas = FindAnyObjectByType<Canvas>();
        if (canvas == null) return;
        if (canvas.GetComponentInChildren<FishJournal>(true) != null) return;

        GameObject root = new GameObject("Journal UI", typeof(RectTransform));
        root.layer = canvas.gameObject.layer;
        root.transform.SetParent(canvas.transform, false);
        root.AddComponent<FishJournal>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        m_Spawner = FindAnyObjectByType<FishSpawner>();
    }

    private void OnEnable()
    {
        SpearTarget.Killed += OnFishKilled;
    }

    private void OnDisable()
    {
        SpearTarget.Killed -= OnFishKilled;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
            IsOpen = false;
            CursorFree = false;
        }
    }

    private void Start()
    {
        Build();
        Refresh();
    }

    private void Update()
    {
        // The dialogue panel can take the mouse back on its own; keep this flag honest so mouselook
        // is not left paused after a conversation that started while the cursor was free.
        if (CursorFree && Cursor.lockState == CursorLockMode.Locked) CursorFree = false;

        bool talking = DialogueManager.Instance != null && DialogueManager.Instance.IsTalking;
        bool dead = PlayerHealth.Instance != null && PlayerHealth.Instance.IsDead;
        bool hideButton = talking || dead;

        // The journal button is clickable UI, so it hides while a conversation or the death screen
        // owns the screen.
        if (!IsOpen && m_Button != null && m_Button.activeSelf != !hideButton)
            m_Button.SetActive(!hideButton);

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;

        if (keyboard.escapeKey.wasPressedThisFrame)
        {
            if (IsOpen) Close();
            else if (!talking && !dead) SetCursorFree(!CursorFree);
            return;
        }

        if (keyboard.jKey.wasPressedThisFrame || keyboard.tabKey.wasPressedThisFrame)
        {
            Toggle();
        }
    }

    // Releases the mouse so the corner button can actually be clicked; mouselook pauses with it.
    private static void SetCursorFree(bool free)
    {
        CursorFree = free;
        Cursor.lockState = free ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = free;
    }

    public void Toggle()
    {
        if (IsOpen) Close();
        else Open();
    }

    public void Open()
    {
        if (IsOpen) return;

        // A conversation already owns the cursor and the screen.
        if (DialogueManager.Instance != null && DialogueManager.Instance.IsTalking) return;

        // Reading is not a way to keep fighting: the player may already be dead.
        if (PlayerHealth.Instance != null && PlayerHealth.Instance.IsDead) return;

        m_CursorWasFree = CursorFree;

        IsOpen = true;
        m_Panel.SetActive(true);
        m_Button.SetActive(false);

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        FitBookToScreen();
        Refresh();
    }

    public void Close()
    {
        if (!IsOpen) return;

        IsOpen = false;
        m_Panel.SetActive(false);
        m_Button.SetActive(true);

        bool talking = DialogueManager.Instance != null && DialogueManager.Instance.IsTalking;
        if (!talking) SetCursorFree(m_CursorWasFree);
    }

    // Used by a death or a cutscene: close the page and hand the mouse back to the game.
    public void ForceClose()
    {
        if (!IsOpen) return;

        IsOpen = false;
        m_Panel.SetActive(false);
        m_Button.SetActive(true);
        SetCursorFree(false);
    }

    private void OnFishKilled(SpearTarget target)
    {
        if (target == null || m_Spawner == null) return;

        SpriteRenderer renderer = target.GetComponentInChildren<SpriteRenderer>();
        Sprite sprite = renderer != null ? renderer.sprite : null;

        int index = m_Spawner.FindSpeciesIndex(target.name, sprite);
        if (index < 0) return;

        FishSpawner.SpeciesInfo info = m_Spawner.GetSpecies(index);

        // Only a species that belongs to this water can fill a slot.
        if (m_Collected.Add(info.Name)) Refresh();
    }

    private void Refresh()
    {
        if (m_Entries.Count == 0) return;

        int caught = 0;

        foreach (Entry entry in m_Entries)
        {
            bool found = m_Collected.Contains(entry.Name);
            if (found) caught++;

            // The sprite is there from the start as a dark silhouette; the catch reveals its colours.
            entry.Icon.color = found ? Color.white : new Color(0.07f, 0.06f, 0.05f, 0.28f);
            entry.Slot.color = found ? SlotFound : SlotLocked;
            entry.Label.text = found ? entry.Name : "???";
            entry.Label.color = found ? Ink : FadedInk;
        }

        int total = m_Entries.Count;
        m_Progress.text = caught + " / " + total + " CAUGHT";

        bool complete = caught >= total;
        m_Footer.text = complete ? "COLLECTION COMPLETE" : "SPEAR ONE OF EACH SPECIES";
        m_Footer.color = complete ? new Color(0.45f, 0.10f, 0.08f, 1f) : FadedInk;
    }

    private void FitBookToScreen()
    {
        if (m_Book == null) return;

        float scale = Mathf.Min(1f, Screen.width / 1000f, Screen.height / 720f);
        m_Book.localScale = Vector3.one * Mathf.Max(0.55f, scale);
    }

    private void Build()
    {
        RectTransform root = (RectTransform)transform;
        Stretch(root);

        Sprite journalSprite = Resources.Load<Sprite>(JournalResourcePath);
        if (journalSprite == null)
        {
            Debug.LogWarning("[FishJournal] Resources/" + JournalResourcePath +
                             " is not a Sprite. The journal will use plain colours.", this);
        }

        BuildPanel(root, journalSprite);
        BuildButton(root, journalSprite);
    }

    private void BuildPanel(RectTransform root, Sprite journalSprite)
    {
        RectTransform panel = CreateRect("Journal Panel", root);
        Stretch(panel);

        // Clicking the dark margin closes the journal.
        Image dim = CreateImage("Dim", panel, new Color(0.02f, 0.02f, 0.02f, 0.64f));
        Stretch(dim.rectTransform);
        dim.raycastTarget = true;

        Button dimButton = dim.gameObject.AddComponent<Button>();
        dimButton.targetGraphic = dim;
        dimButton.transition = Selectable.Transition.None;
        dimButton.onClick.AddListener(Close);

        Image book = CreateImage("Book", panel, Color.white, journalSprite);
        book.raycastTarget = true;
        book.preserveAspect = true;

        m_Book = book.rectTransform;
        Place(m_Book, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(960f, 660f));

        Image page = CreateImage("Species Page", m_Book, Parchment);
        page.raycastTarget = true;

        RectTransform pageRect = page.rectTransform;
        Place(pageRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(236f, 4f), new Vector2(420f, 560f));

        Outline pageEdge = page.gameObject.AddComponent<Outline>();
        pageEdge.effectColor = new Color(0.25f, 0.18f, 0.10f, 0.65f);
        pageEdge.effectDistance = new Vector2(2f, -2f);

        TMP_Text title = CreateText("Title", pageRect, "SPECIES FOUND", 27f, Ink, TextAlignmentOptions.Center);
        title.fontStyle = FontStyles.Bold;
        Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 238f), new Vector2(380f, 40f));

        m_Progress = CreateText("Progress", pageRect, "0 / 0 CAUGHT", 19f, FadedInk, TextAlignmentOptions.Center);
        Place(m_Progress.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 202f), new Vector2(380f, 28f));

        Image rule = CreateImage("Rule", pageRect, new Color(0.30f, 0.22f, 0.12f, 0.35f));
        Place(rule.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 178f), new Vector2(360f, 2f));

        BuildGrid(pageRect);

        m_Footer = CreateText("Footer", pageRect, "SPEAR ONE OF EACH SPECIES", 16f, FadedInk, TextAlignmentOptions.Center);
        m_Footer.fontStyle = FontStyles.Bold;
        Place(m_Footer.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -244f), new Vector2(380f, 26f));

        Image closeBackground = CreateImage("Close", pageRect, new Color(0.31f, 0.23f, 0.14f, 0.95f));
        closeBackground.raycastTarget = true;
        Place(closeBackground.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-10f, -10f), new Vector2(40f, 34f));

        Button closeButton = closeBackground.gameObject.AddComponent<Button>();
        closeButton.targetGraphic = closeBackground;
        closeButton.onClick.AddListener(Close);

        TMP_Text closeLabel = CreateText("X", closeBackground.rectTransform, "X", 22f,
            new Color(0.96f, 0.91f, 0.80f, 1f), TextAlignmentOptions.Center);
        closeLabel.fontStyle = FontStyles.Bold;
        Stretch(closeLabel.rectTransform);

        m_Panel = panel.gameObject;
        m_Panel.SetActive(false);
    }

    private void BuildGrid(RectTransform pageRect)
    {
        if (m_Spawner == null) return;

        const int columns = 3;
        const float cellWidth = 128f;
        const float cellHeight = 108f;
        const float gapX = 8f;
        const float gapY = 4f;

        int count = m_Spawner.SpeciesCount;
        int rows = Mathf.CeilToInt(count / (float)columns);

        float totalHeight = rows * cellHeight + Mathf.Max(0, rows - 1) * gapY;
        float top = 168f;

        for (int i = 0; i < count; i++)
        {
            int column = i % columns;
            int row = i / columns;

            float x = (column - (columns - 1) * 0.5f) * (cellWidth + gapX);
            float y = top - row * (cellHeight + gapY) - cellHeight * 0.5f;

            FishSpawner.SpeciesInfo info = m_Spawner.GetSpecies(i);

            RectTransform cell = CreateRect("Species " + info.Name, pageRect);
            Place(cell, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, y), new Vector2(cellWidth, cellHeight));

            Image slot = CreateImage("Slot", cell, SlotLocked);
            Stretch(slot.rectTransform);

            Image icon = CreateImage("Icon", cell, Color.white, info.Sprite);
            icon.preserveAspect = true;
            Place(icon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 12f), new Vector2(116f, 62f));

            TMP_Text label = CreateText("Name", cell, info.Name, 15f, Ink, TextAlignmentOptions.Center);
            Place(label.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -36f), new Vector2(126f, 26f));

            m_Entries.Add(new Entry
            {
                Name = info.Name,
                Sprite = info.Sprite,
                Icon = icon,
                Slot = slot,
                Label = label,
            });
        }
    }

    private void BuildButton(RectTransform root, Sprite journalSprite)
    {
        Image image = CreateImage("Journal Button", root, Color.white, journalSprite);
        image.raycastTarget = true;
        image.preserveAspect = true;
        Place(image.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-28f, -28f), new Vector2(156f, 107f));

        Button button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;

        ColorBlock colours = button.colors;
        colours.normalColor = Color.white;
        colours.highlightedColor = new Color(0.86f, 0.86f, 0.86f, 1f);
        colours.pressedColor = new Color(0.70f, 0.70f, 0.70f, 1f);
        button.colors = colours;
        button.onClick.AddListener(Toggle);

        Shadow shadow = image.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
        shadow.effectDistance = new Vector2(3f, -3f);

        TMP_Text label = CreateText("Hint", image.rectTransform, "JOURNAL   [J]", 16f, Color.white, TextAlignmentOptions.Center);
        label.fontStyle = FontStyles.Bold;
        Place(label.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(180f, 22f));

        Outline outline = label.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
        outline.effectDistance = new Vector2(1.5f, -1.5f);

        m_Button = image.gameObject;
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;

        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);

        return rect;
    }

    private static Image CreateImage(string name, Transform parent, Color colour, Sprite sprite = null)
    {
        RectTransform rect = CreateRect(name, parent);

        Image image = rect.gameObject.AddComponent<Image>();
        image.color = colour;
        image.sprite = sprite;
        image.raycastTarget = false;

        return image;
    }

    private static TMP_Text CreateText(string name, Transform parent, string content, float size,
        Color colour, TextAlignmentOptions alignment)
    {
        RectTransform rect = CreateRect(name, parent);

        TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        text.text = content;
        text.fontSize = size;
        text.color = colour;
        text.alignment = alignment;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = false;

        if (TMP_Settings.defaultFontAsset != null) text.font = TMP_Settings.defaultFontAsset;

        return text;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.pivot = new Vector2(0.5f, 0.5f);
    }

    private static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
    {
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }
}
