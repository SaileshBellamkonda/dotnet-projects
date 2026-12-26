// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>The settings of a server whose users are operating system accounts.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
public sealed class SshOperatingSystemAccountOptions
{
	/// <summary>Gets the accounts with the user id 0 that may log in.</summary>
	/// <value>
	/// Empty by default, so that none does. A name is compared as the system writes it. Such an account logs in by a key or
	/// Kerberos only.
	/// </value>
	public IList<string> PrivilegedAccounts { get; } = [];

	/// <summary>Gets or sets the unprivileged account that reads for a name without an account.</summary>
	/// <value><c>goldbull-ssh</c> by default, the account of the network processes.</value>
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
}
