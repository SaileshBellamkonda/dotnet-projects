// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Accounts;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>What the authentication of a server connection is run with.</summary>
/// <remarks>Specification: RFC 4252 sections 4 and 5.</remarks>
internal sealed class SshServerAuthenticationSettings
{
	/// <summary>Gets the methods, in the order they are listed to a client.</summary>
	/// <value>Only those the server can run: a method without its verifier is left out.</value>
	public required IReadOnlyList<ISshServerAuthenticationMethod> Methods { get; init; }

	/// <summary>Gets what says which methods a user has to pass.</summary>
	/// <value>Without one, any one method is enough.</value>
	public ISshAuthenticationPolicy? Policy { get; init; }

	/// <summary>Gets the verifier of public keys, which a method that is not <c>publickey</c> can ask too.</summary>
	public ISshPublicKeyVerifier? PublicKeys { get; init; }

	/// <summary>Gets what resolves names to operating system accounts.</summary>
	/// <value><see langword="null"/> for a server whose users are not accounts of the system.</value>
	public ISshAccountProvider? Accounts { get; init; }

	/// <summary>Gets what holds logins to the rules of the system.</summary>
	/// <value>With <see cref="Accounts"/>, nobody logs in without it.</value>
	public ISshAccountPolicy? AccountPolicy { get; init; }

	/// <summary>Gets what counts attempts across connections.</summary>
	/// <value><see langword="null"/> for no guard.</value>
	public ISshAttemptGuard? Guard { get; init; }

	/// <summary>Gets what decides about a login after its credentials passed.</summary>
	/// <value>
	/// <see langword="null"/> allows every login. It is given what takes the audit events of the connection.
	/// </value>
	public Func<SshAuthenticatedUser, ISshAuditRecorder?, CancellationToken, ValueTask<bool>>? AuthorizeLogin { get; init; }

	/// <summary>Gets the custom slot of a login, asked after <see cref="AuthorizeLogin"/> and before an account session is opened.</summary>
	/// <value><see langword="null"/> passes every login.</value>
	public Func<SshAuthenticatedUser, CancellationToken, ValueTask<bool>>? PassLogin { get; init; }

	/// <summary>Gets what is told of the keys of a login that succeeded.</summary>
	/// <value><see langword="null"/> for nothing.</value>
	public ISshKeyUseRecorder? KeyUses { get; init; }

	/// <summary>Gets the limits on attempts, queries and time.</summary>
	/// <value>The defaults unless set.</value>
	public SshLimits Limits { get; init; } = new();

	/// <summary>Gets what says whether a user name stands for an administrator.</summary>
	/// <value>The accounts of this computer unless set.</value>
	public Func<string, bool> IsAdministrator { get; init; } =
		static userName => SshAdministratorAccounts.IsAdministrator(userName, NullLogger.Instance);

	/// <summary>Gets the server options: the banner, the failure delay and whether an administrator can log in.</summary>
	/// <value>The defaults unless set.</value>
	public SshServerOptions Options { get; init; } = new();

	/// <summary>Gets the clock of the authentication timeout and of delays.</summary>
	/// <value><see cref="TimeProvider.System"/> unless set.</value>
	public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

	/// <summary>Gets what a plug-in that fails is logged to.</summary>
	/// <value>Nothing unless set.</value>
	public ILogger Logger { get; init; } = NullLogger.Instance;
}
