// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Resume;

/// <summary>
/// The settings of session resume.
/// </summary>
/// <remarks>
/// <para>
/// The limits of sessions apply to the server. It is settable, so that configuration can bind it.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshResumeOptions
{
	/// <summary>Gets or sets how much sent data a side keeps for each channel and direction.</summary>
	/// <value>In bytes; 1 MiB by default. It is also the most data in flight.</value>
	public int ReplayBufferSize { get; set; } = 1024 * 1024;

	/// <summary>Gets or sets how long the server holds a session whose connection is lost.</summary>
	/// <value>5 minutes by default.</value>
	public TimeSpan HeldSessionLifetime { get; set; } = TimeSpan.FromMinutes(5);

	/// <summary>Gets or sets the most resumable sessions of one user, connected and held together.</summary>
	/// <value>10 by default. A further session is refused.</value>
	public int MaximumSessionsPerUser { get; set; } = 10;

	/// <summary>Gets or sets the most held sessions of one user.</summary>
	/// <value>5 by default. A further session ends when its connection is lost.</value>
	public int MaximumHeldSessionsPerUser { get; set; } = 5;
}
