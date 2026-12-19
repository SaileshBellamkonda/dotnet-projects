// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// A way to read the state of a device: from its command line, from a model-driven protocol, from a parser chain.
/// </summary>
/// <remarks>
/// <para>
/// The interface is the name of the contract and nothing more yet: a source has a <see cref="Name"/> by which a platform's preference list refers to it. The members that read state (facts, interfaces, neighbors)
/// and the records they return belong to the state layer that builds on this seam. A plugin registers its sources with <see cref="NetTillerStateBuilderExtensions.AddStateSource{TSource}"/>, and the order in which a platform
/// tries them is data, set with <see cref="NetTillerStateBuilderExtensions.UpdateStateSourceOrder"/>, so a host reorders sources without touching the plugins.
/// </para>
/// <para>
/// The state-source seam is experimental (diagnostic <c>GBNP0002</c>): nothing in the library calls a source yet, and the contract may change, or the seam may be removed, in a minor release.
/// </para>
/// </remarks>
[Experimental("GBNP0002", Message = "The state-source seam is experimental: it has no state records yet and may change or be removed in a minor release.")]
public interface IStateSource
{
	/// <summary>Gets the name of the source.</summary>
	/// <value>One to 64 letters, digits, dots, hyphens and underscores, for example <c>cli</c>. Names are compared ignoring case; when two registered sources share a name, the one registered first is used.</value>
	string Name { get; }
}
