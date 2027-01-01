// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// The settings of authentication on a server.
/// </summary>
/// <remarks>
/// <para>
/// It is settable, so that configuration can bind it, and a connection copies it when it starts. The limits on attempts
/// and time are in <see cref="SshLimits"/>.
/// </para>
/// <para>
/// Specification: RFC 4252 section 5.4; RFC 4256 section 3.4.
/// </para>
/// </remarks>
public sealed class SshServerOptions
{
	/// <summary>Gets or sets the banner sent before authentication.</summary>
	/// <value><see langword="null"/>, the default, to send none.</value>
	public string? Banner { get; set; }

	/// <summary>Gets or sets how long a failed keyboard-interactive answer is held back.</summary>
	/// <value>2 seconds by default.</value>
	public TimeSpan InteractiveFailureDelay { get; set; } = TimeSpan.FromSeconds(2);

	/// <summary>Gets or sets a value that indicates whether root and members of the administrators can log in.</summary>
	/// <value><see langword="false"/> by default.</value>
	/// <remarks>
	/// Which names those are, the accounts of the server's computer say: on Linux <c>root</c> and every account with the
	/// user identifier 0, on Windows <c>Administrator</c> and every member of the Administrators group. A name the computer
	/// cannot answer about is taken for one. No credential is checked for a name that is refused.
	/// </remarks>
	public bool AllowAdministratorLogin { get; set; }

	/// <summary>Gets or sets a value that indicates whether a separated server serves carriers that are not sockets.</summary>
	/// <value><see langword="false"/> by default.</value>
	/// <remarks>
	/// A carrier made in the server's own process, in memory or with layers on it, is otherwise refused: the code that reads
	/// what the client sends then runs with the server's privilege. Set it only where that code is trusted with it. A front
	/// end process, which connects to a feed, needs no such switch.
	/// </remarks>
	public bool PumpInProcessCarriers { get; set; }

	/// <summary>Gets or sets how long a held request waits for an approver.</summary>
	/// <value>5 minutes by default, after which it is denied.</value>
	// Gap OPS-G13.
	public TimeSpan ApprovalTimeout { get; set; } = TimeSpan.FromMinutes(5);

	/// <summary>Gets or sets how long a middleware of a request, a forwarding or an attach has.</summary>
	/// <value>
	/// 30 seconds by default, after which the request is refused. The time its next takes does not count. A login is
	/// bounded by the time limit of the authentication instead.
	/// </value>
	public TimeSpan MiddlewareTimeLimit { get; set; } = TimeSpan.FromSeconds(30);
}
