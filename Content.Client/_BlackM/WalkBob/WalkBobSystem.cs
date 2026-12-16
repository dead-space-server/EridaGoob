using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Goobstation.Shared.Sprinting;
using Content.Shared._BlackM.WalkBob;
using Content.Shared._Erida.CCVar;
using Content.Shared.Damage.Components;
using Content.Shared.Buckle.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Standing;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Maths;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.WalkBob;

public sealed partial class WalkBobSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IEyeManager _eye = default!;
    [Dependency] private readonly SpriteSystem _sprite = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly StandingStateSystem _standing = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;

    private const float KickCooldown = 0.05f;
    private const float FallbackSprintThreshold = 3.5f;
    private const float SpringStep = 1f / 120f;
    // Entities further than this from the camera are not animated (they are off-screen).
    private const float CullDistance = 24f;
    // Settled entities (only breathing) are updated at this rate instead of every frame.
    private const float IdleStep = 1f / 30f;
    private const float ReachSearchRange = 0.5f;

    private EntityQuery<PhysicsComponent> _physicsQuery;
    private EntityQuery<SprinterComponent> _sprinterQuery;
    private EntityQuery<StaminaComponent> _staminaQuery;
    private EntityQuery<MovementSpeedModifierComponent> _speedQuery;
    private EntityQuery<PullableComponent> _pullableQuery;
    private EntityQuery<BuckleComponent> _buckleQuery;
    private EntityQuery<MobStateComponent> _mobStateQuery;
    private EntityQuery<SpriteComponent> _spriteQuery;
    private EntityQuery<WalkBobStateComponent> _stateQuery;

    private readonly HashSet<Entity<WalkBobComponent>> _inRange = [];
    private bool _enabled;

    public override void Initialize()
    {
        base.Initialize();

        _physicsQuery = GetEntityQuery<PhysicsComponent>();
        _sprinterQuery = GetEntityQuery<SprinterComponent>();
        _staminaQuery = GetEntityQuery<StaminaComponent>();
        _speedQuery = GetEntityQuery<MovementSpeedModifierComponent>();
        _pullableQuery = GetEntityQuery<PullableComponent>();
        _buckleQuery = GetEntityQuery<BuckleComponent>();
        _mobStateQuery = GetEntityQuery<MobStateComponent>();
        _spriteQuery = GetEntityQuery<SpriteComponent>();
        _stateQuery = GetEntityQuery<WalkBobStateComponent>();

        Subs.CVar(_cfg, ECCVars.SmoothAnimations, OnSmoothAnimationsChanged, true);
    }

    private void OnSmoothAnimationsChanged(bool enabled)
    {
        _enabled = enabled;
        if (enabled)
            return;

        var query = EntityQueryEnumerator<WalkBobStateComponent, WalkBobComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var state, out var bob, out var sprite))
            Apply(uid, sprite, bob, state, Vector2.One, Vector2.Zero, Angle.Zero);
    }

    [SubscribeLocalEvent]
    private void OnStartup(Entity<WalkBobComponent> ent, ref ComponentStartup args)
    {
        EnsureComp<WalkBobStateComponent>(ent);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<WalkBobComponent> ent, ref ComponentShutdown args)
    {
        if (!_stateQuery.TryComp(ent, out var state))
            return;

        if (_spriteQuery.TryComp(ent, out var sprite))
            Apply(ent, sprite, ent.Comp, state, Vector2.One, Vector2.Zero, Angle.Zero);

        RemCompDeferred<WalkBobStateComponent>(ent);
    }

    [SubscribeLocalEvent]
    private void OnPickupReach(PickupReachEvent ev)
    {
        if (!_enabled)
            return;

        EntityUid? best = null;
        var bestDist = ReachSearchRange;

        _inRange.Clear();
        _lookup.GetEntitiesInRange(ev.MapId, ev.To, ReachSearchRange, _inRange, LookupFlags.Dynamic | LookupFlags.Approximate);
        foreach (var (uid, _) in _inRange)
        {
            var dist = (_transform.GetWorldPosition(uid) - ev.To).Length();
            if (dist >= bestDist)
                continue;

            best = uid;
            bestDist = dist;
        }

        if (best is { } user)
            Reach(user, ev.To, ev.From);
    }

    public void Reach(EntityUid user, Vector2 userWorldPos, Vector2 targetWorldPos)
    {
        if (!_enabled)
            return;

        if (!TryGetBob(user, out var bob, out var state) || !CanAnimate(user))
            return;

        var dir = WorldToScreen(new MapCoordinates(userWorldPos, Transform(user).MapID), targetWorldPos - userWorldPos);
        state.ReachDirection = dir.LengthSquared() > 0.0225f ? Vector2.Normalize(dir) : Vector2.Zero;
        state.ReachTimeLeft = bob.ReachDuration;
    }

    public void Throw(EntityUid user, Vector2 worldDir)
    {
        if (!_enabled)
            return;

        if (!TryGetBob(user, out var bob, out var state) || !CanAnimate(user))
            return;

        var dir = WorldToScreen(_transform.GetMapCoordinates(user), worldDir);
        if (dir.LengthSquared() < 0.0001f)
            return;

        state.ThrowDirection = Vector2.Normalize(dir);
        state.ThrowTimeLeft = bob.ThrowDuration;
    }

    #region Recoil

    [SubscribeLocalEvent]
    private void OnGunShot(Entity<GunComponent> ent, ref GunShotEvent args)
    {
        var gun = ent.Comp;
        if (!_enabled || !_timing.IsFirstTimePredicted)
            return;

        var user = args.User;
        if (!HasComp<WalkBobComponent>(user))
            return;

        var dir = Vector2.Zero;
        if (gun.ShootCoordinates is { } coords && coords.IsValid(EntityManager))
            dir = _transform.ToMapCoordinates(coords).Position - _transform.GetMapCoordinates(user).Position;

        if (dir.LengthSquared() < 0.0001f)
            dir = FacingVector(user);

        Kick(user, Vector2.Normalize(dir), GunStrength(gun));
    }

    [SubscribeNetworkEvent]
    private void OnMuzzleFlash(MuzzleFlashEvent ev)
    {
        if (!_enabled)
            return;

        var gun = GetEntity(ev.Uid);
        if (!Exists(gun))
            return;

        var user = Transform(gun).ParentUid;
        if (!HasComp<WalkBobComponent>(user))
            return;

        var strength = TryComp<GunComponent>(gun, out var gunComp) ? GunStrength(gunComp) : 1f;
        Kick(user, FacingVector(user), strength);
    }

    private static float GunStrength(GunComponent gun)
    {
        var recoil = Math.Clamp(gun.CameraRecoilScalarModified, 0.5f, 1.5f);
        var rate = gun.FireRateModified > 0.01f ? gun.FireRateModified : gun.FireRate;
        var rateFactor = rate > 0.01f ? Math.Clamp(MathF.Sqrt(4f / rate), 0.6f, 1.2f) : 1f;
        return recoil * rateFactor;
    }

    private void Kick(EntityUid user, Vector2 worldDir, float strength)
    {
        if (!_enabled)
            return;

        if (!TryGetBob(user, out var bob, out var state) || !CanAnimate(user))
            return;

        if (_timing.CurTime < state.NextKickTime)
            return;
        state.NextKickTime = _timing.CurTime + TimeSpan.FromSeconds(KickCooldown);

        var dir = WorldToScreen(_transform.GetMapCoordinates(user), worldDir);
        if (dir.LengthSquared() < 0.0001f)
            return;
        dir = Vector2.Normalize(dir);

        var boost = MathF.Tau * bob.RecoilReturn * MathF.E;
        state.RecoilVelocity -= dir * bob.RecoilKick * strength * boost;
        state.RecoilRotationVelocity += dir.X * bob.RecoilTilt * strength * boost;
    }

    #endregion

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (!_enabled)
            return;

        var dt = Math.Clamp(frameTime, 0.0001f, 0.1f);

        var eye = _eye.CurrentEye;
        if (eye.Position.MapId == MapId.Nullspace)
            return;

        var cull = CullDistance * MathF.Max(1f, MathF.Max(eye.Zoom.X, eye.Zoom.Y));

        _inRange.Clear();
        _lookup.GetEntitiesInRange(eye.Position, cull, _inRange, LookupFlags.Dynamic | LookupFlags.Approximate);
        foreach (var (uid, bob) in _inRange)
        {
            if (!_spriteQuery.TryComp(uid, out var sprite) || !_stateQuery.TryComp(uid, out var state))
                continue;

            var step = dt;
            if (IsSettled(uid, bob, state))
            {
                state.IdleAccumulator += dt;
                if (state.IdleAccumulator < IdleStep)
                    continue;

                step = MathF.Min(state.IdleAccumulator, 0.1f);
            }

            state.IdleAccumulator = 0f;
            UpdateBob(uid, bob, state, sprite, Transform(uid), step);
        }
    }

    /// <summary>
    /// True when only breathing is left to animate, so the entity can be updated less often.
    /// </summary>
    private bool IsSettled(EntityUid uid, WalkBobComponent bob, WalkBobStateComponent state)
    {
        if (state.WasMoving
            || state.MoveWeight > 0.02f
            || state.ReachTimeLeft > 0f
            || state.ThrowTimeLeft > 0f
            || state.RecoilOffset != Vector2.Zero
            || state.RecoilVelocity != Vector2.Zero
            || state.RecoilRotation != 0f
            || state.RecoilRotationVelocity != 0f
            || MathF.Abs(state.Squash) > 1e-4f
            || MathF.Abs(state.SquashVelocity) > 1e-3f
            || MathF.Abs(state.ActiveWeight - MathF.Round(state.ActiveWeight)) > 0.01f)
        {
            return false;
        }

        return !_physicsQuery.TryComp(uid, out var physics)
               || physics.LinearVelocity.LengthSquared() <= bob.MinSpeedThreshold * bob.MinSpeedThreshold;
    }

    private void UpdateBob(EntityUid uid, WalkBobComponent bob, WalkBobStateComponent state, SpriteComponent sprite, TransformComponent xform, float dt)
    {
        var alive = CanAnimate(uid);
        var k = 1f - MathF.Exp(-bob.Smoothing * dt);
        var mapCoords = _transform.GetMapCoordinates(uid, xform);

        var velocity = Vector2.Zero;
        var sprinting = false;
        if (alive && IsSelfMoving(uid) && _physicsQuery.TryComp(uid, out var physics))
        {
            var parentRot = xform.ParentUid.IsValid() ? _transform.GetWorldRotation(xform.ParentUid) : Angle.Zero;
            velocity = WorldToScreen(mapCoords, parentRot.RotateVec(physics.LinearVelocity));
            sprinting = _sprinterQuery.TryComp(uid, out var sprinter) && sprinter.IsSprinting;
        }

        var speed = velocity.Length();
        if (speed > bob.MaxAnimatedSpeed)
        {
            velocity = Vector2.Zero;
            speed = 0f;
        }

        var moving = alive && speed > bob.MinSpeedThreshold;
        var gait = moving ? GetGait(uid, bob, speed, sprinting) : 0f;

        state.ActiveWeight = Lerp(state.ActiveWeight, alive ? 1f : 0f, k);
        state.MoveWeight = Lerp(state.MoveWeight, moving ? 1f : 0f, k);
        state.RunWeight = Lerp(state.RunWeight, gait, k);

        if (moving)
            state.Phase = (state.Phase + speed * dt * bob.PhasePerMeter * Lerp(1f, bob.RunStrideMult, state.RunWeight)) % MathF.Tau;
        else if (state.MoveWeight < 0.02f)
            state.Phase = 0f;

        var kick = 0f;
        if (moving != state.WasMoving)
            kick = bob.SquashStartStop * (moving ? 1f : 0.5f + 0.5f * state.RunWeight);
        state.WasMoving = moving;

        // Soft start/stop settle.
        state.SquashVelocity += kick * MathF.Tau * bob.SquashFrequency;
        Spring(ref state.Squash, ref state.SquashVelocity, 0f, bob.SquashFrequency, bob.SquashDamping, dt);

        // Smooth per-step wave, peak at footfall.
        var stepWave = 0.5f - 0.5f * MathF.Cos(2f * state.Phase);
        var stepSquash = Lerp(bob.SquashWalk, bob.SquashRun, state.RunWeight) * state.MoveWeight * (stepWave - 0.3f);
        var totalSquash = Math.Clamp(state.Squash + stepSquash, -bob.SquashMax * 0.5f, bob.SquashMax);

        if (gait > 0.5f)
            state.Exertion = MathF.Min(1f, state.Exertion + dt * (gait - 0.4f) / 0.6f / MathF.Max(bob.ExertionBuildTime, 0.01f));
        else
            state.Exertion = MathF.Max(0f, state.Exertion - dt / MathF.Max(bob.ExertionRecoverTime, 0.01f));

        var exertion = state.Exertion;
        if (_staminaQuery.TryComp(uid, out var stamina) && stamina.CritThreshold > 0f)
            exertion = MathF.Max(exertion, Math.Clamp(stamina.StaminaDamage / stamina.CritThreshold * bob.StaminaExertion, 0f, 1f));

        if (!state.BreathSeeded)
        {
            state.BreathPhase = uid.Id * 0.7f % MathF.Tau;
            state.BreathSeeded = true;
        }

        state.BreathPhase = (state.BreathPhase + Lerp(bob.BreathRate, bob.BreathRateExerted, exertion) * dt) % MathF.Tau;

        var omega = MathF.Tau * bob.RecoilReturn;
        CriticalSpring(ref state.RecoilOffset.X, ref state.RecoilVelocity.X, omega, dt);
        CriticalSpring(ref state.RecoilOffset.Y, ref state.RecoilVelocity.Y, omega, dt);
        CriticalSpring(ref state.RecoilRotation, ref state.RecoilRotationVelocity, omega, dt);

        if (state.RecoilOffset.LengthSquared() > bob.RecoilMax * bob.RecoilMax)
            state.RecoilOffset = Vector2.Normalize(state.RecoilOffset) * bob.RecoilMax;

        var reach = 0f;
        if (state.ReachTimeLeft > 0f)
        {
            state.ReachTimeLeft = MathF.Max(0f, state.ReachTimeLeft - dt);
            var u = 1f - state.ReachTimeLeft / MathF.Max(bob.ReachDuration, 0.01f);
            reach = MathF.Sin(MathF.PI * MathF.Pow(u, 0.6f)) * state.ActiveWeight;
        }

        var swing = 0f;
        if (state.ThrowTimeLeft > 0f)
        {
            state.ThrowTimeLeft = MathF.Max(0f, state.ThrowTimeLeft - dt);
            var u = 1f - state.ThrowTimeLeft / MathF.Max(bob.ThrowDuration, 0.01f);
            swing = MathF.Sin(MathF.PI * MathF.Pow(u, 0.35f)) * state.ActiveWeight;
        }

        var w = state.MoveWeight;
        var squash = totalSquash * state.ActiveWeight;

        var bp = state.BreathPhase;
        var breath = 0.5f - 0.5f * MathF.Cos(bp + 0.35f * MathF.Sin(bp));
        var breathAmp = Lerp(bob.BreathAmplitude, bob.BreathAmplitudeExerted, exertion)
                        * Lerp(1f, bob.BreathWhileMoving, w) * state.ActiveWeight;

        var scaleY = (1f + breath * breathAmp) * (1f - squash) * (1f - bob.ReachDip * reach);
        var scaleX = (1f + breath * breathAmp * 0.25f) * (1f + squash * 0.6f);

        var rotDeg = state.RecoilRotation
                     - state.ReachDirection.X * bob.ReachAngle * reach
                     - state.ThrowDirection.X * bob.ThrowAngle * swing;
        rotDeg = Math.Clamp(rotDeg, -bob.MaxRotation, bob.MaxRotation);

        var theta = rotDeg * MathF.PI / 180f;
        var foot = bob.FootOffset * scaleY;

        var offset = state.RecoilOffset
                     + state.ReachDirection * bob.ReachShift * reach
                     + state.ThrowDirection * bob.ThrowShift * swing
                     + new Vector2(
                         -foot * MathF.Sin(theta),
                         -bob.FootOffset + foot * MathF.Cos(theta));

        Apply(uid, sprite, bob, state, new Vector2(scaleX, scaleY), offset, new Angle(theta));
    }

    // 0 walk, 0.6 run, 1 sprint
    private float GetGait(EntityUid uid, WalkBobComponent bob, float speed, bool sprinting)
    {
        if (sprinting)
            return 1f;

        var walk = 2.5f;
        var run = FallbackSprintThreshold + 1f;
        if (_speedQuery.TryComp(uid, out var mod))
        {
            walk = mod.CurrentWalkSpeed;
            run = mod.CurrentSprintSpeed;
        }

        if (bob.SprintSpeedThreshold is { } threshold)
            run = threshold;

        if (run <= walk * 1.05f)
            return Math.Clamp(speed / MathF.Max(run, 0.1f), 0f, 1f) * 0.6f;

        var gait = Math.Clamp((speed - walk) / (run - walk), 0f, 1f) * 0.6f;
        if (speed > run * 1.1f)
            gait = MathF.Max(gait, 0.6f + 0.4f * Math.Clamp((speed - run) / MathF.Max(run * 0.35f, 0.1f), 0f, 1f));

        return gait;
    }

    private bool IsSelfMoving(EntityUid uid)
    {
        if (_pullableQuery.TryComp(uid, out var pullable) && pullable.BeingPulled)
            return false;

        if (_buckleQuery.TryComp(uid, out var buckle) && buckle.Buckled)
            return false;

        return true;
    }

    private bool TryGetBob(EntityUid uid,
        [NotNullWhen(true)] out WalkBobComponent? bob,
        [NotNullWhen(true)] out WalkBobStateComponent? state)
    {
        state = null;
        return TryComp(uid, out bob) && _stateQuery.TryComp(uid, out state);
    }

    private bool CanAnimate(EntityUid uid)
    {
        if (_mobStateQuery.TryComp(uid, out var mobState) && mobState.CurrentState != MobState.Alive)
            return false;

        return !_standing.IsDown(uid);
    }

    private void Apply(EntityUid uid, SpriteComponent sprite, WalkBobComponent bob, WalkBobStateComponent state,
        Vector2 scale, Vector2 offset, Angle rotation)
    {
        int? layer = null;
        if (bob.TargetLayerKey != null && sprite.LayerMapTryGet(bob.TargetLayerKey, out var index))
            layer = index;

        var onLayer = layer != null;
        if (onLayer != state.AppliedOnLayer)
        {
            state.AppliedScale = Vector2.One;
            state.AppliedOffset = Vector2.Zero;
            state.AppliedRotation = Angle.Zero;
            state.WrittenScale = Vector2.One;
            state.WrittenOffset = Vector2.Zero;
            state.WrittenRotation = Angle.Zero;
            state.AppliedOnLayer = onLayer;
        }

        if (ApproxEq(scale, state.AppliedScale)
            && ApproxEq(offset, state.AppliedOffset)
            && MathF.Abs((float) (rotation - state.AppliedRotation).Theta) < 0.0001f)
        {
            return;
        }

        Vector2 curScale;
        Vector2 curOffset;
        Angle curRotation;

        if (layer is { } l)
        {
            var layerData = (SpriteComponent.Layer) sprite[l];
            curScale = layerData.Scale;
            curOffset = layerData.Offset;
            curRotation = layerData.Rotation;
        }
        else
        {
            curScale = sprite.Scale;
            curOffset = sprite.Offset;
            curRotation = sprite.Rotation;
        }

        var baseScale = ApproxEq(curScale, state.WrittenScale)
            ? new Vector2(SafeDiv(curScale.X, state.AppliedScale.X), SafeDiv(curScale.Y, state.AppliedScale.Y))
            : curScale;
        var baseOffset = ApproxEq(curOffset, state.WrittenOffset) ? curOffset - state.AppliedOffset : curOffset;
        var baseRotation = MathF.Abs((float) (curRotation - state.WrittenRotation).Theta) < 0.0001f
            ? curRotation - state.AppliedRotation
            : curRotation;

        var newScale = baseScale * scale;
        var newOffset = baseOffset + offset;
        var newRotation = baseRotation + rotation;

        if (layer is { } li)
        {
            _sprite.LayerSetScale((uid, sprite), li, newScale);
            _sprite.LayerSetOffset((uid, sprite), li, newOffset);
            _sprite.LayerSetRotation((uid, sprite), li, newRotation);
        }
        else
        {
            _sprite.SetScale((uid, sprite), newScale);
            _sprite.SetOffset((uid, sprite), newOffset);
            _sprite.SetRotation((uid, sprite), newRotation);
        }

        state.AppliedScale = scale;
        state.AppliedOffset = offset;
        state.AppliedRotation = rotation;
        state.WrittenScale = newScale;
        state.WrittenOffset = newOffset;
        state.WrittenRotation = newRotation;
    }

    #region Helpers

    private static void Spring(ref float x, ref float v, float target, float frequency, float damping, float dt)
    {
        var w = MathF.Tau * frequency;
        var steps = Math.Max(1, (int) MathF.Ceiling(dt / SpringStep));
        var h = dt / steps;

        for (var i = 0; i < steps; i++)
        {
            var acc = -w * w * (x - target) - 2f * damping * w * v;
            v += acc * h;
            x += v * h;
        }
    }

    private static void CriticalSpring(ref float x, ref float v, float omega, float dt)
    {
        var steps = Math.Max(1, (int) MathF.Ceiling(dt / SpringStep));
        var h = dt / steps;

        for (var i = 0; i < steps; i++)
        {
            var acc = -omega * omega * x - 2f * omega * v;
            v += acc * h;
            x += v * h;
        }

        if (MathF.Abs(x) < 1e-5f && MathF.Abs(v) < 1e-4f)
        {
            x = 0f;
            v = 0f;
        }
    }

    private Vector2 WorldToScreen(MapCoordinates origin, Vector2 worldVec)
    {
        var length = worldVec.Length();
        if (length < 1e-5f)
            return Vector2.Zero;

        if (origin.MapId != _eye.CurrentEye.Position.MapId)
            return (-_eye.CurrentEye.Rotation).RotateVec(worldVec);

        var a = _eye.MapToScreen(origin).Position;
        var b = _eye.MapToScreen(new MapCoordinates(origin.Position + worldVec / length, origin.MapId)).Position;
        var screen = new Vector2(b.X - a.X, a.Y - b.Y);

        return screen.LengthSquared() < 1e-6f ? Vector2.Zero : Vector2.Normalize(screen) * length;
    }

    private Vector2 FacingVector(EntityUid uid)
    {
        return _transform.GetWorldRotation(uid).GetDir().ToVec();
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    private static float SafeDiv(float value, float divisor)
        => MathF.Abs(divisor) > 1e-4f ? value / divisor : value;

    private static bool ApproxEq(Vector2 a, Vector2 b)
        => Vector2.DistanceSquared(a, b) < 1e-8f;

    #endregion
}
