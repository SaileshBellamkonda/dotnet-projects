// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <summary>
/// One connection to a device, as the lease holds it: the provider of its channels and the device behind it.
/// </summary>
/// <remarks>Disposing the session ends the lease if a scenario did not, and releases the device. It never throws.</remarks>
public interface ISshChannelProviderContractSession : IAsyncDisposable
{
	/// <summary>Gets the provider under test.</summary>
	/// <value>The provider of the connection.</value>
	ISshChannelProvider Provider { get; }

	/// <summary>Gets the device the provider is connected to.</summary>
	/// <value>The device.</value>
	ISshChannelContractDevice Device { get; }

	/// <summary>Ends the lease: closes the connection, and with it the interactive shell, the way the owner of a lease does before it disposes the channels it handed out.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the connection was closed.</returns>
	ValueTask EndLeaseAsync(CancellationToken cancellationToken);
}
