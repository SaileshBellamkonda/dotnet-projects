// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The optional behaviours of a transcript sink, stated by its harness. Every flag defaults to the behaviour of a store that keeps everything it is given, in order, and the harness clears the flags that do not hold.
/// </summary>
public sealed class SessionTranscriptSinkContractCapabilities
{
	/// <summary>Gets whether the store keeps the entries of one transcript in the order they were appended.</summary>
	/// <value>
	/// <see langword="true"/> by default. A store that is written from several workers and read back unordered clears the flag; the scenarios then compare what was stored as a set and no longer check the order, except that they
	/// still require every entry exactly once.
	/// </value>
	public bool KeepsOrder { get; init; } = true;

	/// <summary>Gets whether the store may keep fewer entries than it was given.</summary>
	/// <value>
	/// <see langword="false"/> by default. A sink with a size limit sets the flag: a scenario then accepts a store that holds the first entries of what was appended (or, without <see cref="KeepsOrder"/>, a subset of it), and
	/// never an entry that was not appended. The scenarios append a few short entries, far below any sensible limit, so a sink that drops them without being bounded fails.
	/// </value>
	public bool IsBounded { get; init; }

	/// <summary>Gets whether the harness can make the store of a sink fail.</summary>
	/// <value><see langword="false"/> by default. When it is <see langword="true"/>, <see cref="ISessionTranscriptSinkContractHarness.CreateSinkWithFailingStoreAsync"/> returns a sink whose store always fails, and the scenario of the failure of the store runs.</value>
	public bool CanFailStore { get; init; }

	/// <summary>
	/// Gets a value indicating whether the sink takes a session of typed messages (<c>TranscriptKind.Rpc</c>) and keeps the correlation and the operation name of its entries.
	/// </summary>
	[Experimental("GBNP0003", Message = "Typed message transcripts are experimental: no protocol package writes them yet and the format may change in a minor release.")]
	public bool SupportsTypedMessages { get; init; } = true;
}
