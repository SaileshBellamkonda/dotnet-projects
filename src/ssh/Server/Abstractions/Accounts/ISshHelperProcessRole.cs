// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>What a further process of this program does.</summary>
/// <remarks>
/// <para>
/// It is run in the started process, after that took the identity the server named for it.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
public interface ISshHelperProcessRole
{
	/// <summary>Gets the name of the role.</summary>
	/// <value>Constant; it is passed on the command line of the process.</value>
	string Name { get; }

	/// <summary>Gets whether programs that the process starts may gain privileges.</summary>
	/// <value>
	/// <see langword="false"/> by default: the process gives that up (PR_SET_NO_NEW_PRIVS, prctl(2)). A role that opens
	/// the session of a user, whose programs may run others such as <c>sudo</c>, keeps it.
	/// </value>
	bool MayGainPrivileges => false;

	/// <summary>Gets how long the process takes at most to close what it opened, once its channel ends.</summary>
	/// <value>
	/// Zero by default: the process opens nothing that needs closing and is killed when the server dies (PR_SET_PDEATHSIG,
	/// prctl(2)). With a longer time it is not: it ends by itself at the end of its channel, and is killed only when it
	/// has not ended within this time.
	/// </value>
	TimeSpan TimeToClose => TimeSpan.Zero;

	/// <summary>Does the work of the process.</summary>
	/// <param name="channel">The channel to the server.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the process has no more to do.</returns>
	Task RunAsync(Stream channel, CancellationToken cancellationToken = default);
}
