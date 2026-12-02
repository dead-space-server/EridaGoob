// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._Erida.Allergies;

/// <summary>
/// A group of reagents a character can be allergic to, picked in the character records.
/// </summary>
[Prototype]
public sealed partial class AllergenPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>
    /// Reagents that cause the reaction when they are in the bloodstream.
    /// </summary>
    [DataField]
    public List<ProtoId<ReagentPrototype>> Reagents = [];

    /// <summary>
    /// Reagent parents, possibly abstract, whose every child causes the reaction.
    /// </summary>
    [DataField(customTypeSerializer: typeof(AbstractPrototypeIdArraySerializer<ReagentPrototype>))]
    public string[] ReagentParents = [];
}
