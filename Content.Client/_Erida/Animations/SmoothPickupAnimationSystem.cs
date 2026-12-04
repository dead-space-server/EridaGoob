// SPDX-FileCopyrightText: 2026 OpenWendor
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client._BlackM.WalkBob;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Animations;
using Robust.Shared.Map;
using static Robust.Client.Animations.AnimationTrackProperty;

namespace Content.Client._Erida.Animations;

public sealed class SmoothPickupAnimationSystem : EntitySystem
{
    [Dependency] private readonly AnimationPlayerSystem _animations = default!;
    [Dependency] private readonly IEyeManager _eye = default!;
    [Dependency] private readonly TransformSystem _transform = default!;

    private const float Length = 0.16f;
    private const int Steps = 6;
    private const float ArcHeight = 0.18f;
    private const float EndScale = 0.55f;
    private const float SpinDegrees = 20f;

    public void Play(EntityUid clone, AnimationPlayerComponent player, SpriteComponent sprite,
        EntityCoordinates initial, Vector2 final, int seed)
    {
        var parent = initial.EntityId;
        var worldMatrix = _transform.GetWorldMatrix(parent);
        RaiseLocalEvent(new PickupReachEvent(
            Transform(parent).MapID,
            Vector2.Transform(initial.Position, worldMatrix),
            Vector2.Transform(final, worldMatrix)));

        var baseScale = sprite.Scale;
        var baseRotation = sprite.Rotation;
        var spin = seed % 2 == 0 ? SpinDegrees : -SpinDegrees;
        var stepTime = Length / Steps;
        // Screen up in the parent's local frame, so the arc stays upward on rotated grids and eyes.
        var up = (-(_eye.CurrentEye.Rotation + _transform.GetWorldRotation(parent))).RotateVec(Vector2.UnitY);

        var position = new AnimationTrackComponentProperty
        {
            ComponentType = typeof(TransformComponent),
            Property = nameof(TransformComponent.LocalPosition),
            InterpolationMode = AnimationInterpolationMode.Linear,
        };
        var scale = new AnimationTrackComponentProperty
        {
            ComponentType = typeof(SpriteComponent),
            Property = nameof(SpriteComponent.Scale),
            InterpolationMode = AnimationInterpolationMode.Linear,
        };
        var rotation = new AnimationTrackComponentProperty
        {
            ComponentType = typeof(SpriteComponent),
            Property = nameof(SpriteComponent.Rotation),
            InterpolationMode = AnimationInterpolationMode.Linear,
        };

        for (var i = 0; i <= Steps; i++)
        {
            var t = (float) i / Steps;
            var eased = 1f - (1f - t) * (1f - t);
            var arc = 4f * t * (1f - t) * ArcHeight;
            var keyTime = i == 0 ? 0f : stepTime;

            position.KeyFrames.Add(new KeyFrame(
                Vector2.Lerp(initial.Position, final, eased) + up * arc, keyTime));
            scale.KeyFrames.Add(new KeyFrame(baseScale * (1f + (EndScale - 1f) * eased), keyTime));
            rotation.KeyFrames.Add(new KeyFrame(baseRotation + Angle.FromDegrees(spin * eased), keyTime));
        }

        _animations.Play(new Entity<AnimationPlayerComponent>(clone, player), new Animation
        {
            Length = TimeSpan.FromSeconds(Length),
            AnimationTracks = { position, scale, rotation },
        }, "fancy_pickup_anim");
    }
}
