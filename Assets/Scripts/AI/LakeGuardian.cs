// The lake guardian: a spiny fish that patrols the lake bed on a NavMesh and, once every species in
// the journal has been speared, wakes up and hunts the player through a small behaviour tree.
using TMPro;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

[RequireComponent(typeof(SpearTarget))]
[DefaultExecutionOrder(-50)]
public class LakeGuardian : MonoBehaviour
{
    [Header("Water")]
    [SerializeField] private float waterLevel = 20.6f;
    [SerializeField] private float hoverHeight = 1.7f;
    [SerializeField] private float riseSpeed = 4.5f;
    [SerializeField] private float surfaceClearance = 0.8f;

    [Header("Patrol")]
    [SerializeField] private float patrolRadius = 16f;
    [SerializeField] private float patrolSpeed = 1.5f;
    [SerializeField] private float patrolRepickSeconds = 7f;

    [Header("Hunt")]
    [SerializeField] private float huntSpeed = 3.2f;
    [SerializeField] private float biteRange = 3.2f;
    [SerializeField] private int biteDamage = 18;
    [SerializeField] private float biteCooldown = 1.6f;
    [SerializeField] private float dormantAfterPlayerDeath = 12f;

    private NavMeshAgent m_Agent;
    private SpearTarget m_Target;
    private SpriteRenderer m_Body;
    private BoxCollider m_BodyCollider;

    private Vector3 m_Home;
    private BtNode m_Tree;

    private bool m_Ready;
    private bool m_Woken;
    private bool m_HasPatrolPoint;
    private bool m_SubscribedToDeath;

    private Vector3 m_PatrolPoint;
    private float m_PatrolTimer;
    private float m_RepathTimer;
    private float m_BiteTimer;
    private float m_DormantUntil;

    private GameObject m_Bar;
    private Image m_BarFill;

    private void Awake()
    {
        m_Target = GetComponent<SpearTarget>();
        m_Body = GetComponentInChildren<SpriteRenderer>();
        m_BodyCollider = GetComponentInChildren<BoxCollider>();

        m_Home = transform.position;

        // It is scenery until the collection is finished, so nothing can kill it early.
        if (m_BodyCollider != null) m_BodyCollider.enabled = false;
    }

    private void Start()
    {
        // Disabled here rather than in Awake so SpearTarget.Awake has certainly run and cached its
        // max health before the component goes quiet.
        m_Target.enabled = false;

        // Start runs before the first render, so the bake reads as part of the load rather than a
        // freeze a moment into play. Every collider and terrain is registered by this point.
        BakeNavMesh();

        if (!SnapToNavMesh())
        {
            Debug.LogWarning("[LakeGuardian] No NavMesh under " + m_Home + ". " +
                             "Bake a NavMesh Surface over the lake bed, or the guardian stays asleep.", this);
            gameObject.SetActive(false);
            return;
        }

        m_Agent = gameObject.AddComponent<NavMeshAgent>();
        m_Agent.radius = 0.7f;
        m_Agent.height = 1.4f;
        m_Agent.baseOffset = 0f;
        m_Agent.speed = patrolSpeed;
        m_Agent.acceleration = 8f;
        m_Agent.angularSpeed = 240f;
        m_Agent.updateRotation = false;
        m_Agent.autoBraking = true;
        m_Agent.avoidancePriority = 40;
        m_Agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
        m_Agent.Warp(transform.position);

        m_PatrolTimer = 0f;
        BuildTree();
        m_Ready = true;
    }

    private void OnDestroy()
    {
        if (m_SubscribedToDeath && m_Target != null) SpearTarget.Killed -= OnSpearKilled;
    }

    private void Update()
    {
        if (!m_Ready) return;

        if (m_BiteTimer > 0f) m_BiteTimer -= Time.deltaTime;

        PlayerHealth player = PlayerHealth.Instance;
        if (player != null && player.IsDead) m_DormantUntil = Time.time + dormantAfterPlayerDeath;

        if (!m_Woken)
        {
            if (JournalComplete()) Wake();
        }
        else if (m_Target.IsDead)
        {
            return;
        }

        UpdateBodyDepth();
        m_Tree.Tick();

        if (m_Woken && m_BarFill != null)
        {
            // Resizing the anchors rather than fillAmount keeps the bar working with a plain colour
            // quad (a Filled image with no sprite ignores fillAmount and always draws full).
            float fraction = Mathf.Clamp01((float)m_Target.Health / Mathf.Max(1, m_Target.MaxHealth));
            Vector2 anchorMax = m_BarFill.rectTransform.anchorMax;
            anchorMax.x = fraction;
            m_BarFill.rectTransform.anchorMax = anchorMax;
        }
    }

