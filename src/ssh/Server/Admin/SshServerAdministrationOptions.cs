// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Features;

namespace GoldBull.Ssh.Server.Admin;

/// <summary>
/// The settings of server administration.
/// </summary>
/// <remarks>
/// <para>
/// It is settable, so that configuration can bind it.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshServerAdministrationOptions
{
	/// <summary>Gets or sets how long a drain waits for connections to end by themselves.</summary>
	/// <value>30 seconds by default, at most 49 days. With nothing, connections are disconnected at once.</value>
	// Gap OPS-G16.
	public TimeSpan DrainTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the most output held for a watcher that has not read it.</summary>
	/// <value>In bytes; 1 MiB by default.</value>
	public int WatcherBufferSize { get; set; } = 1024 * 1024;

	/// <summary>Gets or sets the most watches that run at once.</summary>
	/// <value>8 by default. Each holds up to <see cref="WatcherBufferSize"/> bytes.</value>
	public int MaximumWatches { get; set; } = 8;

	/// <summary>Gets or sets the notice the user of a session gets when a watch starts and the policy says to tell.</summary>
	/// <value>Written to the standard error of each session channel.</value>
	public string WatchNotice { get; set; } = "An administrator is watching this session.";

	/// <summary>Gets or sets what sets up the server again at a reload.</summary>
	/// <value>
	/// Called once for each reload with a new builder, which it configures as at the start of the host: everything, since
	/// nothing is taken from the configuration in force. <see langword="null"/>, the default, makes every reload fail.
	///
	/// The builder has a container of its own, so what a factory asks for has to be registered there. The clock, the
	/// logger factory, the redactor of logs and the audit recorder are those of the host, whatever is registered for
	/// them. What the server listens on does not change.
	/// </value>
	public Action<ISshServerBuilder>? Reconfigure { get; set; }
}
