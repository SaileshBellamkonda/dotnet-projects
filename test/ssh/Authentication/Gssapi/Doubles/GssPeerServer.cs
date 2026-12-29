// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Authentication.Gssapi.Doubles;

/// <summary>
/// The client library against a server made from the protocol library, which records the authentication requests and
/// answers them as a test says.
/// </summary>
internal sealed class GssPeerServer : IAsyncDisposable
{
	private readonly ServiceProvider _serverProvider;
	private readonly ServiceProvider _clientProvider;
	private readonly InMemoryCarrierConnector _connector = new();
	private readonly SshEcdsaPrivateKey _hostKey;
	private readonly List<IAsyncDisposable> _opened = [];
	private readonly CancellationTokenSource _stop = new();
	private Task _serving = Task.CompletedTask;

	/// <summary>Initializes a new instance of the <see cref="GssPeerServer"/> class.</summary>
	/// <param name="algorithms">What both sides add, such as GSS key exchange.</param>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	public GssPeerServer(Action<ISshAlgorithmsBuilder>? algorithms = null)
	{
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		ServiceCollection server = new();
		ISshBuilder protocol = server.AddSsh();
		ServiceCollection client = new();
		ISshClientBuilder builder = client.AddSshClient();
		builder.ConfigureTransport(transport => transport.UseCarrierConnector(GssServerHost.OWNER, _connector));

		if (algorithms is not null)
		{
			protocol.ConfigureAlgorithms(algorithms);
			builder.ConfigureAlgorithms(algorithms);
		}

		_serverProvider = server.BuildServiceProvider();
		_clientProvider = client.BuildServiceProvider();
	}

	/// <summary>Gets what the client decides about the host key with.</summary>
	public ISshHostKeyVerifier Verifier { get; init; } = new GssServerHost.TrustingVerifier();

	/// <summary>Gets the authentication requests in the order they arrived.</summary>
	public ConcurrentQueue<SshAuthenticationRequest> Requests { get; } = new();

	/// <summary>Connects with the methods, in their order, and ends when the connection is established or refused.</summary>
	/// <param name="answer">Makes the answer to each request.</param>
	/// <param name="cancellationToken">Observed while the client connects.</param>
	/// <param name="methods">The methods of the client.</param>
	/// <returns>Whether the connection was established; otherwise every method was refused.</returns>
	public async Task<bool> ConnectAsync(
		Func<SshAuthenticationRequest, SshMessage> answer,
		CancellationToken cancellationToken,
		params ISshClientAuthenticationMethod[] methods)
	{
		_serving = ServeAsync(answer, _stop.Token);
		Task<ISshConnection> connecting = _clientProvider.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = "server.example.com",
				UserName = "alice",
				HostTrust = new SshHostTrust { Verifier = Verifier },
				Credentials = new SshCredentialSet { Methods = methods },
			},
			cancellationToken).AsTask();
		await ((Task)connecting).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

		if (connecting.IsCompletedSuccessfully)
		{
			_opened.Add(await connecting);

			return true;
		}

		// A refusal of every method is what most tests expect; anything else is the fault of the test or the code.
		await Assert.ThrowsAsync<SshAuthenticationException>(() => connecting);

		return false;
	}

	public async ValueTask DisposeAsync()
	{
		await _stop.CancelAsync();
		await _serving.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

		foreach (IAsyncDisposable item in _opened)
		{
			await item.DisposeAsync();
		}

		await _clientProvider.DisposeAsync();
		await _serverProvider.DisposeAsync();
		_hostKey.Dispose();
		_stop.Dispose();
	}

	private async Task ServeAsync(Func<SshAuthenticationRequest, SshMessage> answer, CancellationToken cancellationToken)
	{
		SshServerTransportOptions options = new() { Registry = _serverProvider.GetRequiredService<ISshRegistry>(), HostKeys = [_hostKey] };
		SshTransport transport = await SshTransport.AcceptAsync(await _connector.AcceptAsync(cancellationToken), options, cancellationToken);
		_opened.Add(transport);
		await transport.AcceptServiceAsync(cancellationToken);
		bool accepted = false;

		while (!accepted)
		{
			SshMessage message = await transport.ReceiveAsync(cancellationToken);

			// A method can leave a token behind; only requests are answered.
			if (message.Number != GssNumbers.REQUEST)
			{
				continue;
			}

			SshAuthenticationRequest request = SshAuthenticationMessages.ParseRequest(message);
			Requests.Enqueue(request with { MethodFields = request.MethodFields.ToArray() });
			SshMessage reply = answer(request);
			accepted = reply.Number == SshMessageNumbers.USERAUTH_SUCCESS;
			await transport.SendAsync(reply, cancellationToken);
		}
	}
}
