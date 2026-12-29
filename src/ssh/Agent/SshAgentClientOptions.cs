// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Agent;

/// <summary>
/// The limits an <see cref="SshAgentClient"/> holds an agent to.
/// </summary>
/// <remarks>
/// <para>
/// The specification sets none of them.
/// </para>
/// <para>
/// Specification: RFC 9987 section 5.
/// </para>
/// </remarks>
public sealed class SshAgentClientOptions
{
	/// <summary>Gets or sets the time the agent has to answer a request.</summary>
	/// <value>60 seconds by default, which leaves a user the time to confirm.</value>
	public TimeSpan ReplyTimeout { get; set; } = TimeSpan.FromSeconds(60);

	/// <summary>Gets or sets the most keys a list may hold.</summary>
	/// <value>2048 by default.</value>
	public int MaximumIdentities { get; set; } = 2048;

	/// <summary>Gets or sets the longest reply that is read.</summary>
	/// <value>In bytes, without the length field; 256 KiB by default.</value>
	public int MaximumMessageLength { get; set; } = 256 * 1024;

	/// <summary>Gets or sets the clock of <see cref="ReplyTimeout"/>.</summary>
	/// <value>The system clock by default.</value>
	public TimeProvider TimeProvider { get; set; } = TimeProvider.System;
}
