// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>
/// The settings of checking that a quiet peer is still there.
/// </summary>
/// <remarks>
/// <para>
/// A keepalive is a global request under an unknown name that wants a reply, so a failure reply shows that the peer is
/// alive. It applies to every connection of a client, pooled or not. It is settable, so that configuration can bind it.
/// </para>
/// <para>
/// Specification: RFC 4254 section 4.
/// </para>
/// </remarks>
public sealed class SshKeepaliveOptions
{
	/// <summary>Gets or sets how long a connection is quiet before a keepalive is sent.</summary>
	/// <value><see langword="null"/>, the default, to send none.</value>
	public TimeSpan? Interval { get; set; }

	/// <summary>Gets or sets how many keepalives in a row can go unanswered.</summary>
	/// <value>3 by default. The connection then fails with <see cref="SshDisconnectedException"/>.</value>
	public int MaximumMissedReplies { get; set; } = 3;
}
