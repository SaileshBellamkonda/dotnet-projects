// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Models;

/// <summary>
/// A channel open was refused. The connection stays up.
/// </summary>
/// <remarks>
/// <para>
/// The side that asked for the channel receives it with the peer's answer. A handler on the other side throws it to
/// refuse an open, and then <see cref="FailureReason"/> and <see cref="Description"/> are what is sent to the peer.
/// </para>
/// <para>
/// Specification: RFC 4254 section 5.1.
/// </para>
/// </remarks>
public class SshChannelOpenException : SshException
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshChannelOpenException"/> class.
	/// </summary>
	public SshChannelOpenException()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshChannelOpenException"/> class with a message.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	public SshChannelOpenException(string? message)
		: base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshChannelOpenException"/> class with a message and a cause.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public SshChannelOpenException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets the reason the open was refused.</summary>
	/// <value>The default is <see cref="SshChannelOpenFailureReason.AdministrativelyProhibited"/>.</value>
	public SshChannelOpenFailureReason FailureReason { get; init; } = SshChannelOpenFailureReason.AdministrativelyProhibited;

	/// <summary>Gets the description that travels with the refusal.</summary>
	/// <value>
	/// Possibly empty. When it came from the peer it is untrusted, and its control characters are escaped before it is
	/// shown or logged.
	/// </value>
	public string Description { get; init; } = string.Empty;
}
