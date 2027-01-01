// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Testing;

/// <summary>A server that answers from a script, for tests of code that uses a client.</summary>
/// <remarks>
/// <para>
/// It has a host key of its own, made when it starts and kept in memory, which a client has to be told to trust. It is
/// reached in memory only and has no way to listen on an address. A user logs in with a password the script accepts
/// and runs the commands the script names, on a session channel. A command the script does not name is refused and
/// recorded; every other request and channel type is refused.
/// </para>
/// <para>
/// What starts the server can add to it, for example middleware, through the server builder. A command of the script
/// that such an addition refuses does not run and is not listed.
/// </para>
/// <para>
/// The script can be extended while the server runs. Entries for the same user or command replace earlier ones.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshFakeServer : IAsyncDisposable
{
	private const string OWNER = "GoldBull.Ssh.Testing";

	private readonly ConcurrentQueue<SshFakeAuthentication> _authentications = new();
	private readonly ConcurrentQueue<SshFakeCommand> _commands = new();
	private readonly ConcurrentDictionary<string, string> _passwords = new(StringComparer.Ordinal);
	private readonly ConcurrentDictionary<string, Answer> _answers = new(StringComparer.Ordinal);
	private readonly SshEcdsaPrivateKey _hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
	private readonly SshTestNetwork _network;
	private readonly ServiceProvider _provider;
	private readonly Lazy<Task> _disposal;

	private SshFakeServer(SshTestLinkOptions? link, Action<ISshServerBuilder>? configure)
	{
		_network = new SshTestNetwork(link);
		_disposal = new Lazy<Task>(CloseAsync);

		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer();
		builder.AddHostKey(OWNER, "fake", _hostKey);
		builder.UsePasswordVerifier(OWNER, new Passwords(this));
		builder.AddAuthorizationPolicy(OWNER, "script", new Script(this));
		builder.UseCommandHandler(OWNER, new Handler(this));
		builder.UseListener(OWNER, _network);
		configure?.Invoke(builder);
		_provider = services.BuildServiceProvider();
	}

	/// <summary>Gets the host key.</summary>
	/// <value>The public key of this instance.</value>
	public SshPublicKey HostKey => _hostKey.PublicKey;

	/// <summary>Gets what a client connects with.</summary>
	/// <value>The connector of the in-memory connections to this server.</value>
	public ISshCarrierConnector Connector => _network;

	/// <summary>Gets the authentication requests with a password so far.</summary>
	/// <value>A copy, in the order they came.</value>
	public IReadOnlyList<SshFakeAuthentication> Authentications => [.. _authentications];

	/// <summary>Gets the commands asked for so far.</summary>
	/// <value>A copy, in the order they came: the commands that started and the ones the script does not name.</value>
	public IReadOnlyList<SshFakeCommand> Commands => [.. _commands];

	/// <summary>Makes a server and starts it.</summary>
	/// <param name="link">How its connections treat the bytes; <see langword="null"/> for the defaults.</param>
	/// <param name="configure">Adds to the server after the script's own registrations; <see langword="null"/> adds nothing.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the server, which the caller disposes.</returns>
	public static async ValueTask<SshFakeServer> StartAsync(
		SshTestLinkOptions? link = null,
		Action<ISshServerBuilder>? configure = null,
		CancellationToken cancellationToken = default)
	{
		SshFakeServer server = new(link, configure);
		bool started = false;

		try
		{
			// What the start of a host does, without a host.
			server._provider.GetService<IStartupValidator>()?.Validate();

			foreach (IHostedService service in server._provider.GetServices<IHostedService>())
			{
				await service.StartAsync(cancellationToken).ConfigureAwait(false);
			}

			started = true;

			return server;
		}
		finally
		{
			if (!started)
			{
				await server.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	/// <summary>Accepts a user with a password.</summary>
	/// <param name="userName">The user.</param>
	/// <param name="password">The password.</param>
	/// <returns>This server.</returns>
	public SshFakeServer AcceptPassword(string userName, string password)
	{
		ArgumentException.ThrowIfNullOrEmpty(userName);
		ArgumentNullException.ThrowIfNull(password);
		_passwords[userName] = password;

		return this;
	}

	/// <summary>Answers a command.</summary>
	/// <param name="command">The command, matched exactly.</param>
	/// <param name="output">What it writes to its standard output, in UTF-8.</param>
	/// <param name="exitStatus">Its exit status.</param>
	/// <returns>This server.</returns>
	public SshFakeServer AnswerCommand(string command, string output, uint exitStatus = 0)
	{
		ArgumentNullException.ThrowIfNull(command);
		ArgumentNullException.ThrowIfNull(output);
		_answers[command] = new Answer(Encoding.UTF8.GetBytes(output), exitStatus);

		return this;
	}

	/// <summary>Starts a command and never ends it.</summary>
	/// <param name="command">The command, matched exactly.</param>
	/// <returns>This server.</returns>
	public SshFakeServer HoldCommand(string command)
	{
		ArgumentNullException.ThrowIfNull(command);
		_answers[command] = new Answer(Output: null, ExitStatus: 0);

		return this;
	}

	/// <summary>Closes every connection. Pending calls of a client fail with <see cref="SshException"/>.</summary>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
	public ValueTask DisposeAsync() => new(_disposal.Value);

	private async Task CloseAsync()
	{
		// A canceled token: the connections are closed at once, and no held command is waited for.
		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StopAsync(new CancellationToken(canceled: true)).ConfigureAwait(false);
		}

		await _provider.DisposeAsync().ConfigureAwait(false);
		await _network.DisposeAsync().ConfigureAwait(false);
		_hostKey.Dispose();
	}

	private sealed record Answer(byte[]? Output, uint ExitStatus);

	private sealed class Passwords(SshFakeServer server) : ISshPasswordVerifier
	{
		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default)
		{
			bool accepted = server._passwords.TryGetValue(attempt.UserName, out string? password) && attempt.Password.Span.SequenceEqual(password);

			server._authentications.Enqueue(new SshFakeAuthentication { UserName = attempt.UserName, Method = "password", Accepted = accepted });

			return ValueTask.FromResult(new SshPasswordVerification { Status = accepted ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected });
		}

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });
	}

	// Allows a login, a session channel and a command of the script. It grants nothing else, so the rest is refused.
	private sealed class Script(SshFakeServer server) : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default)
		{
			bool allowed = request switch
			{
				{ Kind: SshAuthorizationKind.Login } => true,
				{ Kind: SshAuthorizationKind.ChannelOpen, ChannelType: "session" } => true,
				{ Kind: SshAuthorizationKind.ChannelRequest, ChannelType: "session", RequestName: "exec", Target: { } command } => Expects(request.User.UserName, command),
				_ => false,
			};

			return ValueTask.FromResult(allowed ? SshAuthorizationDecision.Allow : SshAuthorizationDecision.Abstain);
		}

		// A command of the script is recorded when it starts: what runs after this policy can still refuse it.
		private bool Expects(string userName, string command)
		{
			bool expected = server._answers.ContainsKey(command);

			if (!expected)
			{
				server._commands.Enqueue(new SshFakeCommand { UserName = userName, Command = command, Expected = false });
			}

			return expected;
		}
	}

	private sealed class Handler(SshFakeServer server) : ISshCommandHandler
	{
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program it is given.")]
		public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken = default)
		{
			server._commands.Enqueue(new SshFakeCommand { UserName = session.User.UserName, Command = command, Expected = true });

			return ValueTask.FromResult<ISshSessionProgram>(new Program(session.Channel, server._answers[command], cancellationToken));
		}
	}

	private sealed class Program : ISshSessionProgram
	{
		private readonly TaskCompletionSource<SshSessionExit> _held = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Program(ISshChannel channel, Answer answer, CancellationToken cancellationToken) =>
			Completion = answer.Output is { } output ? RunAsync(channel, output, answer.ExitStatus, cancellationToken) : _held.Task;

		public Task<SshSessionExit> Completion { get; }

		public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		// Canceled, not completed: a held command has no exit status to report, also while the server closes.
		public ValueTask DisposeAsync()
		{
			_ = _held.TrySetCanceled();

			return ValueTask.CompletedTask;
		}

		private static async Task<SshSessionExit> RunAsync(ISshChannel channel, byte[] output, uint exitStatus, CancellationToken cancellationToken)
		{
			await channel.Stream.WriteAsync(output, cancellationToken).ConfigureAwait(false);

			return new SshSessionExit { ExitStatus = exitStatus };
		}
	}
}
