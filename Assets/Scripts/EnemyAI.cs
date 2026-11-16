using System.Collections;
using UnityEngine;

/// <summary>
/// Stationary enemy that turns to face the player and fires hitscan shots
/// whenever the player is inside its class range and in line of sight.
/// Shots are deliberately imperfect: the aim trails a moving player and each
/// pellet is scattered inside a cone. Weapon stats and body color come from the class.
/// </summary>
[RequireComponent(typeof(EnemyHealth))]
public class EnemyAI : MonoBehaviour
{
    [SerializeField] private EnemyClass enemyClass = EnemyClass.Rifleman;

    [Header("Aiming")]
    [SerializeField] private float turnSpeed = 270f; // degrees per second
    [SerializeField] private float eyeHeight = 0.5f; // above pivot (unscaled), inside the capsule
    [SerializeField] private LayerMask hitMask = ~0;

    [Header("Tracer")]
    [SerializeField] private Material tracerMaterial;
    [SerializeField] private float tracerDuration = 0.06f;
    [SerializeField] private float tracerWidth = 0.025f;

    public EnemyClass Class => enemyClass;
    public EnemyClassStats Stats => EnemyClassStats.For(enemyClass);
    public int ShotsFired { get; private set; }

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int LegacyColorId = Shader.PropertyToID("_Color");

    private Transform player;
    private Collider playerCollider;
    private EnemyClassStats stats;
    private LineRenderer[] tracers;
    private Coroutine tracerRoutine;
    private float aimTimer;
    private float nextFireTime;
    private Vector3 aimPoint;     // where we're actually aiming; chases the player with a lag
    private bool hasAimPoint;

    public void Configure(EnemyClass cls) => enemyClass = cls; // used by the editor arena builder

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
        if (playerGo == null)
        {
            Debug.LogWarning($"{name}: no GameObject tagged Player found; enemy AI idle.");
            return;
        }
        player = playerGo.transform;
        playerCollider = playerGo.GetComponent<Collider>(); // the CharacterController
    }

    private void Update()
    {
        if (player == null) return;

        Vector3 eye = transform.position + Vector3.up * (eyeHeight * transform.lossyScale.y);
        // Aim at the collider's centre so crouching (a shorter capsule) is still hittable.
        Vector3 target = playerCollider != null ? playerCollider.bounds.center : player.position;
        Vector3 toTarget = target - eye;
        float distance = toTarget.magnitude;

        if (distance > stats.Range || !HasLineOfSight(eye, toTarget, distance))
        {
            aimTimer = 0f;
            hasAimPoint = false;
            return;
        }

        // The aim point trails the real target, so moving targets get missed.
        if (!hasAimPoint) { aimPoint = target; hasAimPoint = true; }
        float follow = stats.AimLag > 0f ? 1f - Mathf.Exp(-Time.deltaTime / stats.AimLag) : 1f;
        aimPoint = Vector3.Lerp(aimPoint, target, follow);

        FaceTowards(aimPoint - eye);

        // Wind-up before the first shot gives the player a moment to react.
        aimTimer += Time.deltaTime;
        if (aimTimer < stats.AimTime || Time.time < nextFireTime) return;

        nextFireTime = Time.time + stats.Cooldown;
        Fire(eye, (aimPoint - eye).normalized);
    }

    private bool HasLineOfSight(Vector3 eye, Vector3 toTarget, float distance)
    {
        // The eye is inside our own capsule, so the ray ignores this enemy's collider.
        if (!Physics.Raycast(eye, toTarget / distance, out RaycastHit hit, distance + 0.5f,
                             hitMask, QueryTriggerInteraction.Ignore))
            return false;
        return hit.collider.transform == player || hit.collider.transform.IsChildOf(player);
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
        ShotsFired++;
        Quaternion basis = Quaternion.LookRotation(aimDir);
        float spread = Mathf.Tan(stats.SpreadDegrees * Mathf.Deg2Rad);
        float bodyRadius = 0.5f * Mathf.Max(transform.lossyScale.x, transform.lossyScale.z);
        Vector3 muzzle = eye + aimDir * (bodyRadius + 0.05f); // just outside the capsule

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