    private static bool JournalComplete()
    {
        return FishJournal.Instance != null && FishJournal.Instance.AllCollected;
    }

    private void BuildTree()
    {
        // Hunt only while awake, not reading the journal, not paused after a death, and with a
        // living player. Otherwise patrol.
        BtNode hunt = new BtSequence(
            new BtCondition(() => m_Woken),
            new BtCondition(() => !FishJournal.IsOpen),
            new BtCondition(() => Time.time >= m_DormantUntil),
            new BtCondition(() => PlayerHealth.Instance != null && !PlayerHealth.Instance.IsDead),
            new BtSelector(
                new BtSequence(new BtCondition(PlayerInBiteRange), new BtAction(Bite)),
                new BtAction(HuntPlayer)));

        m_Tree = new BtSelector(hunt, new BtAction(Patrol));
    }

    private void Wake()
    {
        m_Woken = true;

        if (m_BodyCollider != null) m_BodyCollider.enabled = true;
        m_Target.enabled = true;

        if (!m_SubscribedToDeath)
        {
            SpearTarget.Killed += OnSpearKilled;
            m_SubscribedToDeath = true;
        }

        BuildHealthBar();

        Debug.Log("[LakeGuardian] The collection is complete. The guardian wakes and hunts the player.", this);
    }

    private void OnSpearKilled(SpearTarget target)
    {
        if (target != m_Target) return;

        Debug.Log("[LakeGuardian] The guardian has been killed. The lake is quiet again.", this);

        if (m_Agent != null) m_Agent.enabled = false;
        if (m_Bar != null) m_Bar.SetActive(false);
    }

    private BtStatus HuntPlayer()
    {
        if (m_Agent == null || !m_Agent.isOnNavMesh) return BtStatus.Failure;

        m_Agent.isStopped = false;
        m_Agent.speed = huntSpeed;

        m_RepathTimer -= Time.deltaTime;

        if (m_RepathTimer <= 0f)
        {
            m_RepathTimer = 0.25f;

            PlayerHealth player = PlayerHealth.Instance;
            if (player == null) return BtStatus.Failure;

            // The player swims above the mesh, so the goal is the bed directly beneath them. Probing
            // from below the surface keeps a player standing on the bank from pulling the guardian
            // up onto dry land, where its body would have nothing to swim in.
            Vector3 seek = player.transform.position;
            seek.y = Mathf.Min(seek.y, waterLevel - 1f);

            if (NavMesh.SamplePosition(seek, out NavMeshHit hit, 25f, NavMesh.AllAreas)
                && hit.position.y <= waterLevel + 0.5f)
                m_Agent.SetDestination(hit.position);
        }

        return BtStatus.Running;
    }

    private BtStatus Bite()
    {
        if (m_Agent == null) return BtStatus.Failure;

        if (m_Agent.isOnNavMesh) m_Agent.isStopped = true;

        if (m_BiteTimer > 0f) return BtStatus.Running;

        m_BiteTimer = biteCooldown;

        if (PlayerHealth.Instance != null) PlayerHealth.Instance.TakeDamage(biteDamage);

        return BtStatus.Success;
    }

    private BtStatus Patrol()
    {
        if (m_Agent == null || !m_Agent.isOnNavMesh) return BtStatus.Failure;

        m_Agent.isStopped = false;
        m_Agent.speed = patrolSpeed;

        m_PatrolTimer -= Time.deltaTime;

        bool arrived = m_HasPatrolPoint && Vector3.Distance(transform.position, m_PatrolPoint) < 1.2f;

        if (!m_HasPatrolPoint || arrived || m_PatrolTimer <= 0f)
        {
            m_PatrolTimer = patrolRepickSeconds;
            m_HasPatrolPoint = TryPatrolPoint(out m_PatrolPoint);

            if (m_HasPatrolPoint) m_Agent.SetDestination(m_PatrolPoint);
        }

        return BtStatus.Running;
    }

