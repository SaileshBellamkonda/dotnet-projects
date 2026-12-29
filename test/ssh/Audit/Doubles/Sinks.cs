// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Ssh.Audit.Tests.Doubles;

/// <summary>A sink that keeps every event with its link.</summary>
internal sealed class RecordingSink(TimeSpan delay = default) : ISshAuditSink
{
	private readonly ConcurrentQueue<(SshAuditEvent Event, SshAuditChainLink? Chain)> _taken = new();

	public IReadOnlyList<SshAuditEvent> Events => [.. _taken.Select(static item => item.Event)];

	public IReadOnlyList<SshAuditRecord> Records => [.. _taken.Select(static item => new SshAuditRecord(item.Event, Assert.IsType<SshAuditChainLink>(item.Chain)))];

	public async ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
	{
		if (delay > TimeSpan.Zero)
		{
			await Task.Delay(delay, cancellationToken);
		}

		_taken.Enqueue((auditEvent, chain));
	}

	/// <summary>Waits until the events meet <paramref name="condition"/> and returns them.</summary>
	public async Task<IReadOnlyList<SshAuditEvent>> WaitAsync(Func<IReadOnlyList<SshAuditEvent>, bool> condition, CancellationToken cancellationToken)
	{
		IReadOnlyList<SshAuditEvent> events = Events;

		while (!condition(events))
		{
			await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken);
			events = Events;
		}

		return events;
	}

	public Task<IReadOnlyList<SshAuditEvent>> WaitForAsync(string type, CancellationToken cancellationToken) =>
		WaitAsync(events => events.Any(item => item.Type == type), cancellationToken);

	/// <summary>Everything an event holds, as one text to search.</summary>
	public static string Render(SshAuditEvent item)
	{
		StringBuilder text = new();
		text.AppendJoin('\n', item.Type, item.ConnectionId, item.UserName, item.RemoteEndPoint, item.LocalEndPoint, item.Method, item.KeyFingerprint, item.Action, item.Target, item.Algorithms);

		foreach ((string name, string value) in item.Properties)
		{
			text.Append('\n').Append(name).Append('=').Append(value);
		}

		return text.ToString();
	}
}

/// <summary>A sink that throws while it is told to.</summary>
internal sealed class FailingSink : ISshAuditSink
{
	public volatile bool Fail;

	/// <summary>Gets which events it throws for; all of them unless set.</summary>
	public Func<SshAuditEvent, bool> Of { get; init; } = static _ => true;

	public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default) =>
		Fail && Of(auditEvent) ? ValueTask.FromException(new IOException("The sink failed.")) : ValueTask.CompletedTask;
}

/// <summary>A sink that takes nothing until it is opened.</summary>
internal sealed class GatedSink : ISshAuditSink
{
	private readonly TaskCompletionSource _open = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private int _calls;

	public ConcurrentQueue<SshAuditEvent> Events { get; } = new();

	public int Calls => Volatile.Read(ref _calls);

	public void Open() => _open.TrySetResult();

	public async ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
	{
		Interlocked.Increment(ref _calls);
		await _open.Task.WaitAsync(cancellationToken);
		Events.Enqueue(auditEvent);
	}
}
