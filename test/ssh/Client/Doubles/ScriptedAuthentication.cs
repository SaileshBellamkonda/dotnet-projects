// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.Ssh.Client.Authentication;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Client.Doubles;

/// <summary>
/// The client's authentication alone over one in-memory connection, without a client: a connected transport that is
/// handed to <see cref="SshClientAuthentication"/>, and a server that answers each message from a script.
/// </summary>
internal sealed class ScriptedAuthentication : IAsyncDisposable
{
	private readonly TestServer _server;
	private readonly ServiceProvider _provider;
	private SshTransport? _transport;
	private Task _serving = Task.CompletedTask;

	private ScriptedAuthentication(Action<ISshAlgorithmsBuilder>? algorithms)
	{
		_server = new TestServer(algorithms);
		ServiceCollection services = new();
		ISshBuilder builder = services.AddSsh();

		if (algorithms is not null)
		{
			builder.ConfigureAlgorithms(algorithms);
		}

		_provider = services.BuildServiceProvider();
	}

	/// <summary>Gets what the client's authentication came to.</summary>
	public Task Login { get; private set; } = Task.CompletedTask;

	/// <summary>Gets the methods of the requests the server read, in order.</summary>
	public ConcurrentQueue<string> Requests { get; } = new();

	/// <summary>Gets how the connection ended as the server saw it.</summary>
	public TaskCompletionSource<SshDisconnectedException> Ended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Connects and starts the authentication.</summary>
	/// <param name="answer">The replies to a request, or to <see langword="null"/> for a message of a method.</param>
	/// <param name="settings">What the client authenticates with.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe.</param>
	/// <param name="algorithms">Changes to the algorithms of both sides.</param>
	public static async Task<ScriptedAuthentication> StartAsync(
		Func<SshAuthenticationRequest?, IReadOnlyList<SshMessage>> answer,
		SshClientAuthenticationSettings settings,
		CancellationToken cancellationToken,
		Action<ISshAlgorithmsBuilder>? algorithms = null)
	{
		ScriptedAuthentication session = new(algorithms);
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		session._serving = session.ServeAsync(far, answer, cancellationToken);
		SshClientTransportOptions options = new()
		{
			Registry = session._provider.GetRequiredService<ISshRegistry>(),
			HostName = TestServer.HOST,
			HostKeyVerifier = new TrustingVerifier(),
		};
		session._transport = await SshTransport.ConnectAsync(near, options, cancellationToken);
		session.Login = new SshClientAuthentication(settings).RunAsync(session._transport, cancellationToken);

		return session;
	}

	public async ValueTask DisposeAsync()
	{
		if (_transport is not null)
		{
			await _transport.DisposeAsync();
		}

		await _serving;
		await _server.DisposeAsync();
		await _provider.DisposeAsync();
	}

	private async Task ServeAsync(
		ISshCarrier carrier,
		Func<SshAuthenticationRequest?, IReadOnlyList<SshMessage>> answer,
		CancellationToken cancellationToken)
	{
		try
		{
			SshTransport transport = await _server.AcceptTransportAsync(carrier, cancellationToken);
			await transport.AcceptServiceAsync(cancellationToken);

			while (true)
			{
				SshMessage message = await transport.ReceiveAsync(cancellationToken);
				SshAuthenticationRequest? request = message.Number == AuthenticationWire.REQUEST
					? SshAuthenticationMessages.ParseRequest(message)
					: null;

				if (request is not null)
				{
					Requests.Enqueue(request.MethodName);
				}

				foreach (SshMessage reply in answer(request))
				{
					await transport.SendAsync(reply, cancellationToken);
				}
			}
		}
		catch (SshDisconnectedException exception)
		{
			Ended.TrySetResult(exception);
		}
		catch (Exception exception) when (exception is SshException or OperationCanceledException)
		{
			Ended.TrySetException(exception);
		}
	}

	private sealed class TrustingVerifier : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
	}
}
