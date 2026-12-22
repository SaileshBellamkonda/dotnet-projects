// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// The server answered a request of the public key subsystem with a status other than success.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4819 section 3.3.
/// </para>
/// </remarks>
public sealed class SshPublicKeySubsystemException : SshException
{
	/// <summary>Initializes a new instance of the <see cref="SshPublicKeySubsystemException"/> class.</summary>
	public SshPublicKeySubsystemException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshPublicKeySubsystemException"/> class.</summary>
	/// <param name="message">What happened.</param>
	public SshPublicKeySubsystemException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshPublicKeySubsystemException"/> class.</summary>
	/// <param name="message">What happened.</param>
	/// <param name="innerException">The cause.</param>
	public SshPublicKeySubsystemException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets the status.</summary>
	/// <value>The code the server sent.</value>
	public SshPublicKeyStatus Status { get; init; } = SshPublicKeyStatus.GeneralFailure;
}
