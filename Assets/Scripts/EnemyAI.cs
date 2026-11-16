using System.Collections;
using UnityEngine;

/// <summary>
/// Stationary enemy that turns to face the player and fires hitscan shots
/// whenever the player is inside its class range and in line of sight.
/// Weapon stats and body color come from the enemy's class.
/// </summary>
[RequireComponent(typeof(EnemyHealth))]
public class EnemyAI : MonoBehaviour
{
    [SerializeField] private EnemyClass enemyClass = EnemyClass.Rifleman;

    [Header("Aiming")]
    [SerializeField] private float turnSpeed = 270f; // degrees per second
    [SerializeField] private float eyeHeight = 0.5f; // above pivot, inside the capsule
    [SerializeField] private float targetHeight = 0.4f; // aim point above the player's pivot
    [SerializeField] private LayerMask hitMask = ~0;

    [Header("Tracer")]
    [SerializeField] private Material tracerMaterial;
    [SerializeField] private float tracerDuration = 0.06f;
    [SerializeField] private float tracerWidth = 0.025f;

    public EnemyClass Class => enemyClass;
    public EnemyClassStats Stats => EnemyClassStats.For(enemyClass);

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int LegacyColorId = Shader.PropertyToID("_Color");

    private Transform player;
    private EnemyClassStats stats;
    private LineRenderer[] tracers;
    private Coroutine tracerRoutine;
    private float aimTimer;
    private float nextFireTime;

    private void Awake()
    {
        stats = EnemyClassStats.For(enemyClass);
        ApplyClassColor();
        tracers = new LineRenderer[stats.Pellets];
        for (int i = 0; i < tracers.Length; i++) tracers[i] = CreateTracer(i);
    }

    private void Start()
    {
        var playerGo = GameObject.FindGameObjectWithTag("Player");
        if (playerGo != null) player = playerGo.transform;
        else Debug.LogWarning($"{name}: no GameObject tagged Player found; enemy AI idle.");
    }

    private void Update()
    {
        if (player == null) return;

        Vector3 eye = transform.position + Vector3.up * eyeHeight;
        Vector3 target = player.position + Vector3.up * targetHeight;
        Vector3 toTarget = target - eye;
        float distance = toTarget.magnitude;

        if (distance > stats.Range || !HasLineOfSight(eye, toTarget, distance))
        {
            aimTimer = 0f;
            return;
        }

        FaceTowards(toTarget);

        // Wind-up before the first shot gives the player a moment to react.
        aimTimer += Time.deltaTime;
        if (aimTimer < stats.AimTime || Time.time < nextFireTime) return;

        nextFireTime = Time.time + stats.Cooldown;
        Fire(eye, toTarget / distance);
    }

    private bool HasLineOfSight(Vector3 eye, Vector3 toTarget, float distance)
    {
        // The eye is inside our own capsule, so the ray ignores this enemy's collider.
        if (!Physics.Raycast(eye, toTarget / distance, out RaycastHit hit, distance + 0.5f,
                             hitMask, QueryTriggerInteraction.Ignore))
            return false;
        return hit.transform == player || hit.transform.IsChildOf(player);
    }

    private void FaceTowards(Vector3 direction)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f) return;
        Quaternion goal = Quaternion.LookRotation(direction);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, goal, turnSpeed * Time.deltaTime);
    }

    private void Fire(Vector3 eye, Vector3 aimDir)
    {
        Quaternion basis = Quaternion.LookRotation(aimDir);
        float spread = Mathf.Tan(stats.SpreadDegrees * Mathf.Deg2Rad);
        Vector3 muzzle = eye + aimDir * 0.55f; // just outside the capsule

        for (int i = 0; i < stats.Pellets; i++)
        {
            Vector2 jitter = Random.insideUnitCircle * spread;
            Vector3 dir = (basis * new Vector3(jitter.x, jitter.y, 1f)).normalized;
            Vector3 end = eye + dir * stats.Range;

            if (Physics.Raycast(eye, dir, out RaycastHit hit, stats.Range, hitMask, QueryTriggerInteraction.Ignore))
            {
                end = hit.point;
                var health = hit.collider.GetComponentInParent<PlayerHealth>();
                if (health != null) health.TakeDamage(stats.Damage);
            }

            tracers[i].SetPosition(0, muzzle);
            tracers[i].SetPosition(1, end);
        }

        if (tracerRoutine != null) StopCoroutine(tracerRoutine);
        tracerRoutine = StartCoroutine(ShowTracers());
    }

    private IEnumerator ShowTracers()
    {
        foreach (var t in tracers) t.enabled = true;
        yield return new WaitForSeconds(tracerDuration);
        foreach (var t in tracers) t.enabled = false;
        tracerRoutine = null;
    }

    private void ApplyClassColor()
    {
        // Instance materials keep EnemyHealth's hit flash (a property block) working on top.
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            if (r is LineRenderer) continue;
            var mat = r.material;
            if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, stats.Color);
            if (mat.HasProperty(LegacyColorId)) mat.SetColor(LegacyColorId, stats.Color);
        }
    }

    private LineRenderer CreateTracer(int index)
    {
        var go = new GameObject($"Tracer_{index}");
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.positionCount = 2;
        lr.startWidth = lr.endWidth = tracerWidth;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.material = tracerMaterial != null
            ? tracerMaterial
            : new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        lr.startColor = lr.endColor = stats.Color;
        lr.enabled = false;
        return lr;
    }

    private void OnDrawGizmosSelected()
    {
        var s = EnemyClassStats.For(enemyClass);
        Gizmos.color = s.Color;
        Gizmos.DrawWireSphere(transform.position, s.Range);
    }
}
