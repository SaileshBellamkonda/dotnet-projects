// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Security;

namespace GoldBull.Ssh.Audit.Syslog;

/// <summary>
/// Sends messages over TLS, each framed by its length in octets and a space.
/// </summary>
/// <remarks>
/// <para>
/// It connects for the first message and again after a failure. The certificate of the collector has to chain to a
/// trusted root and name <see cref="SshSyslogOptions.Host"/>, or match one of
/// <see cref="SshSyslogOptions.CertificateFingerprints"/>. Disposing sends <c>close_notify</c> and then closes.
/// </para>
/// <para>
/// No cipher suite policy and no TLS version is set, so the configuration of .NET and the operating system decides,
/// also whether the suite RFC 5425 section 4.2 names is offered.
/// </para>
/// <para>
/// Specification: RFC 5425 sections 4.1 to 4.4.
/// </para>
/// </remarks>
public sealed class SshSyslogTlsTransport : ISshSyslogTransport
{
	/// <summary>Initializes a new instance of the <see cref="SshSyslogTlsTransport"/> class.</summary>
	/// <param name="options">The settings.</param>
	/// <exception cref="ArgumentException">Thrown when the settings cannot be used.</exception>
	public SshSyslogTlsTransport(SshSyslogOptions options) => throw new NotImplementedException();

	/// <summary>Makes the TLS settings a connection is set up with.</summary>
	/// <returns>A new instance each time.</returns>
	public SslClientAuthenticationOptions CreateAuthenticationOptions() => throw new NotImplementedException();

	/// <inheritdoc/>
	/// <exception cref="System.Security.Authentication.AuthenticationException">
	/// Thrown when the certificate of the collector is refused; nothing of the message is sent then.
	/// </exception>
	public ValueTask SendAsync(ReadOnlyMemory<byte> message, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => throw new NotImplementedException();
}
