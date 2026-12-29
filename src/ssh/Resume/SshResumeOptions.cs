// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Resume;

/// <summary>
/// The settings of session resume on a client.
/// </summary>
/// <remarks>
/// <para>
/// It is settable, so that configuration can bind it. The server has settings of its own.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class SshResumeOptions
{
	/// <summary>The smallest replay size.</summary>
	public const int MINIMUM_REPLAY_BUFFER_SIZE = 32 * 1024;

	/// <summary>The largest replay size.</summary>
	public const int MAXIMUM_REPLAY_BUFFER_SIZE = 16 * 1024 * 1024;

	/// <summary>Gets or sets how much sent data a side keeps for a session and direction.</summary>
	/// <value>
	/// In bytes; 1 MiB by default, from <see cref="MINIMUM_REPLAY_BUFFER_SIZE"/> to
	/// <see cref="MAXIMUM_REPLAY_BUFFER_SIZE"/>. It is also the most data in flight. A server refuses a session whose size
	/// is above what it accepts.
	/// </value>
	public int ReplayBufferSize { get; set; } = 1024 * 1024;
}
