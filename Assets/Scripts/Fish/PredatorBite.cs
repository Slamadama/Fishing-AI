// Lets an aggressive fish bite the player when it gets close, on a cooldown.
using UnityEngine;

[RequireComponent(typeof(SpearTarget))]
public class PredatorBite : MonoBehaviour
{
    [Header("Bite")]
    [SerializeField] private int damage = 10;
    [SerializeField] private float biteRange = 2.2f;
    [SerializeField] private float cooldown = 1.25f;

    private SpearTarget m_Target;
    private float m_NextBiteTime;

    private void Awake()
    {
        m_Target = GetComponent<SpearTarget>();

        // Stagger the first bite so a shoal of predators does not hit on the same frame.
        m_NextBiteTime = Time.time + Random.Range(0f, cooldown);
    }

    private void Update()
    {
        // A fish that has been speared must not land one last bite while it rolls over.
        if (m_Target != null && m_Target.IsDead) return;

        PlayerHealth player = PlayerHealth.Instance;
        if (player == null || player.IsDead) return;

        if (Time.time < m_NextBiteTime) return;

        // The fish only reaches the player if it is close enough to bite; the charge action does the chasing.
        if (Vector3.Distance(transform.position, player.transform.position) > biteRange) return;

        m_NextBiteTime = Time.time + cooldown;
        player.TakeDamage(damage);
    }
}
