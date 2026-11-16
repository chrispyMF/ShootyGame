using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Fires a hitscan ray from the center of the screen on the Attack action,
/// draws a short-lived tracer line, and damages any EnemyHealth it hits.
/// </summary>
public class PlayerShooter : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private InputActionAsset inputActions;
    [SerializeField] private Camera playerCamera;

    [Header("Weapon")]
    [SerializeField] private float damage = 25f;
    [SerializeField] private float range = 100f;
    [SerializeField] private float fireRate = 6f; // shots per second, held fire is automatic
    [SerializeField] private LayerMask hitMask = ~0;

    [Header("Tracer")]
    [SerializeField] private Material tracerMaterial;
    [SerializeField] private float tracerDuration = 0.05f;
    [SerializeField] private float tracerWidth = 0.02f;
    [SerializeField] private Color tracerColor = new Color(1f, 0.85f, 0.3f);
    [SerializeField] private Vector3 muzzleOffset = new Vector3(0.25f, -0.2f, 0.5f); // camera-local

    private InputAction attackAction;
    private LineRenderer tracer;
    private float nextFireTime;

    private void Awake()
    {
        if (playerCamera == null) playerCamera = Camera.main;
        attackAction = inputActions.FindActionMap("Player", true).FindAction("Attack", true);
        tracer = CreateTracer();
    }

    private void Update()
    {
        // Don't fire on the click that re-locks the cursor.
        if (Cursor.lockState != CursorLockMode.Locked) return;
        if (attackAction.IsPressed() && Time.time >= nextFireTime)
        {
            nextFireTime = Time.time + 1f / fireRate;
            Fire();
        }
    }

    private void Fire()
    {
        Ray ray = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        Vector3 end = ray.origin + ray.direction * range;

        if (Physics.Raycast(ray, out RaycastHit hit, range, hitMask, QueryTriggerInteraction.Ignore))
        {
            end = hit.point;
            var enemy = hit.collider.GetComponentInParent<EnemyHealth>();
            if (enemy != null) enemy.TakeDamage(damage);
        }

        Debug.DrawLine(ray.origin, end, Color.red, 1f); // visible in the Scene view
        StopAllCoroutines();
        StartCoroutine(ShowTracer(playerCamera.transform.TransformPoint(muzzleOffset), end));
    }

    private IEnumerator ShowTracer(Vector3 start, Vector3 end)
    {
        tracer.SetPosition(0, start);
        tracer.SetPosition(1, end);
        tracer.enabled = true;
        yield return new WaitForSeconds(tracerDuration);
        tracer.enabled = false;
    }

    private LineRenderer CreateTracer()
    {
        var go = new GameObject("Tracer");
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.positionCount = 2;
        lr.startWidth = lr.endWidth = tracerWidth;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        // Assign a material in the Inspector so it survives shader stripping in builds.
        lr.material = tracerMaterial != null
            ? tracerMaterial
            : new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = tracerColor };
        lr.startColor = lr.endColor = tracerColor;
        lr.enabled = false;
        return lr;
    }

    private void OnGUI()
    {
        // Simple center-screen crosshair.
        const float size = 4f;
        var rect = new Rect((Screen.width - size) / 2f, (Screen.height - size) / 2f, size, size);
        GUI.color = Color.white;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
    }
}
