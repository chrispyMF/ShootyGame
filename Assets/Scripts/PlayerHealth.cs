using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Player hit points. Shows a health bar and a red damage flash. On death the
/// controls freeze, "YOU DIED" is shown, and the scene reloads to restart the game.
/// </summary>
public class PlayerHealth : MonoBehaviour
{
    [SerializeField] private float maxHealth = 100f;
    [SerializeField] private float restartDelay = 2f;
    [SerializeField] private float damageFlashDuration = 0.25f;

    public float MaxHealth => maxHealth;
    public float CurrentHealth { get; private set; }
    public bool IsDead { get; private set; }

    private float flashTimer;
    private float restartTime;

    private void Awake()
    {
        CurrentHealth = maxHealth;
    }

    public void TakeDamage(float amount)
    {
        if (IsDead || amount <= 0f) return;

        CurrentHealth = Mathf.Max(CurrentHealth - amount, 0f);
        flashTimer = damageFlashDuration;

        if (CurrentHealth <= 0f) Die();
    }

    private void Die()
    {
        IsDead = true;
        restartTime = Time.time + restartDelay;
        foreach (var b in new Behaviour[] { GetComponent<PlayerMovement>(), GetComponent<PlayerShooter>() })
            if (b != null) b.enabled = false;
        Debug.Log("Player died - restarting");
    }

    private void Update()
    {
        if (flashTimer > 0f) flashTimer -= Time.deltaTime;
        if (IsDead && Time.time >= restartTime) Restart();
    }

    private static void Restart()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.buildIndex >= 0)
        {
            SceneManager.LoadScene(scene.buildIndex);
            return;
        }
#if UNITY_EDITOR
        // Scene isn't in Build Settings: the editor can still reload it by path.
        UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(
            scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#else
        Debug.LogError($"Can't restart: scene '{scene.name}' is not in Build Settings.");
#endif
    }

    private void OnGUI()
    {
        if (flashTimer > 0f)
        {
            GUI.color = new Color(1f, 0f, 0f, 0.35f * flashTimer / damageFlashDuration);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        }

        const float w = 220f, h = 18f, pad = 20f;
        var back = new Rect(pad, Screen.height - pad - h, w, h);
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(back, Texture2D.whiteTexture);
        GUI.color = Color.Lerp(Color.red, Color.green, CurrentHealth / maxHealth);
        GUI.DrawTexture(new Rect(back.x + 2, back.y + 2, (w - 4) * CurrentHealth / maxHealth, h - 4),
                        Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(back.x + 6, back.y - 1, w, h + 4), $"HP {Mathf.CeilToInt(CurrentHealth)}");

        if (IsDead)
        {
            var style = new GUIStyle(GUI.skin.label) { fontSize = 36, alignment = TextAnchor.MiddleCenter };
            style.normal.textColor = Color.red;
            GUI.Label(new Rect(0, 0, Screen.width, Screen.height), "YOU DIED", style);
        }
    }
}
