// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.ThirdPartyExtension;

/// <summary>
/// Listens for the sample forwarding protocol, on <c>localhost</c> or an IP address.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SampleForwardingListenerFactory : ISshForwardingListenerFactory
{
	/// <inheritdoc/>
	public string ProtocolName => SampleNames.FORWARDING_PROTOCOL;

	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the listener and disposes it.")]
	public ValueTask<ISshForwardingListener> ListenAsync(SshForwardingEndpoint binding, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		IPAddress address = binding.Address == "localhost" ? IPAddress.Loopback : IPAddress.Parse(binding.Address);
		return new ValueTask<ISshForwardingListener>(new SampleForwardingListener(address, binding));
	}
}
