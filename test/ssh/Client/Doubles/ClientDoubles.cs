// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Client.Doubles;

/// <summary>A password method as a consumer would supply one (RFC 4252 section 8).</summary>
internal sealed class PasswordMethod(
	string password,
	SshTransportProtections required = SshTransportProtections.Confidentiality | SshTransportProtections.Integrity) : ISshClientAuthenticationMethod
{
	public string Name => "password";

	public SshTransportProtections RequiredProtection => required;

	public IReadOnlyList<SshMessageDeclaration> Messages => [];

	public async ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default)
	{
		await context.SendRequestAsync(new PeerDataWriter().WriteBoolean(false).WriteString(password).ToArray(), cancellationToken);
		await context.ReceiveAsync(cancellationToken);
	}
}

/// <summary>A known-hosts store in memory.</summary>
internal sealed class MemoryKnownHostStore(params SshKnownHost[] entries) : ISshKnownHostStore
{
	private readonly List<SshKnownHost> _entries = [.. entries];

	public ValueTask<IReadOnlyList<SshKnownHost>> FindAsync(string hostName, int port, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<IReadOnlyList<SshKnownHost>>([.. _entries.Where(entry => entry.HostName == hostName && entry.Port == port)]);

	public ValueTask AddAsync(SshKnownHost entry, CancellationToken cancellationToken = default)
	{
		_entries.Add(entry);

		return ValueTask.CompletedTask;
	}

	public ValueTask<bool> RemoveAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => ValueTask.FromResult(_entries.Remove(entry));

	public ValueTask<bool> ReplaceAsync(SshKnownHost current, SshKnownHost replacement, CancellationToken cancellationToken = default)
	{
		bool removed = _entries.Remove(current);

		if (removed)
		{
			_entries.Add(replacement);
		}

		return ValueTask.FromResult(removed);
	}
}

/// <summary>A policy that accepts every unknown key and counts how often it was asked.</summary>
internal sealed class AcceptingUnknownKeys : ISshUnknownHostKeyPolicy
{
	private int _calls;

	public int Calls => Volatile.Read(ref _calls);

	public ValueTask<bool> AcceptAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
	{
		Interlocked.Increment(ref _calls);

		return ValueTask.FromResult(true);
	}
}

/// <summary>A connector to an address where nothing listens.</summary>
internal sealed class RefusingConnector : ISshCarrierConnector
{
	private int _attempts;

	public int Attempts => Volatile.Read(ref _attempts);

	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		Interlocked.Increment(ref _attempts);

		return ValueTask.FromException<ISshCarrier>(new SshCarrierException("Nothing listens."));
	}
}

/// <summary>A connector whose connect never finishes until it is cancelled.</summary>
internal sealed class SilentConnector : ISshCarrierConnector
{
	private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public Task Started => _started.Task;

	public async ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		_started.TrySetResult();
		await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);

		throw new SshCarrierException("Nothing answered.");
	}
}
