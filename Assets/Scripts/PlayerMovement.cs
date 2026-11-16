using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Quake-style first-person movement on a CharacterController:
///  - Ground friction + acceleration, and air strafing with a capped wish speed
///    (turn the mouse while holding a strafe key in the air to gain speed).
///  - Bunny hopping: friction is skipped on the frame you land with a jump queued,
///    so chained jumps keep (and with air strafing, build) momentum.
///    Hold Jump to auto-hop, or time presses with the jump buffer.
///  - Wall running on near-vertical surfaces while airborne and holding forward,
///    with reduced gravity and a wall jump that kicks you off the wall.
///  - Camera polish: strafe tilt, wall-run tilt, speed-based FOV, head bob,
///    landing dip, plus an on-screen speedometer.
///
///  - Slope-aware ground movement with ground snapping, so you can walk up/down ramps
///    and stand on ledges without drifting.
///  - Sprint, crouch, and sliding: crouch while sprinting to slide, or hold crouch on a
///    steep slope to slide down it.
///
/// Expected hierarchy: Player (this, yaw) > CameraHolder (pitch) > Main Camera (roll, bob).
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private InputActionAsset inputActions;
    [SerializeField] private Transform cameraHolder;   // pitches up/down
    [SerializeField] private Camera playerCamera;      // rolls, bobs, FOV

    [Header("Look")]
    [SerializeField] private float mouseSensitivity = 0.1f;
    [SerializeField] private float gamepadSensitivity = 150f;
    [SerializeField] private float maxPitch = 89f;

    [Header("Ground")]
    [SerializeField] private float maxGroundSpeed = 7.5f;
    [SerializeField] private float groundAcceleration = 12f;
    [SerializeField] private float friction = 6f;
    [SerializeField] private float stopSpeed = 2f;        // friction acts as if at least this fast, so you stop crisply
    [SerializeField] private float groundStickForce = 2f; // keeps the controller snapped to slopes
    [SerializeField] private float groundSnapDistance = 0.5f; // follow the ground down over crests and steps
    [SerializeField] private LayerMask groundMask = ~0;

    [Header("Sprint / Crouch")]
    [SerializeField] private float sprintSpeed = 10.5f;
    [SerializeField] private float crouchSpeed = 3.5f;
    [SerializeField] private float crouchHeight = 1.1f;
    [SerializeField] private float crouchTransitionSpeed = 8f; // metres of height per second

    [Header("Slide")]
    [SerializeField] private float slideMinStartSpeed = 6f;   // sprint + crouch above this speed starts a slide
    [SerializeField] private float slideBoost = 3f;           // burst of speed when a slide starts
    [SerializeField] private float slideBoostMaxSpeed = 15f;  // no boost above this speed
    [SerializeField] private float slideCooldown = 0.6f;      // between boosts, so crouch spam isn't a speed hack
    [SerializeField] private float slideFriction = 0.8f;
    [SerializeField] private float slideEndSpeed = 3f;
    [SerializeField] private float slideSlopeMinAngle = 15f;  // holding crouch on slopes this steep slides you down
    [SerializeField] private float slideGravityScale = 1f;

    [Header("Air")]
    [SerializeField] private float airAcceleration = 40f;
    [SerializeField] private float airWishSpeedCap = 0.8f; // the Quake air-strafe cap; higher = easier strafing
    [SerializeField] private float maxSpeed = 30f;         // hard safety cap on total speed
    [SerializeField] private float gravity = 20f;

    [Header("Jump / Bunny hop")]
    [SerializeField] private float jumpHeight = 1.1f;
    [SerializeField] private bool autoBunnyHop = true;   // hold Jump to hop on every landing
    [SerializeField] private float jumpBufferTime = 0.12f;
    [SerializeField] private float coyoteTime = 0.1f;

    [Header("Wall run")]
    [SerializeField] private LayerMask wallRunMask = ~0;
    [SerializeField] private float wallCheckDistance = 0.4f;   // beyond the controller radius
    [SerializeField] private float wallRunMinHeight = 1.0f;    // feet must be this far off the ground
    [SerializeField] private float wallRunMinSpeed = 4f;       // speed along the wall to start/keep running
    [SerializeField] private float wallRunSpeed = 10f;         // holding forward accelerates up to this
    [SerializeField] private float wallRunAcceleration = 8f;
    [SerializeField] private float wallRunGravity = 3f;
    [SerializeField] private float wallRunStartLift = 1.5f;    // minimum upward speed when a run starts
    [SerializeField] private float wallRunMaxDuration = 1.75f; // gravity ramps back to full over this time
    [SerializeField] private float wallJumpOutForce = 7f;
    [SerializeField] private float wallJumpUpScale = 1f;       // multiplies normal jump velocity
    [SerializeField] private float wallRunCooldown = 0.3f;

    [Header("Camera polish")]
    [SerializeField] private float baseFov = 75f;
    [SerializeField] private float speedFovBoost = 15f;       // extra FOV at fullSpeedFov
    [SerializeField] private float fullSpeedFov = 20f;
    [SerializeField] private float wallRunFovBoost = 5f;
    [SerializeField] private float fovSmoothing = 6f;
    [SerializeField] private float strafeTilt = 2.5f;
    [SerializeField] private float wallRunTilt = 15f;
    [SerializeField] private float tiltSmoothing = 8f;
    [SerializeField] private float bobFrequency = 9f;
    [SerializeField] private float bobAmplitude = 0.05f;
    [SerializeField] private float landingDipScale = 0.02f;   // metres of dip per m/s of impact
    [SerializeField] private float maxLandingDip = 0.3f;
    [SerializeField] private float landingRecovery = 8f;
    [SerializeField] private bool showSpeedometer = true;

    // State
    public Vector3 Velocity => velocity;
    public float HorizontalSpeed => new Vector3(velocity.x, 0f, velocity.z).magnitude;
    public bool IsGrounded { get; private set; }
    public bool IsWallRunning { get; private set; }
    public bool IsCrouching { get; private set; }
    public bool IsSliding { get; private set; }
    public Vector3 GroundNormal => groundNormal;

    private CharacterController controller;
    private InputAction moveAction, lookAction, jumpAction, crouchAction, sprintAction;
    private Vector3 groundNormal = Vector3.up;
    private bool groundedMove;      // this frame's Move is a grounded (slope-following) move
    private float standHeight;
    private Vector3 standCenter;
    private Vector3 standCameraPos;
    private float slideCooldownTimer;
    private Vector3 velocity;
    private float preMoveVerticalSpeed;
    private Vector2 moveInput;
    private float pitch;

    private float jumpBufferTimer;
    private float lastGroundedTime = -1f;
    private bool jumpedSinceGrounded;

    private Vector3 wallNormal;
    private Vector3 lastWallNormal;
    private float wallRunTimer;
    private float wallRunCooldownTimer;

    private float currentRoll;
    private float bobTimer;
    private Vector3 bobOffset;
    private float landingOffset;
    private float landingOffsetVelocity;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (playerCamera == null) playerCamera = GetComponentInChildren<Camera>();
        if (cameraHolder == null && playerCamera != null) cameraHolder = playerCamera.transform.parent;

        var map = inputActions.FindActionMap("Player", throwIfNotFound: true);
        moveAction = map.FindAction("Move", true);
        lookAction = map.FindAction("Look", true);
        jumpAction = map.FindAction("Jump", true);
        crouchAction = map.FindAction("Crouch", true);
        sprintAction = map.FindAction("Sprint", true);

        standHeight = controller.height;
        standCenter = controller.center;
        if (cameraHolder != null) standCameraPos = cameraHolder.localPosition;
    }

    private void OnEnable()
    {
        inputActions.FindActionMap("Player").Enable();
        LockCursor(true);
    }

    private void OnDisable()
    {
        inputActions.FindActionMap("Player").Disable();
        LockCursor(false);
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        HandleCursor();
        if (Cursor.lockState == CursorLockMode.Locked) HandleLook();
        ReadInput(dt);

        bool wasGrounded = IsGrounded;
        IsGrounded = CheckGrounded();
        if (IsGrounded)
        {
            lastGroundedTime = Time.time;
            jumpedSinceGrounded = false;
            lastWallNormal = Vector3.zero; // touching ground lets you run the same wall again
            if (!wasGrounded) OnLand(-preMoveVerticalSpeed);
        }

        wallRunCooldownTimer -= dt;
        UpdateWallRun(dt);
        UpdateCrouchAndSlide(dt, justLanded: IsGrounded && !wasGrounded);

        if (IsWallRunning) WallRunMove(dt);
        else if (IsGrounded && IsSliding) SlideMove(dt);
        else if (IsGrounded) GroundMove(dt);
        else AirMove(dt);

        if (velocity.magnitude > maxSpeed) velocity = velocity.normalized * maxSpeed;
        preMoveVerticalSpeed = velocity.y; // collisions during Move clip this, so keep it for landing impact

        // On the ground, move along the surface instead of horizontally: walking downhill
        // no longer launches you off the slope, and uphill doesn't fight the stick force.
        groundedMove = IsGrounded && velocity.y <= 0f;
        Vector3 move = velocity;
        if (groundedMove) move.y = AlongSlopeVertical(velocity, groundNormal) - groundStickForce;
        controller.Move(move * dt);
        if (groundedMove && !controller.isGrounded) SnapToGround();

        UpdateControllerHeight(dt);
    }

    private void LateUpdate()
    {
        UpdateCameraEffects(Time.deltaTime);
    }

    // ---------------------------------------------------------------- input & look

    private void ReadInput(float dt)
    {
        moveInput = Vector2.ClampMagnitude(moveAction.ReadValue<Vector2>(), 1f);

        if (jumpAction.WasPressedThisFrame()) jumpBufferTimer = jumpBufferTime;
        else jumpBufferTimer -= dt;
    }

    /// <summary>A buffered press always counts; holding Jump counts only for ground hops.</summary>
    private bool WantsGroundJump => jumpBufferTimer > 0f || (autoBunnyHop && jumpAction.IsPressed());

    private void ConsumeJump() => jumpBufferTimer = 0f;

    private void HandleLook()
    {
        Vector2 look = lookAction.ReadValue<Vector2>();
        bool isMouse = lookAction.activeControl?.device is Pointer;
        look *= isMouse ? mouseSensitivity : gamepadSensitivity * Time.deltaTime;

        transform.Rotate(0f, look.x, 0f);
        pitch = Mathf.Clamp(pitch - look.y, -maxPitch, maxPitch);
    }

    private void HandleCursor()
    {
        // Esc frees the mouse; clicking the Game view grabs it again.
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) LockCursor(false);
        else if (Cursor.lockState != CursorLockMode.Locked &&
                 Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) LockCursor(true);
    }

    private static void LockCursor(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    private Vector3 WishDirection()
    {
        Vector3 dir = transform.right * moveInput.x + transform.forward * moveInput.y;
        return dir.sqrMagnitude > 1f ? dir.normalized : dir;
    }

    // ---------------------------------------------------------------- ground & air

    private bool IsWalkable(Vector3 normal) => normal.y >= Mathf.Cos(controller.slopeLimit * Mathf.Deg2Rad) - 0.001f;

    /// <summary>Distance from the capsule centre to where the bottom sphere's centre would rest on the ground.</summary>
    private float GroundProbeBase(float castRadius) => controller.height * 0.5f - castRadius + controller.skinWidth;

    /// <summary>
    /// Finds walkable ground under the player within <paramref name="extra"/> metres.
    /// A sphere cast can report a steep normal when it clips the edge of a box or a stair
    /// nose, so a ray straight down from the centre gets a second say before we give up.
    /// </summary>
    private bool ProbeGround(float extra, out RaycastHit hit)
    {
        float radius = controller.radius * 0.95f;
        Vector3 origin = transform.TransformPoint(controller.center);
        float dist = GroundProbeBase(radius) + extra;
        if (Physics.SphereCast(origin, radius, Vector3.down, out hit, dist, groundMask, QueryTriggerInteraction.Ignore))
        {
            if (IsWalkable(hit.normal)) return true;
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit ray, controller.height * 0.5f + controller.skinWidth + extra + 0.1f,
                                groundMask, QueryTriggerInteraction.Ignore) && IsWalkable(ray.normal))
            {
                hit.normal = ray.normal;
                return true;
            }
        }
        return false;
    }

    private bool CheckGrounded()
    {
        groundNormal = Vector3.up;
        if (velocity.y > 0.1f) return false; // moving up (just jumped / launched)

        if (ProbeGround(0.05f, out RaycastHit hit))
        {
            groundNormal = hit.normal;
            return true;
        }
        // Touching something below that the probe can't stand on (a steep slope or a ledge
        // we're mostly hanging off): not grounded, so gravity and collision sliding take over.
        return false;
    }

    /// <summary>Vertical speed that keeps a horizontal velocity flush with a ground plane.</summary>
    private static float AlongSlopeVertical(Vector3 v, Vector3 n) =>
        n.y > 0.01f ? -(n.x * v.x + n.z * v.z) / n.y : 0f;

    private void SnapToGround()
    {
        // Walking over a crest or down a step leaves us hovering for a frame; pull back down
        // onto walkable ground so we keep ground friction and control instead of going airborne.
        if (!ProbeGround(groundSnapDistance, out RaycastHit hit)) return;
        float drop = hit.distance - GroundProbeBase(controller.radius * 0.95f);
        if (drop > 0.001f) controller.Move(Vector3.down * drop);
    }

    private float CurrentGroundSpeed =>
        IsCrouching ? crouchSpeed : sprintAction.IsPressed() && moveInput.y > 0.1f ? sprintSpeed : maxGroundSpeed;

    private void GroundMove(float dt)
    {
        if (WantsGroundJump)
        {
            // Bunny hop: jump straight away and skip friction this frame, so speed carries over.
            Jump();
            AirMove(dt);
            return;
        }

        ApplyFriction(dt, friction);
        Vector3 wishDir = WishDirection();
        Accelerate(wishDir, wishDir.magnitude * CurrentGroundSpeed, groundAcceleration, dt);
        velocity.y = -groundStickForce;
    }

    // ---------------------------------------------------------------- crouch & slide

    private Vector3 DownhillDirection()
    {
        var d = new Vector3(groundNormal.x, 0f, groundNormal.z);
        return d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.zero;
    }

    private float GroundSlopeAngle => Vector3.Angle(groundNormal, Vector3.up);

    private void UpdateCrouchAndSlide(float dt, bool justLanded)
    {
        slideCooldownTimer -= dt;
        bool crouchHeld = crouchAction.IsPressed();
        bool onSlideSlope = IsGrounded && GroundSlopeAngle >= slideSlopeMinAngle;

        if (IsSliding)
        {
            bool keep = crouchHeld && !IsWallRunning &&
                        (!IsGrounded || onSlideSlope || HorizontalSpeed > slideEndSpeed);
            if (!keep) IsSliding = false;
        }
        else if (crouchHeld && IsGrounded && !IsWallRunning)
        {
            // Sprint, then crouch (or land while holding crouch) to slide.
            bool fastEnough = HorizontalSpeed >= slideMinStartSpeed;
            bool sprintSlide = crouchAction.WasPressedThisFrame() && sprintAction.IsPressed() && fastEnough;
            bool landingSlide = justLanded && fastEnough;
            // Holding crouch on a steep slope slides you down it, unless you're pushing uphill.
            bool slopeSlide = onSlideSlope && Vector3.Dot(WishDirection(), DownhillDirection()) > -0.5f;

            if (sprintSlide || landingSlide) StartSlide(boost: true);
            else if (slopeSlide) StartSlide(boost: false);
        }

        if (crouchHeld || IsSliding) IsCrouching = true;
        else if (IsCrouching && HasHeadroom()) IsCrouching = false;
    }

    private void StartSlide(bool boost)
    {
        IsSliding = true;
        if (!boost || slideCooldownTimer > 0f) return;

        slideCooldownTimer = slideCooldown;
        Vector3 horizontal = new Vector3(velocity.x, 0f, velocity.z);
        float speed = horizontal.magnitude;
        if (speed < 0.1f || speed >= slideBoostMaxSpeed) return;
        float boosted = Mathf.Min(speed + slideBoost, slideBoostMaxSpeed);
        horizontal *= boosted / speed;
        velocity.x = horizontal.x;
        velocity.z = horizontal.z;
    }

    private void SlideMove(float dt)
    {
        if (WantsGroundJump)
        {
            // Slide-jump keeps all the slide's momentum.
            IsSliding = false;
            Jump();
            AirMove(dt);
            return;
        }

        ApplyFriction(dt, slideFriction);

        // Gravity pulls you down the slope: the along-surface part of gravity, horizontal component.
        Vector3 slopeGravity = Vector3.ProjectOnPlane(Vector3.down, groundNormal) * (gravity * slideGravityScale);
        velocity.x += slopeGravity.x * dt;
        velocity.z += slopeGravity.z * dt;

        // A little steering, Quake air-strafe style, so you can carve but not accelerate on flat ground.
        Vector3 wishDir = WishDirection();
        AirAccelerate(wishDir, wishDir.magnitude * maxGroundSpeed, dt);
        velocity.y = -groundStickForce;
    }

    private bool HasHeadroom()
    {
        float radius = controller.radius * 0.95f;
        Vector3 topSphere = transform.TransformPoint(controller.center + Vector3.up * (controller.height * 0.5f - controller.radius));
        float needed = standHeight - controller.height + controller.skinWidth;
        return !Physics.SphereCast(topSphere, radius, Vector3.up, out _, needed, groundMask, QueryTriggerInteraction.Ignore);
    }

    private void UpdateControllerHeight(float dt)
    {
        float target = IsCrouching ? crouchHeight : standHeight;
        float h = Mathf.MoveTowards(controller.height, target, crouchTransitionSpeed * dt);
        if (!Mathf.Approximately(h, controller.height))
        {
            // Shrink/grow from the head so the feet stay planted.
            controller.height = h;
            controller.center = standCenter + Vector3.up * ((h - standHeight) * 0.5f);
        }
        if (cameraHolder != null)
            cameraHolder.localPosition = standCameraPos + Vector3.up * (controller.height - standHeight);
    }

    private void AirMove(float dt)
    {
        // Coyote time: a jump just after walking off a ledge still counts.
        if (!jumpedSinceGrounded && jumpBufferTimer > 0f && Time.time - lastGroundedTime <= coyoteTime)
        {
            Jump();
        }

        Vector3 wishDir = WishDirection();
        float wishSpeed = wishDir.magnitude * maxGroundSpeed;
        AirAccelerate(wishDir, wishSpeed, dt);
        velocity.y -= gravity * dt;
    }

    private void Jump()
    {
        ConsumeJump();
        velocity.y = JumpVelocity;
        IsGrounded = false;
        jumpedSinceGrounded = true;
    }

    private float JumpVelocity => Mathf.Sqrt(2f * gravity * jumpHeight);

    private void ApplyFriction(float dt, float friction)
    {
        Vector3 horizontal = new Vector3(velocity.x, 0f, velocity.z);
        float speed = horizontal.magnitude;
        if (speed < 0.01f) { velocity.x = velocity.z = 0f; return; }

        float control = Mathf.Max(speed, stopSpeed);
        float newSpeed = Mathf.Max(speed - control * friction * dt, 0f);
        horizontal *= newSpeed / speed;
        velocity.x = horizontal.x;
        velocity.z = horizontal.z;
    }

    private void Accelerate(Vector3 wishDir, float wishSpeed, float accel, float dt)
    {
        if (wishSpeed <= 0f) return;
        float currentSpeed = Vector3.Dot(velocity, wishDir);
        float addSpeed = wishSpeed - currentSpeed;
        if (addSpeed <= 0f) return;
        float accelSpeed = Mathf.Min(accel * wishSpeed * dt, addSpeed);
        velocity += wishDir * accelSpeed;
    }

    /// <summary>
    /// Quake air acceleration: the speed *added* along wishDir is capped at a tiny value,
    /// but because the cap is measured along wishDir only, turning while strafing
    /// keeps adding speed perpendicular to your current velocity (air strafing).
    /// </summary>
    private void AirAccelerate(Vector3 wishDir, float wishSpeed, float dt)
    {
        if (wishSpeed <= 0f) return;
        float cappedWish = Mathf.Min(wishSpeed, airWishSpeedCap);
        float currentSpeed = Vector3.Dot(velocity, wishDir);
        float addSpeed = cappedWish - currentSpeed;
        if (addSpeed <= 0f) return;
        float accelSpeed = Mathf.Min(airAcceleration * wishSpeed * dt, addSpeed);
        velocity += wishDir * accelSpeed;
    }

    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        // While grounded, contacts with the floor under us (slopes, stair noses, the edge of a
        // box we're standing on) must not touch our velocity. Clipping the ground-stick force
        // against them turned it into a sideways push that slid us down slopes and off edges.
        if (groundedMove)
        {
            float feetSphereY = transform.TransformPoint(controller.center).y - controller.height * 0.5f + controller.radius;
            if (IsWalkable(hit.normal) || hit.point.y <= feetSphereY) return;
        }

        // Clip velocity against what we hit (Quake's ClipVelocity) so we slide along walls,
        // ramps and ceilings while keeping the tangential momentum.
        float into = Vector3.Dot(velocity, hit.normal);
        if (into < 0f) velocity -= hit.normal * into;
    }

    private void OnLand(float impactSpeed)
    {
        landingOffset -= Mathf.Min(impactSpeed * landingDipScale, maxLandingDip);
    }

    // ---------------------------------------------------------------- wall run

    private void UpdateWallRun(float dt)
    {
        if (IsWallRunning)
        {
            bool keep = !IsGrounded
                        && moveInput.y > 0.1f
                        && FindWall(-wallNormal, out wallNormal)
                        && AlongWallSpeed() >= wallRunMinSpeed * 0.5f;
            if (!keep) StopWallRun();
            return;
        }

        if (IsGrounded || wallRunCooldownTimer > 0f || moveInput.y <= 0.1f) return;
        if (Physics.Raycast(transform.position, Vector3.down, controller.height * 0.5f + wallRunMinHeight,
                            wallRunMask, QueryTriggerInteraction.Ignore)) return; // too close to the floor

        Vector3 normal;
        if (!FindWall(transform.right, out normal) && !FindWall(-transform.right, out normal)) return;
        if (lastWallNormal != Vector3.zero && Vector3.Dot(normal, lastWallNormal) > 0.9f) return; // same wall again

        wallNormal = normal;
        if (AlongWallSpeed() < wallRunMinSpeed) return;
        StartWallRun();
    }

    private bool FindWall(Vector3 direction, out Vector3 normal)
    {
        normal = Vector3.zero;
        Vector3 origin = transform.TransformPoint(controller.center);
        if (!Physics.Raycast(origin, direction, out RaycastHit hit, controller.radius + wallCheckDistance,
                             wallRunMask, QueryTriggerInteraction.Ignore)) return false;
        if (Mathf.Abs(hit.normal.y) > 0.3f) return false;                      // must be near-vertical
        if (hit.collider.GetComponentInParent<EnemyHealth>() != null) return false; // don't run on enemies
        normal = hit.normal;
        return true;
    }

    private Vector3 WallForward()
    {
        Vector3 along = Vector3.Cross(wallNormal, Vector3.up);
        return Vector3.Dot(along, transform.forward) < 0f ? -along : along;
    }

    private float AlongWallSpeed() => Vector3.Dot(velocity, WallForward());

    private void StartWallRun()
    {
        IsWallRunning = true;
        wallRunTimer = 0f;
        velocity.y = Mathf.Clamp(velocity.y, wallRunStartLift, 4f); // catch the fall with a small lift
    }

    private void StopWallRun()
    {
        if (!IsWallRunning) return;
        IsWallRunning = false;
        lastWallNormal = wallNormal;
        wallRunCooldownTimer = wallRunCooldown;
    }

    private void WallRunMove(float dt)
    {
        wallRunTimer += dt;
        Vector3 forward = WallForward();

        if (jumpBufferTimer > 0f) // only a fresh press wall-jumps, not a held auto-hop
        {
            ConsumeJump();
            float along = Mathf.Max(Vector3.Dot(velocity, forward), 0f);
            velocity = forward * along + wallNormal * wallJumpOutForce;
            velocity.y = JumpVelocity * wallJumpUpScale;
            StopWallRun();
            jumpedSinceGrounded = true;
            return;
        }

        // Run along the wall, speeding up toward wallRunSpeed, with a small push into it.
        float speed = Vector3.Dot(velocity, forward);
        if (speed < wallRunSpeed) speed = Mathf.MoveTowards(speed, wallRunSpeed, wallRunAcceleration * dt);
        float vertical = velocity.y;
        velocity = forward * speed - wallNormal * 1f;

        // Gravity starts low and ramps to full over the max duration, so runs end in a fall.
        float t = Mathf.Clamp01(wallRunTimer / wallRunMaxDuration);
        velocity.y = vertical - Mathf.Lerp(wallRunGravity, gravity, t * t) * dt;
    }

    // ---------------------------------------------------------------- camera polish

    private void UpdateCameraEffects(float dt)
    {
        if (cameraHolder == null || playerCamera == null || dt <= 0f) return;

        // Roll: lean into strafes, lean away from the wall while wall running.
        float targetRoll = -moveInput.x * strafeTilt;
        if (IsWallRunning)
        {
            float wallSide = Vector3.Dot(wallNormal, transform.right); // < 0 means wall is on the right
            targetRoll = -Mathf.Sign(wallSide) * wallRunTilt;
        }
        currentRoll = Mathf.Lerp(currentRoll, targetRoll, 1f - Mathf.Exp(-tiltSmoothing * dt));

        // Head bob while moving on the ground.
        float speed = HorizontalSpeed;
        if (IsGrounded && !IsSliding && speed > 0.5f)
        {
            float speedFactor = Mathf.Clamp(speed / maxGroundSpeed, 0f, 1.5f);
            bobTimer += dt * bobFrequency * speedFactor;
            Vector3 target = new Vector3(Mathf.Cos(bobTimer) * bobAmplitude * 0.5f,
                                         Mathf.Sin(bobTimer * 2f) * bobAmplitude, 0f) * speedFactor;
            bobOffset = Vector3.Lerp(bobOffset, target, 1f - Mathf.Exp(-20f * dt));
        }
        else
        {
            bobOffset = Vector3.Lerp(bobOffset, Vector3.zero, 1f - Mathf.Exp(-10f * dt));
        }

        // Landing dip springs back to zero.
        landingOffset = Mathf.SmoothDamp(landingOffset, 0f, ref landingOffsetVelocity, 1f / landingRecovery);

        // FOV widens with speed and during wall runs.
        float speedT = Mathf.Clamp01((speed - maxGroundSpeed) / Mathf.Max(fullSpeedFov - maxGroundSpeed, 0.01f));
        float targetFov = baseFov + speedT * speedFovBoost + (IsWallRunning ? wallRunFovBoost : 0f);
        playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, targetFov, 1f - Mathf.Exp(-fovSmoothing * dt));

        cameraHolder.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        playerCamera.transform.localRotation = Quaternion.Euler(0f, 0f, currentRoll);
        playerCamera.transform.localPosition = bobOffset + Vector3.up * landingOffset;
    }

    private void OnGUI()
    {
        if (!showSpeedometer) return;
        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 18,
            fontStyle = FontStyle.Bold,
        };
        style.normal.textColor = IsWallRunning ? new Color(0.4f, 0.9f, 1f) : Color.white;
        string state = IsWallRunning ? "  WALL RUN" : IsSliding ? "  SLIDE" : IsCrouching ? "  CROUCH" : "";
        string label = $"{HorizontalSpeed:0.0} m/s" + state;
        GUI.Label(new Rect(0, Screen.height * 0.62f, Screen.width, 30), label, style);
    }
}
