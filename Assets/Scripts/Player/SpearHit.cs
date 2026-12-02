
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Animator))]
[RequireComponent(typeof(AudioSource))]
public class SpearHit : MonoBehaviour
{
    [Header("Wiring")]
    [SerializeField] private Animator animator;
    [SerializeField] private Camera viewCamera;
    [SerializeField] private AudioSource audioSource;

    [Header("Attack State")]
    [SerializeField] private string attackStateName = "Thrust";
    [SerializeField] private int animatorLayer = 0;

    [Header("Strike Window (seconds into the clip)")]
    [SerializeField] private float strikeStart = 0.17f;
    [SerializeField] private float strikeEnd = 0.50f;

    [Header("Reach")]
    [SerializeField] private float reach = 2.2f;
    [SerializeField] private float radius = 0.16f;
    [SerializeField] private float castStart = 0.30f;

    [Header("Damage")]
    [SerializeField] private int damage = 1;

    [Header("Hit Sound")]
    [SerializeField] private AudioClip hitSound;
    [Range(0f, 1f)]
    [SerializeField] private float hitVolume = 1f;

    private bool swinging;
    private float lastClipTime;

    private readonly HashSet<SpearTarget> hitThisSwing =
        new HashSet<SpearTarget>();

    private readonly RaycastHit[] hits = new RaycastHit[32];

    private void Awake()
    {
        if (animator == null)
            animator = GetComponent<Animator>();

        if (viewCamera == null)
            viewCamera = GetComponentInParent<Camera>();

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();
    }

    private void Update()
    {
        if (viewCamera == null) return;

        if (FishJournal.IsOpen || FishJournal.CursorFree)
        {
            swinging = false;
            return;
        }

        AnimatorStateInfo state =
            animator.GetCurrentAnimatorStateInfo(animatorLayer);

        if (!state.IsName(attackStateName))
        {
            swinging = false;
            return;
        }

        float clipTime = state.normalizedTime * state.length;

        if (!swinging || clipTime < lastClipTime - 0.0001f)
        {
            swinging = true;
            hitThisSwing.Clear();
        }

        lastClipTime = clipTime;

        if (clipTime < strikeStart) return;
        if (clipTime > strikeEnd) return;

        CastForTargets();
    }

    private void CastForTargets()
    {
        Vector3 origin = viewCamera.transform.position +
                         viewCamera.transform.forward * castStart;

        float distance = Mathf.Max(0.05f, reach - castStart);

        int count = Physics.SphereCastNonAlloc(
            origin,
            radius,
            viewCamera.transform.forward,
            hits,
            distance,
            ~0,
            QueryTriggerInteraction.Collide
        );

        for (int i = 0; i < count; i++)
        {
            Collider collider = hits[i].collider;
            if (collider == null) continue;

            SpearTarget target =
                collider.GetComponentInParent<SpearTarget>();

            if (target == null) continue;
            if (target.IsDead) continue;

            if (hitThisSwing.Contains(target)) continue;

            hitThisSwing.Add(target);

            // Apply damage
            target.TakeHit(
                damage,
                hits[i].point,
                viewCamera.transform.forward
            );

            // PORN sound effect
            if (hitSound != null && audioSource != null)
            {
                audioSource.PlayOneShot(hitSound, hitVolume);
            }
        }
    }

    private void OnDrawGizmosSelected()
    {
        Camera cam = viewCamera != null
            ? viewCamera
            : GetComponentInParent<Camera>();

        if (cam == null) return;

        Vector3 origin = cam.transform.position +
                         cam.transform.forward * castStart;

        Vector3 end = origin +
                      cam.transform.forward *
                      Mathf.Max(0.05f, reach - castStart);

        Gizmos.color = new Color(1f, 0.35f, 0.1f, 0.35f);

        Gizmos.DrawWireSphere(origin, radius);
        Gizmos.DrawWireSphere(end, radius);
        Gizmos.DrawLine(origin, end);
    }
}

