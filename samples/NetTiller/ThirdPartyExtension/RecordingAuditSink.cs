// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// An audit sink that keeps every event in memory, which a host adds with <see cref="SampleScopeBuilderExtensions.AddSampleAuditSink"/>.
/// </summary>
/// <remarks>
/// <para>
/// The client writes one <see cref="AuditEvent"/> for how an operation ended: <see cref="AuditOutcome.Succeeded"/>, <see cref="AuditOutcome.Failed"/>, or <see cref="AuditOutcome.Denied"/> when an approval hook, a session write gate or a command policy
/// refused it (a command policy before the pipeline). A domain that fails closed also writes an <see cref="AuditOutcome.Started"/> event before the operation runs. A request that a check before the pipeline refuses, or whose credentials cannot be looked up,
/// writes none. An event holds the host, the device type, the kind of operation and the outcome, and never a command or a line of output. Audit sinks are shared by every credential domain, so the event carries the domain it came from. The host or
/// the test that adds the sink holds the instance, which is how it reads back the events.
/// </para>
/// </remarks>
public sealed class RecordingAuditSink : IAuditSink
{
	private readonly Lock _sync = new();

	private readonly List<AuditEvent> _events = [];

	/// <summary>Gets the events written so far.</summary>
	/// <value>A copy of the list, in the order the events were written.</value>
	public IReadOnlyList<AuditEvent> Events
	{
		get
		{
			lock (_sync)
			{
				return [.. _events];
			}
		}
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="auditEvent"/> is <see langword="null"/>.</exception>
	public ValueTask WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(auditEvent);

		lock (_sync)
		{
			_events.Add(auditEvent);
		}

		return ValueTask.CompletedTask;
	}
}
