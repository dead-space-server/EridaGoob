// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared._Erida.Holiday;

/// <summary>
/// Raised on the newly spawned parcel after an entity is wrapped on the server.
/// </summary>
[ByRefEvent]
public readonly record struct ParcelWrappedEvent(
    EntityUid User,
    EntityUid Wrapper,
    EntityUid Target);

/// <summary>
/// Raised on a wrapped parcel on the server right before it is deleted after being unwrapped or destroyed.
/// </summary>
[ByRefEvent]
public readonly record struct ParcelUnwrappedEvent(
    EntityUid? User,
    EntityUid? Contents);
