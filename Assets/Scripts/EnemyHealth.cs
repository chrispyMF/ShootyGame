using System.Collections;
using UnityEngine;

/// <summary>
/// Tracks enemy health. Flashes white when hit and destroys the GameObject at 0.
/// </summary>
public class EnemyHealth : MonoBehaviour
{
    [SerializeField] private float maxHealth = 100f;
    [SerializeField] private float hitFlashDuration = 0.08f;

    public float MaxHealth => maxHealth;
    public float CurrentHealth { get; private set; }
    public bool IsDead { get; private set; }

    private Renderer[] renderers;
    private MaterialPropertyBlock block;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private void Awake()
    {
        CurrentHealth = maxHealth;
        renderers = GetComponentsInChildren<Renderer>();
        block = new MaterialPropertyBlock();
    }

    public void TakeDamage(float amount)
    {
        if (IsDead || amount <= 0f) return;

        CurrentHealth = Mathf.Max(CurrentHealth - amount, 0f);
        Debug.Log($"{name} hit for {amount}, health {CurrentHealth}/{maxHealth}");

        if (CurrentHealth <= 0f)
        {
            IsDead = true;
            Destroy(gameObject);
            return;
        }

        StopAllCoroutines();
        StartCoroutine(HitFlash());
    }

    private IEnumerator HitFlash()
    {
        block.SetColor(BaseColorId, Color.white);
        foreach (var r in renderers) r.SetPropertyBlock(block);
        yield return new WaitForSeconds(hitFlashDuration);
        foreach (var r in renderers) r.SetPropertyBlock(null);
    }
}
