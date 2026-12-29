// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Authentication;

/// <summary>
/// The part of one run of an authentication method that both sides share.
/// </summary>
/// <remarks>
/// <para>
/// A context belongs to one run and is not used after the run's task completes. It is used by one caller at a time.
/// </para>
/// <para>
/// Specification: RFC 4252 sections 5 and 6.
/// </para>
/// </remarks>
public interface ISshAuthenticationContext
{
	/// <summary>Gets the user that authenticates.</summary>
	/// <value>The user name of the requests.</value>
	string UserName { get; }

	/// <summary>Gets the service that starts after authentication.</summary>
	/// <value>The service name of the requests.</value>
	string ServiceName { get; }

	/// <summary>Gets the session identifier, which a signature or integrity code of a method covers.</summary>
	/// <value>The exchange hash of the first key exchange.</value>
	ReadOnlyMemory<byte> SessionId { get; }

	/// <summary>Gets what the transport protects at present.</summary>
	/// <value>A method that sends a secret checks it before it does.</value>
	SshTransportProtections Protection { get; }

	/// <summary>Gets what the method of the first key exchange kept, such as a GSS-API context.</summary>
	/// <value>
	/// <see cref="Algorithms.SshKeyExchangeResult.KeyExchangeState"/> of that exchange, which a method uses and does not dispose;
	/// <see langword="null"/> when it kept nothing.
	/// </value>
	IDisposable? KeyExchangeState => null;

	/// <summary>Sends a message of the method, numbered 60 to 79.</summary>
	/// <param name="message">
	/// A declared message of this side. Its body is read before the returned task completes, after which the caller
	/// can reuse or zero the buffer.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the message has been accepted for sending.</returns>
	/// <exception cref="ArgumentException">Thrown when the method did not declare the message for this side.</exception>
	/// <exception cref="SshDisconnectedException">Thrown when the connection has ended.</exception>
	ValueTask SendAsync(SshMessage message, CancellationToken cancellationToken = default);
}
