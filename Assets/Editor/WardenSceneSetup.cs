// Editor convenience for the warden. ShoreWarden creates its NavMeshAgent at runtime, so without
// this the component only exists while playing. This adds a real (disabled) agent to Lake Warden
// and restores his Body if a Play session left it hidden, so the warden is visible and editable in
// the Scene view. The runtime script still enables and places the agent when he appears.
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

internal static class WardenSceneSetup
{
    private const string ScenePath = "Assets/Scenes/SampleScene.unity";

    [MenuItem("Tools/Fishing AI/Set Up Warden In Scene")]
    private static void RunFromMenu()
    {
        Apply();
    }

    [InitializeOnLoadMethod]
    private static void RunOnLoad()
    {
        EditorApplication.delayCall += Apply;
        EditorSceneManager.sceneOpened += (scene, mode) => Apply();

        // With "Reload Scene" disabled, Play mode changes stick around afterwards. Restore the
        // editable state (Body visible, agent off) as soon as we are back in edit mode.
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode)
                EditorApplication.delayCall += Apply;
        };
    }

    private static void Apply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;

        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath) return;

        ShoreWarden wardenComponent = Object.FindAnyObjectByType<ShoreWarden>();
        if (wardenComponent == null) return;

        GameObject warden = wardenComponent.gameObject;
        bool changed = false;

        // Play mode deactivates the Body before the journal is complete. With Reload Scene turned
        // off, that can stick to the edit-mode scene, so restore it here.
        Transform body = warden.transform.Find("Body");
        if (body != null)
        {
            if (!body.gameObject.activeSelf)
            {
                body.gameObject.SetActive(true);
                changed = true;
            }

            SpriteRenderer renderer = body.GetComponent<SpriteRenderer>();
            if (renderer != null)
            {
                if (!renderer.enabled)
                {
                    renderer.enabled = true;
                    changed = true;
                }

                // The sprite is centre-pivoted, so the body child must sit half a sprite above the
                // warden's feet. Without this his legs are buried in the shore.
                if (renderer.sprite != null)
                {
                    Vector3 home = body.localPosition;
                    float stand = renderer.sprite.bounds.extents.y * body.localScale.y;

                    if (Mathf.Abs(home.y - stand) > 0.01f)
                    {
                        home.y = stand;
                        body.localPosition = home;
                        changed = true;
                    }
                }
            }

            SpearTarget target = body.GetComponent<SpearTarget>();
            if (target != null && !target.enabled)
            {
                target.enabled = true;
                changed = true;
            }
        }

        NavMeshAgent agent = warden.GetComponent<NavMeshAgent>();
        if (agent == null)
        {
            agent = warden.AddComponent<NavMeshAgent>();
            agent.radius = 0.45f;
            agent.height = 1.9f;
            agent.baseOffset = 0f;
            agent.speed = 1.7f;
            agent.acceleration = 14f;
            agent.angularSpeed = 540f;
            agent.updateRotation = false;
            agent.stoppingDistance = 0.15f;
            agent.autoBraking = true;
            changed = true;
        }

        // Stored disabled: the authored position is above the baked shore, and ShoreWarden moves
        // him onto the mesh before switching the agent on.
        if (agent.enabled)
        {
            agent.enabled = false;
            changed = true;
        }

        // The authored position can sit above the shore. Drop it onto the baked NavMesh so the
        // warden does not float in the Scene view; the runtime does the same before enabling.
        if (NavMesh.SamplePosition(warden.transform.position, out NavMeshHit hit, 20f, NavMesh.AllAreas) &&
            Vector3.Distance(warden.transform.position, hit.position) > 0.1f)
        {
            warden.transform.position = hit.position;
            changed = true;
        }

        if (!changed) return;

        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log("[Warden] Scene updated: Body visible, agent disabled and warden placed on the " +
                  "shore. Save the scene (Ctrl+S) to keep it.", warden);
    }
}
