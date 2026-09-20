// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The optional behaviours of a template source, stated by its harness. Every flag defaults to the behaviour of a source whose content is fixed when it is made.
/// </summary>
public sealed class TemplateSourceContractCapabilities
{
	/// <summary>Gets whether the harness can make a source of the same implementation that holds nothing.</summary>
	/// <value>
	/// <see langword="false"/> by default. A source over the resources of one assembly always holds them and cannot be empty. When it is <see langword="true"/>,
	/// <see cref="ITemplateSourceContractHarness.CreateEmptySourceAsync"/> returns a source that lists no name, and the scenario of the empty source runs.
	/// </value>
	public bool CanBeEmpty { get; init; }
}
