
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Animator))]
[RequireComponent(typeof(AudioSource))]
public class SpearAttack : MonoBehaviour
{
    [Header("Wiring")]
    [SerializeField] private Animator animator;
    [SerializeField] private AudioSource audioSource;

    [Header("Animation")]
    [SerializeField] private string attackStateName = "Thrust";
    [SerializeField] private int animatorLayer = 0;

    [Header("Audio")]
    [SerializeField] private AudioClip thrustSound;
    [Range(0f, 1f)]
    [SerializeField] private float soundVolume = 1f;

    [Header("Tuning")]
    [SerializeField] private float cooldown = 0.55f;

    private int attackStateHash;
    private float nextAttackTime;

    private void Awake()
    {
        if (animator == null)
            animator = GetComponent<Animator>();

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();

        attackStateHash = Animator.StringToHash(attackStateName);

        if (!animator.HasState(animatorLayer, attackStateHash))
        {
            Debug.LogWarning(
                "SpearAttack: the Animator has no state called '" +
                attackStateName + "'.", this);

            enabled = false;
        }
    }

    private void Update()
    {
        if (FishJournal.IsOpen || FishJournal.CursorFree) return;
        if (PlayerHealth.Instance != null && PlayerHealth.Instance.IsDead) return;
        if (Mouse.current == null) return;
        if (!Mouse.current.leftButton.wasPressedThisFrame) return;
        if (Time.time < nextAttackTime) return;

        // Play thrust animation
        animator.Play(attackStateHash, animatorLayer, 0f);

        // Play spear thrust sound
        if (thrustSound != null && audioSource != null)
        {
            audioSource.PlayOneShot(thrustSound, soundVolume);
        }

        nextAttackTime = Time.time + cooldown;
    }
}
