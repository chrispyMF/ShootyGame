using UnityEngine;

/// <summary>
/// Player hit points. Shows a health bar and a red damage flash; on death the
/// player is frozen briefly and then respawned at their starting position.
/// </summary>
public class PlayerHealth : MonoBehaviour
{
    [SerializeField] private float maxHealth = 100f;
    [SerializeField] private float respawnDelay = 2f;
    [SerializeField] private float damageFlashDuration = 0.25f;

    public float MaxHealth => maxHealth;
    public float CurrentHealth { get; private set; }
    public bool IsDead { get; private set; }

    private Vector3 spawnPosition;
    private Quaternion spawnRotation;
    private CharacterController controller;
    private Behaviour[] controlScripts;
    private float flashTimer;
    private float respawnTime;

    private void Awake()
    {
        CurrentHealth = maxHealth;
        spawnPosition = transform.position;
        spawnRotation = transform.rotation;
        controller = GetComponent<CharacterController>();
        controlScripts = new Behaviour[] { GetComponent<PlayerController>(), GetComponent<PlayerShooter>() };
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
        respawnTime = Time.time + respawnDelay;
        // PlayerController re-locks the cursor in OnEnable when we respawn.
        foreach (var b in controlScripts)
            if (b != null) b.enabled = false;
        Debug.Log("Player died");
    }

    private void Update()
    {
        if (flashTimer > 0f) flashTimer -= Time.deltaTime;
        if (IsDead && Time.time >= respawnTime) Respawn();
    }

    private void Respawn()
    {
        // CharacterController overrides transform changes while enabled.
        if (controller != null) controller.enabled = false;
        transform.SetPositionAndRotation(spawnPosition, spawnRotation);
        if (controller != null) controller.enabled = true;

        foreach (var b in controlScripts)
            if (b != null) b.enabled = true;

        CurrentHealth = maxHealth;
        IsDead = false;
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
            GUI.Label(new Rect(0, 0, Screen.width, Screen.height), "YOU DIED", style);
        }
    }
}
