// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authorization;

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>
/// What a package registers, once for a server, to serve a subsystem to operating system accounts through the server's
/// process.
/// </summary>
/// <remarks>
/// <para>
/// The network process parses the protocol of the subsystem and sends one request at a time as bytes the package alone
/// understands. The server's process gives them to the session of <see cref="OpenForMonitor"/>, which enforces the rules
/// of the server and takes the sender as hostile. That session reaches the process of the account, where the session of
/// <see cref="OpenForAccount"/> does the work.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
public interface ISshAccountService
{
	/// <summary>Gets the name of the subsystem that lets a connection send requests.</summary>
	/// <value>The name.</value>
	string SubsystemName { get; }

	/// <summary>Says why the registrations of a process cannot serve accounts.</summary>
	/// <param name="services">The services of the server or of its network process.</param>
	/// <returns>The reason, or <see langword="null"/> when they can.</returns>
	string? FindProblem(IServiceProvider services);

	/// <summary>Makes what serves a connection in the server's process.</summary>
	/// <param name="context">What it enforces with and how it reaches the account.</param>
	/// <returns>The session, which the server disposes of when the connection ends.</returns>
	ISshAccountServiceSession OpenForMonitor(SshAccountServiceContext context);

	/// <summary>Makes what serves a connection in the process of the account.</summary>
	/// <param name="user">The login, whose account the process runs as.</param>
	/// <returns>The session, which is disposed of when the connection ends.</returns>
	ISshAccountServiceSession OpenForAccount(SshAuthenticatedUser user);
}
