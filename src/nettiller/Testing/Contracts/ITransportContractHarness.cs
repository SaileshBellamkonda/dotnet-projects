// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// What an implementation of <see cref="IDeviceTransport"/> supplies to <see cref="TransportContractScenarios"/>: a way to open the transport connected to a device that the scenario controls,
/// and a statement of which optional behaviours the implementation has.
/// </summary>
/// <remarks>
/// <para>
/// A harness is created for one scenario and disposed after it, so it may own what the implementation needs (a listening socket, an in-process server). It must not leak a type of the
/// library behind the transport through <see cref="ITransportContractSession"/> or <see cref="ITransportContractPeer"/>: the scenarios see only the public contract.
/// </para>
/// <para>
/// <see cref="Capabilities"/> is the only place where an implementation says that a clause does not apply to it. A scenario that needs a behaviour the implementation does not have ends as
/// not applicable (<see cref="ContractNotApplicableException"/>), which a runner reports as a skip with the reason, so a clause nobody checks is visible.
/// </para>
/// </remarks>
public interface ITransportContractHarness : IAsyncDisposable
{
	/// <summary>Gets the optional behaviours of the implementation.</summary>
	/// <value>The capabilities; they do not change during the life of the harness.</value>
	TransportContractCapabilities Capabilities { get; }

	/// <summary>Opens the transport under test, connected to a device that the scenario controls through the returned session.</summary>
	/// <param name="options">The limits the scenario needs.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the open session.</returns>
	ValueTask<ITransportContractSession> OpenAsync(TransportContractOptions options, CancellationToken cancellationToken);
}
