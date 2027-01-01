// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Ssh.ThirdPartyExtension;

/// <summary>
/// Keeps the last audit events in memory. It queues and returns, so it never holds a session up.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Constants of this repository are upper case.")]
public sealed class SampleAuditSink : ISshAuditSink
{
	private const int CAPACITY = 1000;

	private readonly ConcurrentQueue<SshAuditEvent> _events = new();

	/// <summary>Gets the events that are kept.</summary>
	/// <value>The oldest first; a copy.</value>
	public IReadOnlyList<SshAuditEvent> Events => [.. _events];

	/// <inheritdoc/>
	public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(auditEvent);

		_events.Enqueue(auditEvent);
		while (_events.Count > CAPACITY)
		{
			_events.TryDequeue(out _);
		}

		return ValueTask.CompletedTask;
	}
}
