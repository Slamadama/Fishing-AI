// A human warden who walks the south shore on the NavMesh. He does not exist until every fish is
// recorded in the journal, then appears and hunts. The decision tree lives in the WardenBrain graph
// asset; this component only owns the body, the shore limits and the physical actions the graph asks for.
using System.Collections;
using TMPro;
using Unity.Behavior;
using UnityEngine;
using UnityEngine.AI;

[DefaultExecutionOrder(-50)]
public class ShoreWarden : MonoBehaviour
{
    public static ShoreWarden Instance { get; private set; }

    [Header("Patrol")]
    [SerializeField] private float patrolSpeed = 1.7f;
    [SerializeField] private float patrolRadius = 12f;
    [SerializeField] private float patrolPause = 1.4f;

    [Header("Hunt")]
    [SerializeField] private float huntSpeed = 3.6f;
    [SerializeField] private float biteRange = 2.6f;
    [SerializeField] private int biteDamage = 18;
    [SerializeField] private float biteCooldown = 1.6f;
    [SerializeField] private float turnSpeed = 540f;

    [Header("Shore")]
    [SerializeField] private float waterLevel = 20.6f;
    [SerializeField] private Vector2 shoreMin = new Vector2(400f, 615f);
    [SerializeField] private Vector2 shoreMax = new Vector2(520f, 700f);

    [Header("Body")]
    [SerializeField] private Transform body;
    [SerializeField] private SpriteRenderer bodyRenderer;
    [SerializeField] private Collider bodyCollider;
    [SerializeField] private SpearTarget target;
    [SerializeField] private FishSpriteBillboard billboard;

    private static readonly Color CalmColour = Color.white;
    private static readonly Color EnragedColour = new Color(1f, 0.80f, 0.74f, 1f);
    private static readonly Color DeadColour = new Color(0.55f, 0.55f, 0.55f, 1f);

    private NavMeshAgent m_Agent;
    private BehaviorGraphAgent m_Graph;
    private Transform m_Player;
    private Vector3 m_Home;
    private Vector3 m_BodyHome;
    private float m_NextPatrolPick;
    private float m_NextBite;
    private float m_Bob;
    private bool m_HasPatrolPoint;
    private bool m_Present;
    private Coroutine m_BiteFlash;

    public bool IsAwake { get; private set; }
    public bool IsDead { get; private set; }

    // The graph's guard asks this every tick; everything that ends the hunt is checked here.
    public bool CanHunt
    {
        get
        {
            if (IsDead || m_Agent == null || !m_Agent.isOnNavMesh) return false;
            if (FishJournal.Instance == null || !FishJournal.Instance.AllCollected) return false;
            if (FishJournal.IsOpen) return false;
            if (DialogueManager.Instance != null && DialogueManager.Instance.IsTalking) return false;
            if (PlayerHealth.Instance == null || PlayerHealth.Instance.IsDead) return false;
            return m_Player != null;
        }
    }

    public bool InBiteRange
    {
        get
        {
            if (m_Player == null || IsDead) return false;

            // Flat distance: the warden's feet and the player's chest are on different heights,
            // and a bite should depend on how close they stand, not on their eye level.
            Vector3 offset = m_Player.position - transform.position;
            offset.y = 0f;
            return offset.magnitude <= biteRange && Mathf.Abs(m_Player.position.y - transform.position.y) < 2.2f;
        }
    }

    public static ShoreWarden FindOn(GameObject owner)
    {
        if (owner != null)
        {
            ShoreWarden local = owner.GetComponent<ShoreWarden>();
            if (local != null) return local;
        }

        return Instance;
    }

