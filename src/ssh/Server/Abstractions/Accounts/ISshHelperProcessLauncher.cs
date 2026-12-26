// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>Starts this program again to do one thing for the server.</summary>
/// <remarks>
/// <para>
/// The process starts with one channel to the server and no other descriptor. It takes the identity it is given, or keeps
/// that of the server, then makes the services of the network process and runs the <see cref="ISshHelperProcessRole"/>
/// of the name that they hold.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
public interface ISshHelperProcessLauncher
{
	/// <summary>Starts a process for a role.</summary>
	/// <param name="role">The name of the role.</param>
	/// <param name="identity">The identity to take, or <see langword="null"/> to keep that of the server.</param>
	/// <param name="serverName">The name of the server, or <see langword="null"/> for the unnamed one.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the process.</returns>
	/// <exception cref="IOException">Thrown when the process cannot be started.</exception>
	/// <exception cref="PlatformNotSupportedException">Thrown on a system other than Linux.</exception>
	ValueTask<ISshHelperProcess> StartAsync(
		string role,
		SshHelperIdentity? identity,
		string? serverName,
		CancellationToken cancellationToken = default);

	/// <summary>Gets the name of the PAM service of a server.</summary>
	/// <param name="serverName">The name of the server, or <see langword="null"/> for the unnamed one.</param>
	/// <returns>The name that the start of a separated server checks the service file of (pam.conf(5)).</returns>
	string FindPamService(string? serverName);
}
