// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Models;

/// <summary>
/// The disconnect message that ended a connection, whether it was sent or received.
/// </summary>
/// <remarks>
/// <para>
/// An instance is immutable and safe to share between threads. It is a class rather than a record so that
/// <see cref="object.ToString"/> never puts text from the peer into a log.
/// </para>
/// <para>
/// Specification: RFC 4253 section 11.1.
/// </para>
/// </remarks>
public sealed class SshDisconnect
{
	/// <summary>Gets the reason code.</summary>
	/// <value>The code as sent or received, which may have no named member.</value>
	public required SshDisconnectReason Reason { get; init; }

	/// <summary>Gets the description.</summary>
	/// <value>
	/// Text for people, possibly empty. When it came from the peer it is untrusted, and its control characters are
	/// escaped before it is shown or logged.
	/// </value>
	public string Description { get; init; } = string.Empty;

	/// <summary>Gets the language tag of the description.</summary>
	/// <value>Possibly empty. It is untrusted in the same way as the description.</value>
	public string LanguageTag { get; init; } = string.Empty;

	/// <summary>Gets a value that indicates which side sent the message.</summary>
	/// <value><see langword="true"/> when the peer sent it; <see langword="false"/> when this side did.</value>
	public required bool SentByPeer { get; init; }
}
