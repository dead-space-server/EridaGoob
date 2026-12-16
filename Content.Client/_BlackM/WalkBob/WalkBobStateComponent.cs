using System.Numerics;
using Robust.Shared.Maths;

namespace Content.Client._BlackM.WalkBob;

/// <summary>
/// Runtime animation state of <see cref="Content.Shared._BlackM.WalkBob.WalkBobComponent"/>, kept off the server.
/// </summary>
[RegisterComponent]
public sealed partial class WalkBobStateComponent : Component
{
    public float Phase;
    public float Squash;
    public float SquashVelocity;
    public bool WasMoving;
    public float BreathPhase;
    public float Exertion;
    public bool BreathSeeded;
    public float IdleAccumulator;

    public float ActiveWeight = 1f;
    public float MoveWeight;
    public float RunWeight;

    public Vector2 RecoilOffset;
    public Vector2 RecoilVelocity;
    public float RecoilRotation;
    public float RecoilRotationVelocity;
    public TimeSpan NextKickTime;

    public float ReachTimeLeft;
    public float ThrowTimeLeft;
    public Vector2 ThrowDirection;
    public Vector2 ReachDirection;

    public Vector2 AppliedScale = Vector2.One;
    public Vector2 AppliedOffset;
    public Angle AppliedRotation = Angle.Zero;
    public bool AppliedOnLayer;

    public Vector2 WrittenScale = Vector2.One;
    public Vector2 WrittenOffset;
    public Angle WrittenRotation = Angle.Zero;
}
