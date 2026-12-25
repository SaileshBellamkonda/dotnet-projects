// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Resume.Server;

/// <summary>
/// The settings of session resume on a server.
/// </summary>
/// <remarks>
/// <para>
/// It is settable, so that configuration can bind it. A setting out of range stops the server at start.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshResumeServerOptions
{
	/// <summary>Gets or sets the largest replay size of a session that the server accepts.</summary>
	/// <value>
	/// In bytes; 1 MiB by default, from <see cref="SshResumeOptions.MINIMUM_REPLAY_BUFFER_SIZE"/> to
	/// <see cref="SshResumeOptions.MAXIMUM_REPLAY_BUFFER_SIZE"/>. A client chooses the size of its session, and one above
	/// this is refused.
	/// </value>
	public int ReplayBufferSize { get; set; } = 1024 * 1024;

	/// <summary>Gets or sets how long a session is held after its transport is lost.</summary>
	/// <value>Five minutes by default; above zero and at most 24 hours.</value>
	// Gap OPS-G17.
	public TimeSpan HeldSessionLifetime { get; set; } = TimeSpan.FromMinutes(5);

	/// <summary>Gets or sets how many sessions that can be resumed one user has, connected and held together.</summary>
	/// <value>10 by default; above zero.</value>
	public int MaximumSessionsPerUser { get; set; } = 10;

	/// <summary>Gets or sets how many held sessions one user has.</summary>
	/// <value>5 by default; zero holds none.</value>
	public int MaximumHeldSessionsPerUser { get; set; } = 5;

	/// <summary>Gets or sets how many sessions that can be resumed the server has, connected and held together.</summary>
	/// <value>256 by default; above zero.</value>
	public int MaximumSessions { get; set; } = 256;

	/// <summary>Gets or sets how many held sessions the server has.</summary>
	/// <value>100 by default; zero holds none.</value>
	public int MaximumHeldSessions { get; set; } = 100;
}
