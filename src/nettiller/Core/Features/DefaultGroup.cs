// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// One default group: the registrations that the first <c>AddNetTiller</c> of a service collection applies, and that <c>RemoveDefaults</c> takes out again when the group can be removed that way. The groups are those of NetTiller.Core
/// (<see cref="DefaultGroups.Core"/>).
/// </summary>
/// <param name="Name">The name of the group; it is unique among the groups of a collection, and it is what the collection remembers to apply a group once. A different group with a name that is taken is refused.</param>
/// <param name="Scope">Whether the group belongs to the whole container, which is applied once for a collection, or to a credential domain, which is applied once for each service key (the default domain being one of them).</param>
/// <param name="Apply">Applies the group through the builder it is given: a builder without a name for a group of the container, and the builder of the credential domain for a group of a domain. It writes what the group consists of, using the verbs of the builder or
/// <c>TryAdd</c> registrations, so that a service the host registered before <c>AddNetTiller</c> keeps outranking it.</param>
/// <param name="Remove">Removes the group through the builder that asked for it, or <see langword="null"/> when <c>RemoveDefaults</c> must leave the group alone: an exclusive default has no remove verb (another one is selected instead), a
/// security group goes only with its own verb, and the built-in redaction group of NetTiller.Core cannot be removed at all. The remover is called each time <c>RemoveDefaults</c> runs for a group that was applied, so it must report an absent target the way a remove verb does.</param>
/// <remarks>
/// <para>
/// A group is what a feature adds on its own, that a host can do without. It is a record of delegates, not a service: nothing resolves it, and the container never sees it. What it registers is the registrations of the feature, and the group has no say in
/// how the host customizes afterwards: the verbs of the host run after the group was applied, in the order they are called.
/// </para>
/// <para>
/// A group has no owner of its own. The owner of what the group puts in force is the owner that the verbs it calls record, so the catalog lists the items of a group of NetTiller.Core under NetTiller.Core.
/// Two groups are equal when their names, scopes and delegates are the same, so a group that is kept in a static field or property can be contributed again without effect. A group that is made anew on every call, with a lambda that captures
/// state, has new delegates each time and is a different group, so a second contribution of it under the same name is refused.
/// </para>
/// </remarks>
internal sealed record DefaultGroup(string Name, FeatureScope Scope, Action<INetTillerBuilder> Apply, Action<INetTillerBuilder>? Remove = null);
