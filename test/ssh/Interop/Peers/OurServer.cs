// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Diagnostics.Metrics;
using System.Net;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Protocol.Keys;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Interop.Peers;

/// <summary>The server library listening for the OpenSSH client in the container.</summary>
/// <remarks>
/// <para>
/// It listens on every address of this machine on a port the system picks, because a container reaches the machine
/// through a bridge. It lets in only what was made for the run, and it runs no program: every command is answered by
/// this class.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class OurServer : IAsyncDisposable, ISshCommandHandler, ISshPublicKeyVerifier, ISshPasswordVerifier, ISshInteractiveAuthenticator, ISshAuthorizationPolicy, ISshForwardingPolicy, ISshPathPolicy
{
	/// <summary>Copies what it reads to what it writes.</summary>
	public const string COPY = "copy";

	/// <summary>Writes one line to each output and ends with <see cref="REPORT_STATUS"/>.</summary>
	public const string REPORT = "report";

	/// <summary>Ends by the signal <c>TERM</c>.</summary>
	public const string SIGNAL = "signal";

	/// <summary>Writes the type of the terminal.</summary>
	public const string TERMINAL = "terminal";

	/// <summary>Gives the test the address of the forwarded agent and stays until the test is done with it.</summary>
	public const string AGENT = "agent";

	/// <summary>The exit status of <see cref="REPORT"/>.</summary>
	public const int REPORT_STATUS = 7;

	private readonly ServiceProvider _provider;
	private readonly MeterListener _meter = new();
	private readonly ConcurrentQueue<SshPublicKey> _allowed = new();
	private readonly Listener _listener = new();
	private readonly ISshPrivateKey[] _hostKeys;
	private int _keyExchanges;

	private OurServer(Action<ISshServerBuilder>? configure)
	{
		_hostKeys =
		[
			SshEcdsaKeyType.NistP256.Generate(),
			SshEcdsaKeyType.NistP384.Generate(),
			SshEcdsaKeyType.NistP521.Generate(),
			InteropAlgorithms.NewRsaKey(),
			InteropAlgorithms.NewEd25519Key(),
		];

		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer();
		builder.ConfigureAlgorithms(InteropAlgorithms.AddAll);
		builder.UseListener(InteropAlgorithms.OWNER, _listener);

		for (int i = 0; i < _hostKeys.Length; i++)
		{
			builder.AddHostKey(InteropAlgorithms.OWNER, $"key{i}", _hostKeys[i]);
		}

		builder.UsePublicKeyVerifier(InteropAlgorithms.OWNER, this);
		builder.UsePasswordVerifier(InteropAlgorithms.OWNER, this);
		builder.UseInteractiveAuthenticator(InteropAlgorithms.OWNER, this);
		builder.AddAuthorizationPolicy(InteropAlgorithms.OWNER, "interop", this);
		builder.AddPathPolicy(InteropAlgorithms.OWNER, "interop", this);
		builder.ConfigureForwarding(forwarding => forwarding.AddForwardingPolicy(InteropAlgorithms.OWNER, "interop", this));
		builder.UseCommandHandler(InteropAlgorithms.OWNER, this);
		configure?.Invoke(builder);
		_provider = services.BuildServiceProvider();
	}

	/// <summary>Gets the address of the agent a client forwarded, once <see cref="AGENT"/> has run.</summary>
	public TaskCompletionSource<string?> AgentAddress { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Gets what ends <see cref="AGENT"/>.</summary>
	public TaskCompletionSource AgentDone { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Gets the port it listens on.</summary>
	public int Port => _listener.Port;

	/// <summary>Gets the public halves of its host keys.</summary>
	public IEnumerable<SshPublicKey> HostKeys => _hostKeys.Select(static key => key.PublicKey);

	/// <summary>Gets the password, and the answer to the one question, of this run.</summary>
	public string Password { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

	/// <summary>Gets the commands that were run, each with the session that asked.</summary>
	public ConcurrentQueue<(string Command, ISshServerSession Session)> Commands { get; } = new();

	/// <summary>Gets the connections of the client, which keep the bytes it sent.</summary>
	public ConcurrentQueue<TappedCarrier> Carriers => _listener.Carriers;

	/// <summary>Gets the number of key exchanges that completed, the first one of each connection included.</summary>
	public int KeyExchanges => Volatile.Read(ref _keyExchanges);

	/// <summary>Starts a server.</summary>
	/// <param name="configure">What a test changes.</param>
	/// <param name="cancellationToken">A token that cancels the start.</param>
	/// <returns>The listening server.</returns>
	public static async Task<OurServer> StartAsync(Action<ISshServerBuilder>? configure, CancellationToken cancellationToken)
	{
		OurServer server = new(configure);

		// The counter is the one thing that says a later key exchange happened on a server. The tests of the collection
		// run one after another, so no other server adds to it meanwhile.
		server._meter.InstrumentPublished = static (instrument, listener) =>
		{
			if (instrument.Meter.Name == "GoldBull.Ssh.Server" && instrument.Name == "ssh.server.key_exchanges")
			{
				listener.EnableMeasurementEvents(instrument);
			}
		};
		server._meter.SetMeasurementEventCallback<long>((_, value, _, _) => Interlocked.Add(ref server._keyExchanges, (int)value));
		server._meter.Start();
		server._provider.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in server._provider.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken);
		}

		await server._listener.Listening.WaitAsync(cancellationToken);

		return server;
	}

	/// <summary>Lets a public key in.</summary>
	/// <param name="key">The key.</param>
	public void Allow(SshPublicKey key) => _allowed.Enqueue(key);

	public async ValueTask DisposeAsync()
	{
		AgentDone.TrySetResult();

		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StopAsync(new CancellationToken(canceled: true));
		}

		await _provider.DisposeAsync();
		_meter.Dispose();

		foreach (ISshPrivateKey key in _hostKeys)
		{
			key.Dispose();
		}
	}

	ValueTask<SshPublicKeyVerification> ISshPublicKeyVerifier.VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken) =>
		ValueTask.FromResult(new SshPublicKeyVerification
		{
			Accepted = attempt.UserName == OpenSsh.OpenSshServerFixture.USER_NAME
				&& _allowed.Any(key => key.Blob.Span.SequenceEqual(attempt.PublicKey.Blob.Span)),
		});

	ValueTask<SshPasswordVerification> ISshPasswordVerifier.VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken) =>
		ValueTask.FromResult(new SshPasswordVerification
		{
			Status = attempt.UserName == OpenSsh.OpenSshServerFixture.USER_NAME && attempt.Password.Span.SequenceEqual(Password)
				? SshPasswordStatus.Accepted
				: SshPasswordStatus.Rejected,
		});

	// The password of a run never expires, so there is no change to take.
	ValueTask<SshPasswordVerification> ISshPasswordVerifier.ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken) =>
		ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });

	async ValueTask<bool> ISshInteractiveAuthenticator.AuthenticateAsync(ISshInteractiveConversation conversation, CancellationToken cancellationToken)
	{
		IReadOnlyList<char[]> answers = await conversation.AskAsync(
			new SshPromptRound { Prompts = [new SshPrompt("Code: ", Echo: false)] },
			cancellationToken);

		return conversation.UserName == OpenSsh.OpenSshServerFixture.USER_NAME && answers is [char[] answer] && answer.AsSpan().SequenceEqual(Password);
	}

	ValueTask<SshAuthorizationDecision> ISshAuthorizationPolicy.AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken) =>
		ValueTask.FromResult(SshAuthorizationDecision.Allow);

	// Forwarding and file paths are refused unless a policy grants them; the tests grant what their one user asks for.
	ValueTask<SshForwardingDecision> ISshForwardingPolicy.AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken) =>
		ValueTask.FromResult(SshForwardingDecision.Allow);

	ValueTask<SshAuthorizationDecision> ISshPathPolicy.AuthorizeAsync(SshPathRequest request, CancellationToken cancellationToken) =>
		ValueTask.FromResult(SshAuthorizationDecision.Allow);

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program it is given.")]
	ValueTask<ISshSessionProgram> ISshCommandHandler.StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken)
	{
		Commands.Enqueue((command, session));

		return ValueTask.FromResult<ISshSessionProgram>(new Program(this, session, command));
	}

	private sealed class Program : ISshSessionProgram
	{
		public Program(OurServer server, ISshServerSession session, string command) => Completion = RunAsync(server, session, command);

		public Task<SshSessionExit> Completion { get; }

		public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;

		private static async Task<SshSessionExit> RunAsync(OurServer server, ISshServerSession session, string command)
		{
			await Task.Yield();
			Stream output = session.Channel.Stream;
			SshSessionExit exit = new() { ExitStatus = 0 };

			switch (command)
			{
				case COPY:
					await output.CopyToAsync(output);

					break;
				case REPORT:
					await output.WriteAsync("out\n"u8.ToArray());
					await session.Channel.GetExtendedDataStream(1).WriteAsync("err\n"u8.ToArray());
					exit = new SshSessionExit { ExitStatus = REPORT_STATUS };

					break;
				case SIGNAL:
					exit = new SshSessionExit { SignalName = "TERM" };

					break;
				case AGENT:
					server.AgentAddress.TrySetResult(session.Channel.GetAgentAddress());
					await server.AgentDone.Task;

					break;
				case TERMINAL:
					await output.WriteAsync(Encoding.UTF8.GetBytes(session.Terminal?.Type ?? "none"));

					break;
				default:
					exit = new SshSessionExit { ExitStatus = 127 };

					break;
			}

			await session.Channel.CompleteWritesAsync();

			return exit;
		}
	}

	private sealed class Listener : ISshServerListenerFactory
	{
		private readonly TaskCompletionSource _listening = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task Listening => _listening.Task;

		public int Port { get; private set; }

		public ConcurrentQueue<TappedCarrier> Carriers { get; } = new();

		public async ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default)
		{
			ISshServerListener tcp = await new SshTcpServerListenerFactory(new SshServerListenOptions { Port = 0 }).ListenAsync(cancellationToken);
			Port = ((IPEndPoint)tcp.LocalEndPoint!).Port;
			_listening.TrySetResult();

			return new Tapping(tcp, Carriers);
		}

		private sealed class Tapping(ISshServerListener tcp, ConcurrentQueue<TappedCarrier> carriers) : ISshServerListener
		{
			public EndPoint? LocalEndPoint => tcp.LocalEndPoint;

			public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
			{
				TappedCarrier carrier = new(await tcp.AcceptAsync(cancellationToken));
				carriers.Enqueue(carrier);

				return carrier;
			}

			public ValueTask DisposeAsync() => tcp.DisposeAsync();
		}
	}
}
