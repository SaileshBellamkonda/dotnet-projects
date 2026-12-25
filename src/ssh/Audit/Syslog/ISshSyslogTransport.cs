// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit.Syslog;

/// <summary>
/// Carries syslog messages to a collector.
/// </summary>
/// <remarks>
/// <para>
/// A consumer replaces the built-in ones to send messages another way. An instance is called for one message at a time.
/// </para>
/// <para>
/// Specification: RFC 5425 section 4; RFC 5426 section 3.
/// </para>
/// </remarks>
public interface ISshSyslogTransport : IAsyncDisposable
{
	/// <summary>Sends one message.</summary>
	/// <param name="message">The message as <see cref="SshSyslogMessageWriter"/> wrote it, without any framing.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask"/> that completes when the message is sent. A failure leaves the transport able to try
	/// again, on a new connection where it has one.
	/// </returns>
	ValueTask SendAsync(ReadOnlyMemory<byte> message, CancellationToken cancellationToken = default);
}
