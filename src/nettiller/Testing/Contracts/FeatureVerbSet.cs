// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Logging;

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The verbs a package supplies on one seam, as the feature-verb scenarios call them.
/// </summary>
/// <remarks>
/// <para>
/// A verb is called through a delegate that takes the root builder and the key of an item, so the delegate opens the scope builder of the seam when the verb lives on one, for example
/// <c>(builder, key) =&gt; builder.ConfigureGovernance(scope =&gt; scope.AddContosoPolicy(key))</c>. The key is the key the verb records in the catalog; a verb whose own signature has no key (it adds one fixed item) is wrapped by a
/// delegate that ignores the argument and is listed with the key it records. A verb the package does not supply on the seam is left <see langword="null"/>, and the scenarios that need it are not applied to the seam.
/// </para>
/// <para>
/// <c>Use</c> belongs to an exclusive seam (one active item, or one for each credential domain); <c>Add</c> and <c>Remove</c> belong to a seam whose items are keyed, multiple or ordered; <c>Update</c> changes an item
/// that is in force. The scenarios check that the seam has the kind its verbs imply, with <see cref="FeatureCatalog.KindOf"/> after the verbs ran, so a harness cannot list <c>Use</c> on a collection; a seam of a package, which is not a well-known one, has no kind.
/// </para>
/// <para>
/// The catalog shows what a verb recorded, not what it registered. A set may therefore supply <see cref="Owns"/>, a probe of the service collection: with it, the scenarios also check that a selection drops the
/// registrations of the previous selection and that the new selection owns some. Without it, only the catalog is checked.
/// </para>
/// <para>
/// A set that lists <see cref="AddOverload"/> has the second route of its <c>Add</c> checked, and a set that names its <see cref="Owner"/> has the owner of every record and finding checked, by the scenarios of
/// <see cref="FeatureVerbContractScenarios.ContainerSeams"/>. Both are optional: a set that leaves them out is not asked for them.
/// </para>
/// <para>
/// Besides the verbs, a set can tell the scenarios of <see cref="FeatureVerbContractScenarios.PackageSeams"/> about one more thing: <see cref="LogBlock"/> (with <see cref="LogEventIds"/>) when the package reserves a block of log-event
/// ids. It is optional, and a set that leaves it out is not asked for it.
/// </para>
/// </remarks>
public sealed record FeatureVerbSet
{
	/// <summary>Gets the id of the seam the verbs work on, see <see cref="FeatureSeams"/>.</summary>
	/// <value>A seam id; the scenarios look up its kind.</value>
	public required string Seam { get; init; }

	/// <summary>Gets whether the verbs record a feature of the credential domain of the builder or of the whole container.</summary>
	/// <value>The scope every record of the verbs carries.</value>
	public required FeatureScope Scope { get; init; }

	/// <summary>Gets the keys of two different items the verbs accept.</summary>
	/// <value>At least two keys that differ ignoring case; the scenarios use the first alone, or both when they need a second item.</value>
	public required IReadOnlyList<string> Keys { get; init; }

	/// <summary>Gets the verb that selects the item of an exclusive seam, replacing the previous selection.</summary>
	/// <value>The call, or <see langword="null"/> when the package supplies no such verb on the seam.</value>
	public Action<INetTillerBuilder, string>? Use { get; init; }

	/// <summary>Gets the verb that registers one more item.</summary>
	/// <value>The call, or <see langword="null"/> when the package supplies no such verb on the seam.</value>
	public Action<INetTillerBuilder, string>? Add { get; init; }

	/// <summary>Gets the verb that removes an item.</summary>
	/// <value>The call, or <see langword="null"/> when the package supplies no such verb on the seam.</value>
	public Action<INetTillerBuilder, string>? Remove { get; init; }

	/// <summary>Gets the verb that changes an item that is in force.</summary>
	/// <value>The call, or <see langword="null"/> when the package supplies no such verb on the seam.</value>
	public Action<INetTillerBuilder, string>? Update { get; init; }

	/// <summary>Gets the verb that registers the same item as <see cref="Add"/> through its other overload.</summary>
	/// <value>
	/// The call, for example the overload that takes an instance when <see cref="Add"/> takes the type, or <see langword="null"/> when the package supplies one route only. The scenarios call one route after the other and expect
	/// that the second changes nothing, because an item is identified by its key and not by the route that added it.
	/// </value>
	public Action<INetTillerBuilder, string>? AddOverload { get; init; }

	/// <summary>Gets the owner that every record and every finding of the verbs about the items of this set carries.</summary>
	/// <value>
	/// The name of the assembly of the package that makes the registration (its simple name, the owner the verbs record), written test-side (the scenarios use no reflection, so they cannot derive it), or <see langword="null"/>
	/// when the harness does not state it, in which case the owner is not checked.
	/// </value>
	public string? Owner { get; init; }

	/// <summary>Gets the probe that tells whether a service collection still holds what an item owns.</summary>
	/// <value>
	/// The call, which takes the service collection, the key of the item and the service key of the credential domain (<see langword="null"/> for the default domain; a seam of the whole container ignores it), and returns
	/// <see langword="true"/> while the collection holds at least one service registration that belongs to that item; or <see langword="null"/> when the package does not expose what its items own, in which case the scenarios
	/// check the catalog only. The scenarios of the container seams also ask it about a collection of one registration, to count the registrations of an item and to tell where they are in the collection, so it answers for each
	/// registration on its own.
	/// </value>
	public Func<IServiceCollection, string, string?, bool>? Owns { get; init; }

	/// <summary>Gets the call that opens the scope builder of the seam with a callback that does nothing.</summary>
	/// <value>
	/// The call, for example <c>builder =&gt; builder.ConfigureGovernance(static _ =&gt; { })</c>, or <see langword="null"/> when the seam has no scope builder of its own (a verb of the root builder). The scenarios of
	/// <see cref="FeatureVerbContractScenarios.ScopeOpeners"/> run it after one verb of the set has recorded an item, and expect that it changes nothing.
	/// </value>
	public Action<INetTillerBuilder>? Configure { get; init; }

	/// <summary>Gets the block of log-event ids that the package reserves.</summary>
	/// <value>The block the package checks with <c>LogEventBlocks.Check</c>, or <see langword="null"/> when the package reserves none. A set that lists a block names its <see cref="Owner"/>.</value>
	public LogEventRange? LogBlock { get; init; }

	/// <summary>Gets the event ids of the log methods of the package.</summary>
	/// <value>The ids, written test-side (the scenarios use no reflection), or <see langword="null"/> when the harness does not list them; every id lies inside <see cref="LogBlock"/>.</value>
	public IReadOnlyList<int>? LogEventIds { get; init; }
}
