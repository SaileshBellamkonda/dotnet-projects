// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>The settings of a server whose users are operating system accounts.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
public sealed class SshOperatingSystemAccountOptions
{
	private static readonly TimeSpan ShortestRefusal = TimeSpan.FromSeconds(4);

	/// <summary>Gets the accounts with the user id 0 that may log in.</summary>
	/// <value>
	/// Empty by default, so that none does. A name is compared as the system writes it. Such an account logs in by a key or
	/// Kerberos only.
	/// </value>
	public IList<string> PrivilegedAccounts { get; } = [];

	/// <summary>Gets or sets the unprivileged account that reads for a name without an account.</summary>
	/// <value>
	/// <c>goldbull-ssh</c> by default. The same name the network processes run as, which this setting does not change: they
	/// run as <c>goldbull-ssh</c> whatever is set here, so that account has to exist too. The server does not start when the
	/// account named here does not exist or has the user id 0.
	/// </value>
	public string ServiceAccount { get; set; } = "goldbull-ssh";

	/// <summary>Gets or sets how long reading the login keys of a user takes at most.</summary>
	/// <value>10 seconds by default, the wait for a free reader included.</value>
	public TimeSpan KeyReadTimeout { get; set; } = TimeSpan.FromSeconds(10);

	/// <summary>Gets or sets how many processes read login keys at once.</summary>
	/// <value>16 by default. Keys are read before a login, so this bounds what a client without one can start.</value>
	public int MaximumKeyReaders { get; set; } = 16;

	/// <summary>Gets or sets how many of those processes read for one account at once.</summary>
	/// <value>
	/// 4 by default. A process that does not end, on a file system that does not answer, stays counted until it does, so
	/// that one account cannot take the readers of the others.
	/// </value>
	public int MaximumKeyReadersPerAccount { get; set; } = 4;

	/// <summary>Gets or sets how many questions to the account database run at once.</summary>
	/// <value>
	/// 16 by default. Each holds a thread of the server until the name service answers, whether or not anybody still waits.
	/// </value>
	public int MaximumAccountLookups { get; set; } = 16;

	/// <summary>Gets or sets how soon at the earliest a password or keyboard-interactive attempt is refused.</summary>
	/// <value>
	/// 4 seconds by default and at least: a shorter time is raised to it. PAM holds a failed authentication back by up to
	/// half as much again as its modules ask for (pam_fail_delay(3)), 3 seconds for the 2 of pam_unix(8). Raise this when
	/// the service of the server asks for more.
	/// </value>
	public TimeSpan MinimumRefusalTime
	{
		get;
		set => field = value > ShortestRefusal ? value : ShortestRefusal;
	} = ShortestRefusal;

	/// <summary>Gets or sets how many PAM helper processes check a password at once.</summary>
	/// <value>
	/// 20 by default, fewer than the connections that may be unauthenticated. A password attempt beyond them waits, in the
	/// order of arrival.
	/// </value>
	public int MaximumPamHelpers { get; set; } = 20;

	/// <summary>Gets or sets how many of those check for one client address at once.</summary>
	/// <value>4 by default, so that one address cannot take them all. An IPv6 client counts by its first 64 bits.</value>
	public int MaximumPamHelpersPerSource { get; set; } = 4;

	/// <summary>Gets or sets how many connections one account is logged in on at once.</summary>
	/// <value>
	/// 64 by default. Each has its processes, so that one account cannot take those of the server
	/// (<c>MaximumProcesses</c> of its separation). A login beyond it is refused.
	/// </value>
	public int MaximumConnectionsPerAccount { get; set; } = 64;
}
