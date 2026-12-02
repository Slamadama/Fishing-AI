
using UnityEngine;

public class WaterAudioController : MonoBehaviour
{
    [Header("Audio Sources")]
    [SerializeField] private AudioSource divingAudio;
    [SerializeField] private AudioSource underwaterAudio;
    [SerializeField] private AudioSource resurfaceAudio;

    [Header("Audio Clips")]
    [SerializeField] private AudioClip divingSound;
    [SerializeField] private AudioClip underwaterLoop;
    [SerializeField] private AudioClip resurfaceSound;


    [Header("I LOVE FEETAUGHHH")]
    [SerializeField] private LandFootsteps footsteps;


    private bool isUnderwater = false;

    
private void OnTriggerEnter(Collider other)
{
    if (!other.CompareTag("Water"))
        return;

    if (isUnderwater)
        return;

    isUnderwater = true;

    if (footsteps != null)
    footsteps.SetInWater(true);

    if (divingSound != null)
        divingAudio.PlayOneShot(divingSound);

    if (underwaterLoop != null)
    {
        underwaterAudio.clip = underwaterLoop;
        underwaterAudio.loop = true;
        underwaterAudio.Play();
    }
}


    private void OnTriggerExit(Collider other)
    {
        if (!other.CompareTag("Water"))
            return;

        if (!isUnderwater)
            return;

        isUnderwater = false;

        if (footsteps != null)
        footsteps.SetInWater(false);

        //UNDERWATER
        underwaterAudio.Stop();

        //RESURFACE
        if (resurfaceSound != null)
            resurfaceAudio.PlayOneShot(resurfaceSound);
    }
}

