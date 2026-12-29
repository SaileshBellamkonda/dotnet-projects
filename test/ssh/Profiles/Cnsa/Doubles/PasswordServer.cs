// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Ssh.Profiles.Cnsa.Doubles;

/// <summary>
/// A server without the profile that names every method, takes a password only and keeps the method of every request.
/// </summary>
internal sealed class PasswordServer : IAsyncDisposable
{
	private readonly SshEcdsaPrivateKey _hostKey = CnsaHost.HostKey();
	private SshTransport? _transport;
	private SshConnection? _connection;

	public ConcurrentQueue<string> Methods { get; } = new();

	public async Task ServeAsync(ISshCarrier carrier, ISshRegistry registry, CancellationToken cancellationToken)
	{
		SshServerTransportOptions options = new() { Registry = registry, HostKeys = [_hostKey] };
		_transport = await SshTransport.AcceptAsync(carrier, options, cancellationToken).ConfigureAwait(false);
		await _transport.AcceptServiceAsync(cancellationToken).ConfigureAwait(false);
		bool accepted = false;

		while (!accepted)
		{
			SshAuthenticationRequest request = SshAuthenticationMessages.ParseRequest(await _transport.ReceiveAsync(cancellationToken).ConfigureAwait(false));
			Methods.Enqueue(request.MethodName);
			accepted = request.MethodName == "password";
			SshMessage answer = accepted
				? SshAuthenticationMessages.Success()
				: SshAuthenticationMessages.Failure(["publickey", "password", "keyboard-interactive", "hostbased"], partialSuccess: false);
			await _transport.SendAsync(answer, cancellationToken).ConfigureAwait(false);
		}

		_connection = SshConnection.Start(_transport, new SshConnectionOptions { UserName = "alice", Limits = new SshLimits() });
	}

	public async ValueTask DisposeAsync()
	{
		if (_connection is not null)
		{
			await _connection.DisposeAsync().ConfigureAwait(false);
		}

		if (_transport is not null)
		{
			await _transport.DisposeAsync().ConfigureAwait(false);
		}

		_hostKey.Dispose();
	}
}

/// <summary>Gives a password and answers no prompt.</summary>
internal sealed class Credentials : ISshPasswordProvider, ISshPromptHandler
{
	public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<char[]?>("correct horse".ToCharArray());

	public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<char[]?>(null);

	public ValueTask<IReadOnlyList<char[]>?> AnswerAsync(SshPromptRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<IReadOnlyList<char[]>?>(null);
}
