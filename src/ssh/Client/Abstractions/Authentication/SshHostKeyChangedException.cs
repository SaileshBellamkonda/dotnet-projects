// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// A server presented another host key than the one that is known for it.
/// </summary>
/// <remarks>
/// <para>
/// It can be an attack, so nothing tries again by itself.
/// </para>
/// <para>
/// Specification: RFC 4251 sections 4.1 and 9.3.4.
/// </para>
/// </remarks>
public sealed class SshHostKeyChangedException : SshHostKeyException
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshHostKeyChangedException"/> class.
	/// </summary>
	public SshHostKeyChangedException()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshHostKeyChangedException"/> class with a message.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	public SshHostKeyChangedException(string? message)
		: base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshHostKeyChangedException"/> class with a message and a cause.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public SshHostKeyChangedException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets the fingerprint of the key that is known for the server.</summary>
	/// <value><see langword="null"/> when the verifier did not give the key.</value>
	public string? KnownFingerprint { get; init; }

	/// <summary>Gets where the known key is stored.</summary>
	/// <value>Text for people, such as a file and line, or <see langword="null"/>.</value>
	public string? KnownKeySource { get; init; }
}
