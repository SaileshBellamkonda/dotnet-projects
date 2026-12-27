// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Separation.Launch;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>Whether a server runs the network side of each connection in a process of its own.</summary>
/// <remarks>
/// <para>
/// Internal while separation is incomplete: a connection handed to the server by a caller is not served, and sessions that outlive their connection, SFTP's and the publickey
/// subsystem's operations in the monitor, agent and X11 forwarding are not there.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal sealed class SshServerSeparationOptions
{
	/// <summary>Gets or sets whether the server is separated.</summary>
	/// <value><see langword="false"/> by default: everything runs in the server's process.</value>
	public bool Enabled { get; set; }

	/// <summary>Gets or sets the program that is started as a network process.</summary>
	/// <value><see langword="null"/> for this same program.</value>
	public SshNetworkCommand? Command { get; set; }

	/// <summary>Gets or sets the account a network process runs as.</summary>
	/// <value>
	/// <c>goldbull-ssh</c> by default. It has to exist, be unprivileged and not <c>nobody</c>, have a group of its own, be
	/// in no other group and own nothing. All network processes run as it and can signal one another (kill(2)).
	/// </value>
	public string ServiceAccount { get; set; } = "goldbull-ssh";

	/// <summary>Gets or sets the name of the server's PAM service.</summary>
	/// <value>
	/// <c>goldbull-ssh</c> by default. Its file in <c>/etc/pam.d</c> has to exist. It is the name that pam_start(3) has to
	/// be given, since the file is what is checked.
	/// </value>
	public string PamService { get; set; } = "goldbull-ssh";

	/// <summary>Gets further files of host keys, which only root may read.</summary>
	/// <value>
	/// Empty by default. The server looks at the files of the keys it was given by file, and, where the application reads a
	/// key itself and hands over the signer, only at what is named here.
	/// </value>
	public IList<string> HostKeyFiles { get; } = [];

	/// <summary>Gets the files of the host keys that were added by file, by the name of the key.</summary>
	internal IDictionary<string, string> KeyFilesByName { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

	/// <summary>Gets or sets whether a network process keeps the identity of the server, which then needs no root.</summary>
	/// <value>
	/// <see langword="false"/> by default. For tests alone, which run without root: nothing public and no configuration
	/// sets it, and such a server separates address spaces but not privileges.
	/// </value>
	internal bool KeepsIdentity { get; set; }

	/// <summary>Gets or sets how long a network process has to say hello.</summary>
	/// <value>30 seconds by default.</value>
	public TimeSpan StartTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets how many network processes serve connections at once, logged in or not.</summary>
	/// <value>512 by default. A connection over the limit is closed, never served in the server's process.</value>
	public int MaximumProcesses { get; set; } = 512;
}
