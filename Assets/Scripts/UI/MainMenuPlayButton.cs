// The main menu's Play button loads the game scene.
using UnityEngine;
using UnityEngine.SceneManagement;

public class MainMenuPlayButton : MonoBehaviour
{
    private const string DefaultScene = "SampleScene";

    [SerializeField] private string m_SceneName = DefaultScene;

    public void Play()
    {
        SceneManager.LoadScene(string.IsNullOrEmpty(m_SceneName) ? DefaultScene : m_SceneName);
    }
}
