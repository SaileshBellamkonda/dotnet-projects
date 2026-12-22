// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Handlers;
using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Resume.Doubles;

/// <summary>What a test changes of a server.</summary>
internal sealed record ServerSettings
{
	public bool Resume { get; init; } = true;

	public Action<SshResumeOptions>? Options { get; init; }

	public Action<ISshServerBuilder>? Server { get; init; }

	public TimeProvider? TimeProvider { get; init; }
}

/// <summary>A server with resume whose programs the test drives.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
internal sealed class ResumeServer : ISshServerListener, ISshServerListenerFactory, ISshPasswordVerifier, ISshAuthorizationPolicy, ISshForwardingPolicy,
	ISshShellHandler, ISshCommandHandler, ISshAuditSink, IAsyncDisposable
{
	public const string OWNER = "tests";
	public const string PASSWORD = "correct-horse";

	private readonly Channel<ISshCarrier> _queue = System.Threading.Channels.Channel.CreateUnbounded<ISshCarrier>();
	private readonly Channel<ResumeProgram> _started = System.Threading.Channels.Channel.CreateUnbounded<ResumeProgram>();
	private readonly ServiceProvider _provider;
	private int _authentications;

	private ResumeServer(ISshSigner hostKey, ServerSettings settings)
	{
		ServiceCollection services = new();

		if (settings.TimeProvider is not null)
		{
			services.AddSingleton(settings.TimeProvider);
		}

		ISshServerBuilder server = services.AddSshServer();
		server.UseListener(OWNER, this);
		server.UsePasswordVerifier(OWNER, this);
		server.AddAuthorizationPolicy(OWNER, "test", this);
		server.AddHostKey(OWNER, "test", hostKey);
		server.UseShellHandler(OWNER, this);
		server.UseCommandHandler(OWNER, this);
		server.ConfigureForwarding(forwarding =>
		{
			forwarding.AddTcpForwarding(OWNER);
			forwarding.AddForwardingPolicy(OWNER, "test", this);
		});
		server.ConfigureGovernance(governance => governance.AddAuditSink(OWNER, "test", this));

		if (settings.Resume)
		{
			server.AddSessionResume(OWNER, settings.Options);
		}

		settings.Server?.Invoke(server);
		_provider = services.BuildServiceProvider();
	}

	public EndPoint? LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 22);

	/// <summary>Gets or sets which requests are denied from now on.</summary>
	public Func<SshAuthorizationRequest, bool>? Denies { get; set; }

	public ConcurrentQueue<ResumeProgram> Programs { get; } = new();

	public ConcurrentQueue<SshAuditEvent> Events { get; } = new();

	public int Authentications => Volatile.Read(ref _authentications);

	public ISshServerConnections Connections => _provider.GetRequiredService<ISshServerConnections>();

	public static async Task<ResumeServer> StartAsync(ISshSigner hostKey, ServerSettings settings, CancellationToken cancellationToken)
	{
		ResumeServer server = new(hostKey, settings);
		server._provider.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in server._provider.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken);
		}

		return server;
	}

	public void Serve(ISshCarrier carrier) => _queue.Writer.TryWrite(carrier);

	/// <summary>Gets the next program the server started.</summary>
	public ValueTask<ResumeProgram> NextProgramAsync(CancellationToken cancellationToken) => _started.Reader.ReadAsync(cancellationToken);

	/// <summary>Waits until <paramref name="count"/> connections are held for a resume.</summary>
	public async Task UntilHeldAsync(int count, CancellationToken cancellationToken)
	{
		while (Connections.List().Count(static entry => entry.Held) != count)
		{
			await Task.Delay(10, cancellationToken);
		}
	}

	public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult<ISshServerListener>(this);

	public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			return await _queue.Reader.ReadAsync(cancellationToken);
		}
		catch (ChannelClosedException)
		{
			throw new ObjectDisposedException(nameof(ResumeServer));
		}
	}

	public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default)
	{
		Interlocked.Increment(ref _authentications);

		return ValueTask.FromResult(new SshPasswordVerification
		{
			Status = attempt.Password.Span.SequenceEqual(PASSWORD) ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected,
		});
	}

	public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });

	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(Denies?.Invoke(request) == true ? SshAuthorizationDecision.Deny : SshAuthorizationDecision.Allow);

	public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(SshForwardingDecision.Allow);

	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, CancellationToken cancellationToken = default) => Start(session);

	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken = default) => Start(session);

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
			_queue.Writer.TryComplete();
			await _provider.DisposeAsync();
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program it is given.")]
	private ValueTask<ISshSessionProgram> Start(ISshServerSession session)
	{
		ResumeProgram program = new(session);
		Programs.Enqueue(program);
		_started.Writer.TryWrite(program);

		return ValueTask.FromResult<ISshSessionProgram>(program);
	}
}

/// <summary>One program of a session, which runs until it is disposed.</summary>
internal sealed class ResumeProgram(ISshServerSession session) : ISshSessionProgram
{
	private readonly TaskCompletionSource<SshSessionExit> _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly ISshServerSession _session = session;

	public Task<SshSessionExit> Completion => _exit.Task;

	public Task Disposed => _disposed.Task;

	public ISshChannel Channel => _session.Channel;

	public Stream Stream => _session.Channel.Stream;

	public async Task WriteAsync(string text, CancellationToken cancellationToken)
	{
		await Stream.WriteAsync(Encoding.UTF8.GetBytes(text), cancellationToken);
		await Stream.FlushAsync(cancellationToken);
	}

	public void End() => _exit.TrySetResult(new SshSessionExit { ExitStatus = 0 });

	public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

	public ValueTask DisposeAsync()
	{
		_exit.TrySetCanceled();
		_disposed.TrySetResult();

		return ValueTask.CompletedTask;
	}
}
