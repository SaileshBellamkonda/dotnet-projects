// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// An audit sink that keeps the events it receives.
/// </summary>
internal sealed class AuditSpy : IAuditSink
{
	private readonly Lock _gate = new();

	private readonly List<AuditEvent> _events = [];

	/// <summary>Gets the events that were written, in order.</summary>
	/// <value>The events.</value>
	public IReadOnlyList<AuditEvent> Events
	{
		get
		{
			lock (_gate)
			{
				return [.. _events];
			}
		}
	}

	/// <inheritdoc/>
	public ValueTask WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(auditEvent);

		lock (_gate)
		{
			_events.Add(auditEvent);
		}

		return ValueTask.CompletedTask;
	}
}
