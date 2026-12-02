
using UnityEngine;
//I LOVE FEETAUGHHHHH

[RequireComponent(typeof(CharacterController))]
public class LandFootsteps : MonoBehaviour
{
    [Header("Wiring")]
    [SerializeField] private CharacterController controller;
    [SerializeField] private AudioSource footstepAudio;

    [Header("Settings")]
    [SerializeField] private float minimumSpeed = 0.1f;

    private bool isInWater;

    private Vector3 lastPosition;

    private void Awake()
    {
        if (controller == null)
            controller = GetComponent<CharacterController>();

        lastPosition = transform.position;

        footstepAudio.loop = true;
        footstepAudio.playOnAwake = false;
    }

    private void Update()
    {
        float speed = new Vector3(
            transform.position.x - lastPosition.x,
            0f,
            transform.position.z - lastPosition.z
        ).magnitude / Mathf.Max(Time.deltaTime, 0.0001f);

        lastPosition = transform.position;

        bool isMoving = speed > minimumSpeed;
        bool shouldPlay = controller.isGrounded &&
                          isMoving &&
                          !isInWater;

        if (shouldPlay && !footstepAudio.isPlaying)
        {
            footstepAudio.Play();
        }
        else if (!shouldPlay && footstepAudio.isPlaying)
        {
            footstepAudio.Stop();
        }
    }

    public void SetInWater(bool value)
    {
        isInWater = value;

        if (isInWater && footstepAudio.isPlaying)
        {
            footstepAudio.Stop();
        }
    }
}