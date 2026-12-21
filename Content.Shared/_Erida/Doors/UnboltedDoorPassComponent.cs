// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Shared._Erida.Doors;

/// <summary>
/// Allows an entity to pass through closed airlocks unless they are bolted or welded.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class UnboltedDoorPassComponent : Component;
