// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Audit.Syslog;

/// <summary>
/// Sends each message as one UDP datagram.
/// </summary>
/// <remarks>
/// <para>
/// The checksum of the operating system stays on. Nothing tells whether a datagram arrived.
/// </para>
/// <para>
/// Specification: RFC 5426 sections 3.1 to 3.6.
/// </para>
/// </remarks>
public sealed class SshSyslogUdpTransport : ISshSyslogTransport
{
	/// <summary>Initializes a new instance of the <see cref="SshSyslogUdpTransport"/> class.</summary>
	/// <param name="options">The settings.</param>
	/// <exception cref="ArgumentException">Thrown when the settings cannot be used.</exception>
	public SshSyslogUdpTransport(SshSyslogOptions options) => throw new NotImplementedException();

	/// <summary>Gets where the datagrams are sent.</summary>
	/// <value>The host and the port of the settings.</value>
	public EndPoint Target => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask SendAsync(ReadOnlyMemory<byte> message, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => throw new NotImplementedException();
}
