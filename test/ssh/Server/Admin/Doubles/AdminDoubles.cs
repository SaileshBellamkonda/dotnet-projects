// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Admin.Doubles;

/// <summary>Serves in-memory carriers, and connects clients to them.</summary>
internal sealed class Listener : ISshServerListener, ISshServerListenerFactory, ISshCarrierConnector
{
	private readonly Channel<InMemoryCarrier> _queue = System.Threading.Channels.Channel.CreateUnbounded<InMemoryCarrier>();
	private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public EndPoint? LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 22);

	/// <summary>Gets a task that completes when the server stopped listening.</summary>
	public Task Disposed => _disposed.Task;

	public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult<ISshServerListener>(this);

	public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			return await _queue.Reader.ReadAsync(cancellationToken);
		}
		catch (ChannelClosedException)
		{
			throw new ObjectDisposedException(nameof(Listener));
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server owns its end and the client the other.")]
	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair(
			clientEndPoint: new IPEndPoint(IPAddress.Parse("192.0.2.7"), 50000),
			serverEndPoint: LocalEndPoint);

		if (!_queue.Writer.TryWrite(server))
		{
			throw new IOException("Connection refused.");
		}

		return ValueTask.FromResult<ISshCarrier>(client);
	}

	// As a socket that closes, it resets the connections that were never accepted.
	public async ValueTask DisposeAsync()
	{
		_queue.Writer.TryComplete();

		while (_queue.Reader.TryRead(out InMemoryCarrier? waiting))
		{
			await waiting.DisposeAsync();
		}

		_disposed.TrySetResult();
	}
}

internal sealed class AnyUserPassword(string password) : ISshPasswordVerifier
{
	private readonly string _password = password;

	public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new SshPasswordVerification
		{
			Status = attempt.Password.Span.SequenceEqual(_password) ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected,
		});

	public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });
}

internal sealed class Policy(Func<SshAuthorizationRequest, bool>? denies) : ISshAuthorizationPolicy
{
	private readonly Func<SshAuthorizationRequest, bool>? _denies = denies;

	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(_denies?.Invoke(request) == true ? SshAuthorizationDecision.Deny : SshAuthorizationDecision.Allow);
}

/// <summary>Gives the password, after <paramref name="gate"/> when there is one.</summary>
internal sealed class FixedPassword(string password, Task? gate = null) : ISshPasswordProvider
{
	private readonly string _password = password;
	private readonly Task? _gate = gate;
	private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public Task Asked => _asked.Task;

	public async ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default)
	{
		_asked.TrySetResult();

		if (_gate is not null)
		{
			await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		}

		return _password.ToCharArray();
	}

	public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<char[]?>(null);
}

internal sealed class TrustedHost(SshKnownHost entry) : ISshKnownHostStore
{
	private readonly SshKnownHost _entry = entry;

	public ValueTask<IReadOnlyList<SshKnownHost>> FindAsync(string hostName, int port, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<IReadOnlyList<SshKnownHost>>([_entry]);

	public ValueTask AddAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public ValueTask<bool> RemoveAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public ValueTask<bool> ReplaceAsync(SshKnownHost current, SshKnownHost replacement, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();
}

/// <summary>Allows the one administrator <c>ops</c>.</summary>
internal sealed class OnlyOps : ISshAdministrationAuthorizer
{
	public ValueTask<bool> AuthorizeAsync(SshAdministrationRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(request.Principal.Name == "ops");
}

/// <summary>Lets <c>ops</c> watch the users of <see cref="Watchable"/>.</summary>
internal sealed class WatchRules : ISshSessionWatchPolicy
{
	public ConcurrentDictionary<string, bool> Watchable { get; } = new(StringComparer.Ordinal) { ["alice"] = true };

	public bool TellUser { get; set; } = true;

	public ValueTask<SshSessionWatchDecision> DecideAsync(SshAdminPrincipal principal, SshServerConnectionInfo session, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new SshSessionWatchDecision
		{
			Allowed = Watchable.ContainsKey(session.User?.UserName ?? string.Empty),
			TellUser = TellUser,
		});
}

internal sealed class RecordingSink : ISshAuditSink
{
	private readonly ConcurrentQueue<SshAuditEvent> _events = new();

	/// <summary>Gets the administration events so far, in their order.</summary>
	public IReadOnlyList<SshAuditEvent> Administration => [.. _events.Where(static item => item.Type == SshAuditEventTypes.ADMINISTRATION)];

	/// <summary>Gets or sets whether the sink takes nothing.</summary>
	public bool Fail { get; set; }

	/// <summary>Gets or sets what runs while an event is written, before the write ends.</summary>
	public Action<SshAuditEvent>? Writing { get; set; }

	public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
	{
		if (Fail)
		{
			return ValueTask.FromException(new IOException("The sink failed."));
		}

		_events.Enqueue(auditEvent);
		Writing?.Invoke(auditEvent);

		return ValueTask.CompletedTask;
	}

	public async Task<IReadOnlyList<SshAuditEvent>> WaitForAsync(int count, CancellationToken cancellationToken)
	{
		while (Administration.Count < count)
		{
			await Task.Delay(10, cancellationToken);
		}

		return Administration;
	}
}

internal sealed class Transport(string name, bool suppliesPrincipal) : ISshAdministrationTransport
{
	public string Name { get; } = name;

	public bool SuppliesPrincipal { get; } = suppliesPrincipal;

	public bool Started { get; private set; }

	public ValueTask StartAsync(ISshServerAdministration administration, CancellationToken cancellationToken = default)
	{
		Started = true;

		return ValueTask.CompletedTask;
	}

	public ValueTask StopAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
}
