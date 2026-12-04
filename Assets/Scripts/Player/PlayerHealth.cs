// Player health, a red damage wash and a respawn at the shore when the player dies.
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[RequireComponent(typeof(CharacterController))]
public class PlayerHealth : MonoBehaviour
{
    // The spear and other combat code read this to know whether the player is still in the fight.
    public static PlayerHealth Instance { get; private set; }

    [SerializeField] private int maxHealth = 100;
    [SerializeField] private float respawnDelay = 2.2f;

    private static readonly Color WashColour = new Color(0.52f, 0.015f, 0.01f, 1f);
    private static readonly Color DeathColour = new Color(0.86f, 0.80f, 0.68f, 1f);

    public bool IsDead { get; private set; }
    public int Health { get; private set; }
    public int MaxHealth { get { return maxHealth; } }

    private CharacterController m_Controller;
    private PlayerController m_Player;

    private Image m_Wash;
    private TMP_Text m_DeathText;

    private Vector3 m_SpawnPosition;
    private Quaternion m_SpawnRotation;

    private float m_HitFlash;

    // Self-installing so the scene needs no extra component; only runs when a tagged Player exists.
    // AfterSceneLoad only fires for the first scene, so later scene loads are handled by the event.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        TryInstall();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        TryInstall();
    }

    private static void TryInstall()
    {
        if (Instance != null) return;

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player == null) return;
        if (player.GetComponent<PlayerHealth>() != null) return;

        player.AddComponent<PlayerHealth>();
    }

    private void Awake()
    {
        Instance = this;

        m_Controller = GetComponent<CharacterController>();
        m_Player = GetComponent<PlayerController>();

        m_SpawnPosition = transform.position;
        m_SpawnRotation = transform.rotation;

        Health = maxHealth;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        BuildUi();
    }

    private void Update()
    {
        m_HitFlash = Mathf.MoveTowards(m_HitFlash, 0f, Time.deltaTime * 2.4f);

        if (m_Wash == null) return;

        // A permanent wash grows as health falls, and every bite adds a bright pulse on top.
        float missing = 1f - (float)Health / Mathf.Max(1, maxHealth);
        float alpha = Mathf.Clamp01(missing * 0.30f + m_HitFlash * 0.55f);

        m_Wash.color = new Color(WashColour.r, WashColour.g, WashColour.b, alpha);
    }

    public void TakeDamage(int amount)
    {
        if (IsDead || amount <= 0) return;

        Health = Mathf.Max(0, Health - amount);
        m_HitFlash = 1f;

        if (Health <= 0)
            StartCoroutine(DeathRoutine());
    }

    public void Heal(int amount)
    {
        if (IsDead) return;

        Health = Mathf.Min(maxHealth, Health + Mathf.Max(0, amount));
    }

    private IEnumerator DeathRoutine()
    {
        IsDead = true;
        m_HitFlash = 0f;

        // The controller drives movement and the spear is a separate component, so both stop here.
        if (m_Player != null) m_Player.enabled = false;

        // A page left open would hide the death message and leave the mouse out of the game.
        if (FishJournal.Instance != null) FishJournal.Instance.ForceClose();

        if (m_DeathText != null)
        {
            m_DeathText.text = "THE LAKE TAKES YOU";
            m_DeathText.gameObject.SetActive(true);
        }

        yield return new WaitForSeconds(respawnDelay);

        // Moving a CharacterController from outside has to go through a disabled controller,
        // otherwise its internal sweep snaps the body back on the next Move.
        if (m_Controller != null) m_Controller.enabled = false;
        transform.SetPositionAndRotation(m_SpawnPosition, m_SpawnRotation);
        if (m_Controller != null) m_Controller.enabled = true;

        if (m_Player != null)
        {
            m_Player.ResetMotion();
            m_Player.enabled = true;
        }

        Health = maxHealth;
        IsDead = false;

        if (m_DeathText != null) m_DeathText.gameObject.SetActive(false);
    }

    private void BuildUi()
    {
        Canvas canvas = FindAnyObjectByType<Canvas>();
        if (canvas == null) return;

        GameObject root = new GameObject("Player Health", typeof(RectTransform));
        root.layer = canvas.gameObject.layer;
        root.transform.SetParent(canvas.transform, false);

        RectTransform rect = (RectTransform)root.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.pivot = new Vector2(0.5f, 0.5f);

        m_Wash = root.AddComponent<Image>();
        m_Wash.color = new Color(WashColour.r, WashColour.g, WashColour.b, 0f);
        m_Wash.raycastTarget = false;

        RectTransform textRect = new GameObject("Death Text", typeof(RectTransform)).GetComponent<RectTransform>();
        textRect.gameObject.layer = canvas.gameObject.layer;
        textRect.SetParent(rect, false);
        textRect.anchorMin = new Vector2(0.5f, 0.5f);
        textRect.anchorMax = new Vector2(0.5f, 0.5f);
        textRect.pivot = new Vector2(0.5f, 0.5f);
        textRect.anchoredPosition = new Vector2(0f, 40f);
        textRect.sizeDelta = new Vector2(900f, 90f);

        m_DeathText = textRect.gameObject.AddComponent<TextMeshProUGUI>();
        m_DeathText.fontSize = 44f;
        m_DeathText.fontStyle = FontStyles.Bold;
        m_DeathText.color = DeathColour;
        m_DeathText.alignment = TextAlignmentOptions.Center;
        m_DeathText.textWrappingMode = TextWrappingModes.NoWrap;
        m_DeathText.raycastTarget = false;
        m_DeathText.text = "THE LAKE TAKES YOU";

        if (TMP_Settings.defaultFontAsset != null) m_DeathText.font = TMP_Settings.defaultFontAsset;

        m_DeathText.gameObject.SetActive(false);

        // Above the journal so a killing bite is never hidden behind an open page.
        root.transform.SetAsLastSibling();
    }
}
