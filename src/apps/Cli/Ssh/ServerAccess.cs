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

	private readonly FrozenDictionary<string, ServerUser> _users =
		configuration.Users.ToFrozenDictionary(static user => user.Name, StringComparer.Ordinal);

	/// <inheritdoc/>
	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default)
	{
		bool allowed = _users.TryGetValue(request.User.UserName, out ServerUser? user) && request.Kind switch
		{
			SshAuthorizationKind.Login => true,
			SshAuthorizationKind.ChannelOpen => request.ChannelType == "session" || (request.ChannelType == "direct-tcpip" && user.Forwarding),
			SshAuthorizationKind.GlobalRequest => request.RequestName is "tcpip-forward" or "cancel-tcpip-forward" && user.Forwarding,
			SshAuthorizationKind.ChannelRequest => request.RequestName switch
			{
				"shell" => user.Shell,
				"exec" => user.Exec,
				"subsystem" => request.Target == "sftp" && user.SftpRoot is not null,
				"pty-req" or "env" or "window-change" or "signal" or "break" => user.Shell || user.Exec,
				_ => false,
			},
			_ => false,
		};

		return ValueTask.FromResult(allowed ? SshAuthorizationDecision.Allow : SshAuthorizationDecision.Abstain);
	}

	/// <inheritdoc/>
	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshPathRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(_users.TryGetValue(request.User.UserName, out ServerUser? user) && user.SftpRoot is not null
			? SshAuthorizationDecision.Allow
			: SshAuthorizationDecision.Abstain);

	/// <inheritdoc/>
	/// <remarks>A forwarding the server listens for is on a loopback address only.</remarks>
	public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default)
	{
		bool allowed = context.Connection.UserName is { } name
			&& _users.TryGetValue(name, out ServerUser? user)
			&& user.Forwarding
			&& (context.Operation == SshForwardingOperation.Connect || IsLoopback(context.Endpoint.Address));

		return ValueTask.FromResult(allowed ? SshForwardingDecision.Allow : SshForwardingDecision.Deny);
	}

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

	private static bool IsLoopback(string address) =>
		string.Equals(address, "localhost", StringComparison.OrdinalIgnoreCase)
		|| (IPAddress.TryParse(address, out IPAddress? parsed) && IPAddress.IsLoopback(parsed));
}
