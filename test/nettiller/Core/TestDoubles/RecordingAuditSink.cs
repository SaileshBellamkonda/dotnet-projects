// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// An <see cref="IAuditSink"/> that keeps the events it receives, and can be made to throw, fault, cancel or hang, so a test judges what the audit filter does around a sink that misbehaves.
/// </summary>
internal class RecordingAuditSink : IAuditSink
{
	private readonly Lock _gate = new();

	private readonly List<AuditEvent> _events = [];

	private readonly List<string?> _activities = [];

	private readonly List<CancellationToken> _tokens = [];

	/// <summary>Gets or sets the log that receives <c>name</c> each time the sink is called, in order, or <see langword="null"/> for none.</summary>
	public EventLog? Log { get; set; }

	/// <summary>Gets or sets the name the sink writes to <see cref="Log"/>.</summary>
	public string Name { get; set; } = "audit";

	/// <summary>Gets or sets an exception thrown from the call.</summary>
	public Exception? ThrowsSynchronously { get; set; }

	/// <summary>Gets or sets an exception that the task of the call faults with.</summary>
	public Exception? Faults { get; set; }

	/// <summary>Gets or sets a task that the call waits for.</summary>
	public Task? Gate { get; set; }

	/// <summary>Gets a snapshot of the events that were received, in order.</summary>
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

	/// <summary>Gets the name of the span that was current when each call arrived, or <see langword="null"/> when none was.</summary>
	public IReadOnlyList<string?> Activities
	{
		get
		{
			lock (_gate)
			{
				return [.. _activities];
			}
		}
	}

	/// <summary>Gets the tokens the calls received.</summary>
	public IReadOnlyList<CancellationToken> Tokens
	{
		get
		{
			lock (_gate)
			{
				return [.. _tokens];
			}
		}
	}

	/// <inheritdoc/>
	public ValueTask WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			_events.Add(auditEvent);
			_activities.Add(Activity.Current?.OperationName);
			_tokens.Add(cancellationToken);
		}

		Log?.Add(Name);
		if (ThrowsSynchronously is { } thrown)
		{
			throw thrown;
		}

		if (Faults is null && Gate is null)
		{
			return ValueTask.CompletedTask;
		}

		return new ValueTask(WriteLaterAsync());
	}

	private async Task WriteLaterAsync()
	{
		if (Gate is { } gate)
		{
			await gate.ConfigureAwait(false);
		}

		if (Faults is { } fault)
		{
			throw fault;
		}
	}
}
