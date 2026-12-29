// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// The host key of a server was refused. On a first key exchange no credential has been sent.
/// </summary>
/// <remarks>
/// <para>
/// A fingerprint is written as <c>SHA256:</c> followed by the SHA-256 digest of the key's fingerprint input in base64
/// without padding. The colon-separated hex form of RFC 4716 section 4 is the MD5 one and is not used here.
/// </para>
/// <para>
/// Specification: RFC 4251 section 4.1; RFC 6594 section 4.1.
/// </para>
/// </remarks>
public class SshHostKeyException : SshException
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshHostKeyException"/> class.
	/// </summary>
	public SshHostKeyException()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshHostKeyException"/> class with a message.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	public SshHostKeyException(string? message)
		: base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshHostKeyException"/> class with a message and a cause.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public SshHostKeyException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets the name of the server.</summary>
	/// <value>As the caller gave it.</value>
	public string HostName { get; init; } = string.Empty;

	/// <summary>Gets the port of the server.</summary>
	/// <value>As the caller gave it.</value>
	public int Port { get; init; }

	/// <summary>Gets the type of the refused key.</summary>
	/// <value>The key type name.</value>
	public string KeyType { get; init; } = string.Empty;

	/// <summary>Gets the fingerprint of the refused key.</summary>
	/// <value>The SHA-256 fingerprint.</value>
	public string Fingerprint { get; init; } = string.Empty;

	/// <summary>Gets why the key was refused.</summary>
	/// <value>What the verifier answered.</value>
	public SshHostKeyDecision Decision { get; init; }
}
