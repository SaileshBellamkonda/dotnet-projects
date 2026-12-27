// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;
using System.Net;

namespace GoldBull.Apps.Cli.Ssh;

/// <summary>Allows what the configuration of a user says, and nothing else.</summary>
/// <param name="configuration">The configuration.</param>
internal sealed class ServerAccess(ServerConfiguration configuration) :
	ISshAuthorizationPolicy, ISshPathPolicy, ISshForwardingPolicy, ISshAuthenticationPolicy, ISshAuthorizedKeyStore
{
	private const string PUBLIC_KEY = "publickey";

	// With accounts the entries are rules, which may name a group.
	private readonly FrozenDictionary<string, ServerUser> _users = (configuration.UsesAccounts ? [] : configuration.Users)
		.ToFrozenDictionary(static user => user.Name, StringComparer.Ordinal);

	/// <inheritdoc/>
	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default)
	{
		bool allowed = Find(request.User) is { } user && request.Kind switch
		{
			SshAuthorizationKind.Login => true,
			// A forwarding channel is not asked about here: the forwarding policy alone decides it.
			SshAuthorizationKind.ChannelOpen => request.ChannelType == "session",
			SshAuthorizationKind.GlobalRequest => request.RequestName is "tcpip-forward" or "cancel-tcpip-forward" && user.Forwarding,
			SshAuthorizationKind.ChannelRequest => request.RequestName switch
			{
				"shell" => user.Shell,
				"exec" => user.Exec,
				"subsystem" => request.Target == "sftp" && (user.SftpRoot is not null || user.Sftp),
				"pty-req" or "env" or "window-change" or "signal" or "break" => user.Shell || user.Exec,
				_ => false,
			},
			_ => false,
		};

		return ValueTask.FromResult(allowed ? SshAuthorizationDecision.Allow : SshAuthorizationDecision.Abstain);
	}

	/// <inheritdoc/>
	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshPathRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(Find(request.User) is { } user && (user.SftpRoot is not null || user.Sftp)
			? SshAuthorizationDecision.Allow
			: SshAuthorizationDecision.Abstain);

	/// <inheritdoc/>
	/// <remarks>
	/// The policy of the users of the configuration file; with accounts <see cref="ForAccounts"/> gives the policy. A
	/// forwarding the server listens for is on a loopback address only.
	/// </remarks>
	public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(Forwarding(
			context,
			!configuration.UsesAccounts && context.Connection.UserName is { } name ? _users.GetValueOrDefault(name) : null));

	/// <summary>Gets the forwarding policy of a server with accounts.</summary>
	/// <param name="accounts">What says which groups the account of a connection has.</param>
	/// <returns>A policy that allows what a rule for the account or one of its groups allows, and nothing else.</returns>
	public ISshForwardingPolicy ForAccounts(ISshAccountProvider accounts) => new AccountForwarding(this, accounts);

	// Nothing else asks who may forward: a channel to a target is never put to the authorization, and a listener is made
	// on the word of the network process.
	private static SshForwardingDecision Forwarding(SshForwardingContext context, ServerUser? user) =>
		user is { Forwarding: true } && (context.Operation == SshForwardingOperation.Connect || IsLoopback(context.Endpoint.Address))
			? SshForwardingDecision.Allow
			: SshForwardingDecision.Deny;

	/// <inheritdoc/>
	public ValueTask<SshAuthenticationRequirement> GetRequirementAsync(string userName, EndPoint? remoteEndPoint, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new SshAuthenticationRequirement
		{
			Sequences = [[PUBLIC_KEY]],
			AllowsNone = _users.TryGetValue(userName, out ServerUser? user) && user.NoAuthentication,
		});

	/// <inheritdoc/>
	public ValueTask<IReadOnlyList<SshAuthorizedKey>> FindAsync(string userName, CancellationToken cancellationToken = default) =>
		_users.TryGetValue(userName, out ServerUser? user) && user.AuthorizedKeys is { } path
			? new SshAuthorizedKeysFile(path).FindAsync(userName, cancellationToken)
			: ValueTask.FromResult<IReadOnlyList<SshAuthorizedKey>>([]);

	/// <inheritdoc/>
	public ValueTask AddAsync(string userName, SshAuthorizedKey key, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException("The server changes no key store.");

	/// <inheritdoc/>
	public ValueTask<bool> RemoveAsync(string userName, SshPublicKey publicKey, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException("The server changes no key store.");

	// With accounts an account is allowed what any rule for its name or one of its groups allows.
	private ServerUser? Find(SshAuthenticatedUser user)
	{
		if (!configuration.UsesAccounts)
		{
			return _users.GetValueOrDefault(user.UserName);
		}

		return user.Account is { } account ? Rules(account) : null;
	}

	private ServerUser? Rules(SshAccount account)
	{
		ServerUser[] rules =
		[
			.. configuration.Users.Where(rule => rule.Group is { } group
				? account.Groups.Any(one => string.Equals(one.Name, group, StringComparison.Ordinal))
				: string.Equals(rule.Name, account.Name, StringComparison.Ordinal)),
		];

		return rules.Length == 0
			? null
			: new ServerUser
			{
				Name = account.Name,
				Shell = rules.Any(static rule => rule.Shell),
				Exec = rules.Any(static rule => rule.Exec),
				Sftp = rules.Any(static rule => rule.Sftp),
				Forwarding = rules.Any(static rule => rule.Forwarding),
			};
	}

	private sealed class AccountForwarding(ServerAccess access, ISshAccountProvider accounts) : ISshForwardingPolicy
	{
		public async ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default)
		{
			SshAccount? account = context.Connection.UserName is { } name
				? await accounts.FindAsync(name, cancellationToken).ConfigureAwait(false)
				: null;

			return Forwarding(context, account is null ? null : access.Rules(account));
		}
	}

	private static bool IsLoopback(string address) =>
		string.Equals(address, "localhost", StringComparison.OrdinalIgnoreCase)
		|| (IPAddress.TryParse(address, out IPAddress? parsed) && IPAddress.IsLoopback(parsed));
}