    private void Awake()
    {
        Instance = this;

        if (body != null)
        {
            // The sprite is centre-pivoted, so half of it hangs below the child's position. Lift the
            // body by that half-height so his feet stand on the shore instead of sinking into it.
            if (bodyRenderer != null && bodyRenderer.sprite != null)
            {
                Vector3 home = body.localPosition;
                home.y = bodyRenderer.sprite.bounds.extents.y * body.localScale.y;
                body.localPosition = home;
            }

            m_BodyHome = body.localPosition;
        }

        m_Graph = GetComponent<BehaviorGraphAgent>();

        // Until the journal is finished there is no body, no collider and no brain ticking.
        if (body != null) body.gameObject.SetActive(false);
        if (m_Graph != null) m_Graph.enabled = false;

        m_Agent = GetComponent<NavMeshAgent>();
        if (m_Agent != null) m_Agent.enabled = false;
    }

    private void Start()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null) m_Player = player.transform;

        if (bodyRenderer != null) bodyRenderer.color = CalmColour;
        if (target != null) target.enabled = false;
        if (bodyCollider != null) bodyCollider.enabled = false;
        SpearTarget.Killed += OnSpearKilled;
    }

    private void OnDestroy()
    {
        SpearTarget.Killed -= OnSpearKilled;

        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (!m_Present)
        {
            if (FishJournal.Instance != null && FishJournal.Instance.AllCollected) Appear();
            return;
        }

        if (m_Agent == null || IsDead) return;

        if (!IsAwake)
        {
            if (CanHunt) Wake();
            return;
        }

        // Standing at the waterline is fine; only step in when he is genuinely in the lake or
        // well outside the shore box. The old tight check fired at the water's edge and warped
        // him home, which looked like teleporting every time he reached the player.
        if (transform.position.y < waterLevel - 0.35f || OutsideShore(transform.position, 8f))
            ReturnToShore();

        Vector3 velocity = m_Agent.velocity;
        velocity.y = 0f;

        if (velocity.sqrMagnitude > 0.04f)
        {
            Quaternion look = Quaternion.LookRotation(velocity.normalized, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * Time.deltaTime);
            m_Bob += Time.deltaTime * 8f;
        }
        else
        {
            m_Bob = Mathf.MoveTowards(m_Bob, 0f, Time.deltaTime * 8f);
        }

        // A small walk bob sells the billboard as a body instead of a sliding card.
        if (body != null)
            body.localPosition = m_BodyHome + Vector3.up * (Mathf.Sin(m_Bob) * 0.045f);
    }

    private bool CreateAgent()
    {
        // The scene position can sit above the baked shore mesh. Find the mesh first so the agent is
        // never created in mid-air (Unity refuses to add a NavMeshAgent far from the NavMesh).
        if (!NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 20f, NavMesh.AllAreas))
            return false;

        if (hit.position.y < waterLevel + 0.2f) return false;

        m_Agent = GetComponent<NavMeshAgent>();
        if (m_Agent == null)
            m_Agent = gameObject.AddComponent<NavMeshAgent>();

        // Move onto the mesh before enabling. An authored warden can sit above the shore, and
        // Unity refuses to place an agent that starts far from the NavMesh.
        transform.position = hit.position + Vector3.up * 0.05f;

        m_Agent.enabled = true;
        m_Agent.radius = 0.45f;
        m_Agent.height = 1.9f;
        m_Agent.baseOffset = 0f;
        m_Agent.speed = patrolSpeed;
        m_Agent.acceleration = 14f;
        m_Agent.angularSpeed = turnSpeed;
        m_Agent.updateRotation = false;
        m_Agent.stoppingDistance = 0.15f;
        m_Agent.autoBraking = true;

        return m_Agent.Warp(hit.position + Vector3.up * 0.05f);
    }

    private bool InsideShore(Vector3 point)
    {
        return point.x >= shoreMin.x && point.x <= shoreMax.x &&
               point.z >= shoreMin.y && point.z <= shoreMax.y;
    }

    // The margins let a path shave the corner of the box without teleporting him back.
    private bool OutsideShore(Vector3 point, float margin)
    {
        return point.x < shoreMin.x - margin || point.x > shoreMax.x + margin ||
               point.z < shoreMin.y - margin || point.z > shoreMax.y + margin;
    }

    private Vector3 ClampToShore(Vector3 point)
    {
        point.x = Mathf.Clamp(point.x, shoreMin.x, shoreMax.x);
        point.z = Mathf.Clamp(point.z, shoreMin.y, shoreMax.y);
        return point;
    }

    private void ReturnToShore()
    {
        if (m_Agent == null) return;

        // Step back to the nearest dry shore point, not all the way home, so a small boundary
        // overshoot does not fling him across the map.
        Vector3 target = ClampToShore(transform.position);
        Vector3 home = ClampToShore(m_Home);

        for (float t = 0f; t <= 1f; t += 0.25f)
        {
            Vector3 candidate = Vector3.Lerp(target, home, t);

            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 5f, NavMesh.AllAreas) &&
                hit.position.y >= waterLevel + 0.2f)
            {
                m_Agent.Warp(hit.position);
                m_Agent.ResetPath();
                m_HasPatrolPoint = false;
                return;
            }
        }

        m_Agent.Warp(home);
        m_Agent.ResetPath();
        m_HasPatrolPoint = false;
    }

    // The warden is absent until the journal is complete: no sprite, collider or graph. This is the
    // one moment he enters the scene.
    private void Appear()
    {
        if (m_Present) return;

        // Create the agent only when he actually enters play, and only once there is dry NavMesh
        // under him. Until then Update simply tries again next frame.
        if (!CreateAgent()) return;

        m_Present = true;
        m_Home = transform.position;

        if (body != null) body.gameObject.SetActive(true);
        if (m_Graph != null) m_Graph.enabled = true;

        Wake();
    }

    private void Wake()
    {
        IsAwake = true;

        if (bodyCollider != null) bodyCollider.enabled = true;
        if (target != null) target.enabled = true;
        if (bodyRenderer != null) bodyRenderer.color = EnragedColour;

        ShowBanner("Perfect arrival");
        Debug.Log("[ShoreWarden] Every fish is recorded. The warden turns hostile.", this);
    }

    // ------------------------------------------------------------------ graph actions
    // These three methods are the leaves of WardenBrain.asset. The graph decides when each runs.

    public Node.Status BtPatrol()
    {
        if (m_Agent == null || !m_Agent.isOnNavMesh || IsDead) return Node.Status.Failure;

        m_Agent.isStopped = false;
        m_Agent.speed = patrolSpeed;

        // Standing still between legs, but still inside the tree so a changing guard aborts promptly.
        if (Time.time < m_NextPatrolPick) return Node.Status.Running;

        if (!m_HasPatrolPoint)
        {
            if (!TryPickPatrolPoint(out Vector3 point))
            {
                m_NextPatrolPick = Time.time + 1f;
                return Node.Status.Success;
            }

            m_Agent.SetDestination(point);
            m_HasPatrolPoint = true;
            return Node.Status.Running;
        }

        if (m_Agent.pathPending) return Node.Status.Running;

        if (m_Agent.remainingDistance <= m_Agent.stoppingDistance + 0.4f)
        {
            m_HasPatrolPoint = false;
            m_NextPatrolPick = Time.time + patrolPause;
            return Node.Status.Success;
        }

        return Node.Status.Running;
    }

    public Node.Status BtChase()
    {
        if (m_Agent == null || !m_Agent.isOnNavMesh || m_Player == null || IsDead)
            return Node.Status.Failure;

        m_Agent.isStopped = false;
        m_Agent.speed = huntSpeed;

        // The chase never leaves the shore box, so a player swimming out cannot drag him into the lake.
        Vector3 goal = ClampToShore(m_Player.position);

        if (NavMesh.SamplePosition(goal, out NavMeshHit hit, 4f, NavMesh.AllAreas))
        {
            if (hit.position.y < waterLevel + 0.25f) return HoldShore();

            m_Agent.SetDestination(hit.position);
            return Node.Status.Running;
        }

        return HoldShore();
    }

    public Node.Status BtBite()
    {
        if (m_Agent == null || IsDead || !InBiteRange) return Node.Status.Failure;

        m_Agent.isStopped = true;
        m_Agent.ResetPath();

        Vector3 flat = m_Player.position - transform.position;
        flat.y = 0f;
        if (flat.sqrMagnitude > 0.01f)
        {
            Quaternion look = Quaternion.LookRotation(flat.normalized, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * Time.deltaTime);
        }

        if (Time.time >= m_NextBite)
        {
            m_NextBite = Time.time + biteCooldown;

            if (PlayerHealth.Instance != null) PlayerHealth.Instance.TakeDamage(biteDamage);

            if (m_BiteFlash != null) StopCoroutine(m_BiteFlash);
            m_BiteFlash = StartCoroutine(BiteFlash());
        }

        return Node.Status.Running;
    }

    // Keeps the graph ticking while the player is out of reach instead of failing into patrol.
    private Node.Status HoldShore()
    {
        m_Agent.isStopped = false;
        m_Agent.speed = patrolSpeed;

        Vector3 goal = ClampToShore(m_Player.position);
        if (!InsideShore(transform.position) || Vector3.Distance(transform.position, goal) > 1.5f)
        {
            if (NavMesh.SamplePosition(goal, out NavMeshHit hit, 5f, NavMesh.AllAreas) &&
                hit.position.y >= waterLevel + 0.25f)
            {
                m_Agent.SetDestination(hit.position);
            }
        }

        return Node.Status.Running;
    }

    private bool TryPickPatrolPoint(out Vector3 point)
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            Vector2 offset = Random.insideUnitCircle * patrolRadius;
            Vector3 candidate = ClampToShore(m_Home + new Vector3(offset.x, 0f, offset.y));

            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 5f, NavMesh.AllAreas)) continue;
            if (hit.position.y < waterLevel + 0.3f) continue;

            point = hit.position;
            return true;
        }

        point = m_Home;
        return false;
    }

    private IEnumerator BiteFlash()
    {
        if (bodyRenderer == null) yield break;

        bodyRenderer.color = Color.white;
        yield return new WaitForSeconds(0.12f);
        if (!IsDead) bodyRenderer.color = EnragedColour;
        m_BiteFlash = null;
    }

    private void OnSpearKilled(SpearTarget killed)
    {
        if (killed != target || IsDead) return;

        IsDead = true;

        if (m_Agent != null)
        {
            m_Agent.isStopped = true;
            m_Agent.enabled = false;
        }

        if (bodyCollider != null) bodyCollider.enabled = false;
        if (billboard != null) billboard.enabled = false;
        if (bodyRenderer != null) bodyRenderer.color = DeadColour;

        Debug.Log("[ShoreWarden] The warden is dead.", this);
    }

    private static void ShowBanner(string message)
    {
        Canvas canvas = FindAnyObjectByType<Canvas>();
        if (canvas == null) return;

        GameObject root = new GameObject("Warden Banner", typeof(RectTransform));
        root.layer = canvas.gameObject.layer;
        root.transform.SetParent(canvas.transform, false);

        RectTransform rect = (RectTransform)root.transform;
        rect.anchorMin = new Vector2(0.5f, 0.72f);
        rect.anchorMax = new Vector2(0.5f, 0.72f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(900f, 80f);

        TextMeshProUGUI text = root.AddComponent<TextMeshProUGUI>();
        text.text = message;
        text.fontSize = 42f;
        text.fontStyle = FontStyles.Bold;
        text.color = new Color(0.92f, 0.24f, 0.18f, 1f);
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;

        if (TMP_Settings.defaultFontAsset != null) text.font = TMP_Settings.defaultFontAsset;

        Object.Destroy(root, 3.5f);
    }
}
