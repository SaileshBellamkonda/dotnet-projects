// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Text;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Server.Handlers;

namespace GoldBull.Ssh.AuditAndRecording;

/// <summary>
/// A shell of one line: it prompts, reads what is typed and answers.
/// </summary>
internal sealed class OneLineShell : ISshShellHandler
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program it is given.")]
	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<ISshSessionProgram>(new SampleProgram(async stopped =>
		{
			Stream channel = session.Channel.Stream;
			await channel.WriteAsync("$ "u8.ToArray(), stopped).ConfigureAwait(false);

			using StreamReader reader = new(channel, leaveOpen: true);
			string? line = await reader.ReadLineAsync(stopped).ConfigureAwait(false);
			await channel.WriteAsync(Encoding.UTF8.GetBytes($"{line}\r\nHello, {session.User.UserName}.\r\n"), stopped).ConfigureAwait(false);
		}));
}

/// <summary>
/// Keeps each event with its chain link, as a store would, so that the chain can be checked later.
/// </summary>
internal sealed class MemoryAuditStore : ISshAuditSink
{
	private readonly ConcurrentQueue<SshAuditRecord> _records = new();

	/// <summary>Gets the records that are stored.</summary>
	/// <value>The oldest first; a copy.</value>
	public IReadOnlyList<SshAuditRecord> Records => [.. _records];

	/// <inheritdoc/>
	public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
	{
		// The audit trail gives every event its link.
		_records.Enqueue(new SshAuditRecord(auditEvent, chain ?? throw new InvalidOperationException("No audit trail chains the events.")));

		return ValueTask.CompletedTask;
	}
}
