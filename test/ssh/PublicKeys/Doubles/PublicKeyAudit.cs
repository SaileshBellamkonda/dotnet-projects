// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Ssh.PublicKeys.Doubles;

/// <summary>Keeps the events of the subsystem, and refuses them when a test says so.</summary>
internal sealed class KeyAuditRecorder : ISshAuditRecorder
{
	private readonly ConcurrentQueue<SshAuditEvent> _events = new();

	/// <summary>Whether an event of the subsystem cannot be taken. Those of the connection always are.</summary>
	public bool Refuses { get; set; }

	public IReadOnlyList<SshAuditEvent> Keys => [.. _events.Where(static item => item.Type == SshAuditEventTypes.AUTHORIZED_KEY)];

	public ValueTask<bool> RecordAsync(SshAuditEvent auditEvent, CancellationToken cancellationToken = default)
	{
		_events.Enqueue(auditEvent);

		return ValueTask.FromResult(!Refuses || auditEvent.Type != SshAuditEventTypes.AUTHORIZED_KEY);
	}
}

/// <summary>A store that reads and cannot write.</summary>
internal sealed class ReadOnlyKeyStore : ISshAuthorizedKeyStore
{
	public ValueTask<IReadOnlyList<SshAuthorizedKey>> FindAsync(string userName, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<IReadOnlyList<SshAuthorizedKey>>([]);

	public ValueTask AddAsync(string userName, SshAuthorizedKey key, CancellationToken cancellationToken = default) =>
		throw new IOException("The store is read-only.");

	public ValueTask<bool> RemoveAsync(string userName, SshPublicKey publicKey, CancellationToken cancellationToken = default) =>
		throw new IOException("The store is read-only.");
}