    private bool TryPatrolPoint(out Vector3 point)
    {
        Vector2 flat = Random.insideUnitCircle * patrolRadius;
        Vector3 candidate = m_Home + new Vector3(flat.x, 0f, flat.y);

        if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 12f, NavMesh.AllAreas))
        {
            point = hit.position;
            return true;
        }

        point = m_Home;
        return false;
    }

    private bool PlayerInBiteRange()
    {
        PlayerHealth player = PlayerHealth.Instance;
        if (player == null || m_Body == null) return false;

        Vector3 eye = player.transform.position + Vector3.up * 0.9f;

        return Vector3.Distance(m_Body.transform.position, eye) <= biteRange;
    }

    // The agent is pinned to the bed; the body slides up and down the water column on its own.
    private void UpdateBodyDepth()
    {
        if (m_Body == null) return;

        float rootY = transform.position.y;
        float targetY = rootY + hoverHeight;

        PlayerHealth player = PlayerHealth.Instance;
        if (m_Woken && player != null && !player.IsDead)
        {
            float eyeY = player.transform.position.y + 0.9f;
            targetY = Mathf.Max(eyeY, rootY + 0.6f);
        }

        targetY = Mathf.Min(targetY, waterLevel - surfaceClearance);

        // Never sink the body below the agent: on a shallow bed the surface clamp alone could push
        // the sprite into the terrain, leaving an invisible collider the player cannot aim at.
        targetY = Mathf.Max(targetY, rootY + 0.6f);

        Vector3 local = m_Body.transform.localPosition;
        local.y = Mathf.MoveTowards(local.y, targetY - rootY, riseSpeed * Time.deltaTime);
        m_Body.transform.localPosition = local;
    }

    private void BakeNavMesh()
    {
        NavMeshSurface surface = FindAnyObjectByType<NavMeshSurface>();
        if (surface == null) return;

        // An editor bake wins; this only fills the gap while the scene ships with no baked data.
        if (surface.navMeshData != null) return;

        // Only the lake and its shore need a mesh: a volume keeps the far forest out of the bake.
        surface.collectObjects = CollectObjects.Volume;
        surface.center = new Vector3(m_Home.x, waterLevel - 6f, m_Home.z);
        surface.size = new Vector3(240f, 80f, 240f);
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;

        // Coarser voxels than the default: the lake is 200 m wide, and the fish only needs the floor.
        surface.overrideVoxelSize = true;
        surface.voxelSize = 0.3f;
        surface.minRegionArea = 4f;

        float start = Time.realtimeSinceStartup;
        surface.BuildNavMesh();

        Debug.Log("[LakeGuardian] NavMesh baked at runtime in " +
                  ((Time.realtimeSinceStartup - start) * 1000f).ToString("0") + " ms.", this);
    }

    private bool SnapToNavMesh()
    {
        Vector3 probe = m_Home + Vector3.up * 8f;

        if (!NavMesh.SamplePosition(probe, out NavMeshHit hit, 40f, NavMesh.AllAreas))
            return false;

        m_Home = hit.position;
        transform.position = m_Home;

        return true;
    }

    private void BuildHealthBar()
    {
        Canvas canvas = FindAnyObjectByType<Canvas>();
        if (canvas == null) return;

        m_Bar = new GameObject("Guardian Health", typeof(RectTransform));
        m_Bar.layer = canvas.gameObject.layer;
        m_Bar.transform.SetParent(canvas.transform, false);

        RectTransform bar = (RectTransform)m_Bar.transform;
        bar.anchorMin = new Vector2(0.5f, 1f);
        bar.anchorMax = new Vector2(0.5f, 1f);
        bar.pivot = new Vector2(0.5f, 1f);
        bar.anchoredPosition = new Vector2(0f, -30f);
        bar.sizeDelta = new Vector2(560f, 56f);

        Image frame = CreateImage("Frame", bar, new Color(0.03f, 0.03f, 0.03f, 0.72f));
        Stretch(frame.rectTransform);

        TMP_Text label = CreateText("Label", bar, "THE LAKE GUARDIAN", 16f,
            new Color(0.86f, 0.80f, 0.68f, 1f), TextAlignmentOptions.Center);
        label.fontStyle = FontStyles.Bold;
        Place(label.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -6f), new Vector2(540f, 22f));

        Image track = CreateImage("Track", bar, new Color(0.10f, 0.015f, 0.01f, 0.95f));
        Place(track.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 10f), new Vector2(520f, 14f));

        m_BarFill = CreateImage("Fill", track.rectTransform, new Color(0.62f, 0.075f, 0.055f, 1f));
        Stretch(m_BarFill.rectTransform);
        m_BarFill.rectTransform.anchorMax = Vector2.one;
    }

    private static Image CreateImage(string name, Transform parent, Color colour)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;

        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);

        Image image = go.AddComponent<Image>();
        image.color = colour;
        image.raycastTarget = false;

        return image;
    }

    private static TMP_Text CreateText(string name, Transform parent, string content, float size,
        Color colour, TextAlignmentOptions alignment)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;

        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);

        TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();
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
