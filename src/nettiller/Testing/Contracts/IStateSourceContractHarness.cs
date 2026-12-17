// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// What an implementation of <see cref="IStateSource"/> supplies to <see cref="StateSourceContractScenarios"/>: the source.
/// </summary>
/// <remarks>
/// The interface of a state source is its name and nothing more yet, so the scenarios check the name, which is what the registry and the preference list of a platform rely on. The members that read state belong to the state
/// layer that builds on the seam and get scenarios of their own with it. The harness is created for one scenario and disposed after it. The state-source seam is experimental (diagnostic <c>GBNP0002</c>).
/// </remarks>
[Experimental("GBNP0002", Message = "The state-source seam is experimental: it has no state records yet and may change or be removed in a minor release.")]
public interface IStateSourceContractHarness : IAsyncDisposable
{
	/// <summary>Gets the source under test, as the package registers it.</summary>
	/// <value>The source; it is shared by every call of the scenario, as the container shares it.</value>
	IStateSource Source { get; }
}
