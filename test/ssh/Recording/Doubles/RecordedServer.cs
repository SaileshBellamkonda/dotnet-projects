// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Threading.Channels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Recording.Doubles;

/// <summary>
/// A server with session recording, whose shells the test drives: it writes their output, reads their input and ends
/// them.
/// </summary>
internal sealed class RecordedServer : ISshServerListenerFactory, ISshShellHandler, ISshCommandHandler, ISshAuditSink, IAsyncDisposable
{
	public const string OWNER = "tests";
	public const string PASSWORD = "correct-horse";

	private readonly Channel<InMemoryCarrier> _queue = System.Threading.Channels.Channel.CreateUnbounded<InMemoryCarrier>();
	private readonly Channel<Shell> _shells = System.Threading.Channels.Channel.CreateUnbounded<Shell>();
	private readonly SshEcdsaPrivateKey _hostKey;
	private readonly ServiceProvider _provider;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	public RecordedServer(Action<SshRecordingOptions>? recording, TimeProvider? timeProvider = null, ILoggerFactory? logs = null, Action<ISshServerBuilder>? configure = null)
	{
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));

		ServiceCollection services = new();

		if (timeProvider is not null)
		{
			services.AddSingleton(timeProvider);
		}

		if (logs is not null)
		{
			services.AddSingleton(logs);
		}

		ISshServerBuilder builder = services.AddSshServer();
		builder.UseListener(OWNER, this);
		builder.UsePasswordVerifier(OWNER, new AnyUserPassword());
		builder.AddAuthorizationPolicy(OWNER, "test", new AllowEverything());
		builder.AddHostKey(OWNER, "test", _hostKey);
		builder.UseShellHandler(OWNER, this);
		builder.UseCommandHandler(OWNER, this);
		builder.ConfigureObservability(observability => observability.AddSessionRecording(OWNER, recording));
		builder.ConfigureGovernance(governance => governance.AddAuditSink(OWNER, "recording", this));
		configure?.Invoke(builder);
		_provider = services.BuildServiceProvider();
	}

	public EndPoint? LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 22);

	public ConcurrentQueue<SshAuditEvent> Events { get; } = new();

	public static async Task<RecordedServer> StartAsync(Action<SshRecordingOptions>? recording, CancellationToken cancellationToken, TimeProvider? timeProvider = null, ILoggerFactory? logs = null)
	{
		RecordedServer server = new(recording, timeProvider, logs);
		await server.StartServicesAsync(cancellationToken);

		return server;
	}

	/// <summary>Validates the configuration and starts what the server registered, as a generic host does.</summary>
	public async Task StartServicesAsync(CancellationToken cancellationToken)
	{
		_provider.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedLifecycleService service in _provider.GetServices<IHostedService>().OfType<IHostedLifecycleService>())
		{
			await service.StartingAsync(cancellationToken);
		}

		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken);
		}
	}

	/// <summary>Returns the client end of a new connection.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server owns its end and the caller the other.")]
	public InMemoryCarrier Connect()
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair(
			clientEndPoint: new IPEndPoint(IPAddress.Parse("192.0.2.7"), 50000),
			serverEndPoint: LocalEndPoint);
		_queue.Writer.TryWrite(server);

		return client;
	}

	/// <summary>Returns the next shell the server starts.</summary>
	public ValueTask<Shell> NextShellAsync(CancellationToken cancellationToken) => _shells.Reader.ReadAsync(cancellationToken);

	// Not the server itself: a server that stops disposes its listener.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the listener it is given.")]
	public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<ISshServerListener>(new Listener(_queue, LocalEndPoint));

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program it is given.")]
	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, CancellationToken cancellationToken = default)
	{
		Shell shell = new(session);
		_shells.Writer.TryWrite(shell);

		return ValueTask.FromResult<ISshSessionProgram>(shell);
	}

	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken = default) =>
		StartAsync(session, cancellationToken);

	public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
	{
		Events.Enqueue(auditEvent);

		return ValueTask.CompletedTask;
	}

	public async ValueTask DisposeAsync()
	{
		try
		{
			foreach (IHostedService service in _provider.GetServices<IHostedService>())
			{
				await service.StopAsync(new CancellationToken(canceled: true));
			}
		}
		finally
		{
			await _provider.DisposeAsync();
			_queue.Writer.TryComplete();
			_hostKey.Dispose();
		}
	}

	/// <summary>A shell that does what the test says.</summary>
	internal sealed class Shell : ISshSessionProgram
	{
		private readonly TaskCompletionSource<SshSessionExit> _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly ISshServerSession _session;

		public Shell(ISshServerSession session)
		{
			_session = session;
			session.ReportEcho(() => Echoes);
		}

		public Stream Stream => _session.Channel.Stream;

		public Stream Errors => _session.Channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR);

		/// <summary>Gets or sets a value that indicates whether the terminal echoes what is typed.</summary>
		public bool Echoes { get; set; } = true;

		/// <summary>Gets the last size the program was told of.</summary>
		public SshTerminalSize Size { get; private set; }

		public Task<SshSessionExit> Completion => _exit.Task;

		public void Exit(uint status) => _exit.TrySetResult(new SshSessionExit { ExitStatus = status });

		public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default)
		{
			Size = size;

			return ValueTask.CompletedTask;
		}

		public ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask DisposeAsync()
		{
			_exit.TrySetCanceled();

			return ValueTask.CompletedTask;
		}
	}

	private sealed class Listener(Channel<InMemoryCarrier> queue, EndPoint? localEndPoint) : ISshServerListener
	{
		public EndPoint? LocalEndPoint => localEndPoint;

		public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
		{
			try
			{
				return await queue.Reader.ReadAsync(cancellationToken);
			}
			catch (ChannelClosedException)
			{
				throw new ObjectDisposedException(nameof(Listener));
			}
		}

		public ValueTask DisposeAsync()
		{
			queue.Writer.TryComplete();

			return ValueTask.CompletedTask;
		}
	}

	private sealed class AnyUserPassword : ISshPasswordVerifier
	{
		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification
			{
				Status = attempt.Password.Span.SequenceEqual(PASSWORD) ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected,
			});

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });
	}

	private sealed class AllowEverything : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshAuthorizationDecision.Allow);
	}
}
