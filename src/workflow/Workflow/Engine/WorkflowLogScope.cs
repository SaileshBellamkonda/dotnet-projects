// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// The ambient capture a dispatcher opens around a workflow turn or a step, so that what is logged meanwhile reaches the
/// execution's log.
/// </summary>
/// <remarks>
/// Async-local, so it follows the code the dispatcher runs, awaits and tasks it starts included, and nothing else: it
/// is how <see cref="WorkflowLogCaptureProvider"/>, which the host's logger factory shares between everything, tells
/// which execution a log call belongs to. Closed on disposal, so that work a step left running behind it logs nothing
/// more.
/// </remarks>
internal sealed class WorkflowLogScope : IDisposable
{
	private static readonly AsyncLocal<WorkflowLogScope?> _current = new();

	private readonly WorkflowLogScope? _previous;
	private readonly Action<WorkflowLogEntry> _sink;
	private readonly int _maxEntryBytes;
	private readonly TimeProvider _timeProvider;
	private readonly int? _taskId;
	private readonly string? _stepName;
	private readonly Func<bool>? _isReplaying;
	private volatile bool _closed;

	private WorkflowLogScope(Action<WorkflowLogEntry> sink, int maxEntryBytes, TimeProvider timeProvider, int? taskId, string? stepName, Func<bool>? isReplaying)
	{
		_previous = _current.Value;
		_sink = sink;
		_maxEntryBytes = maxEntryBytes;
		_timeProvider = timeProvider;
		_taskId = taskId;
		_stepName = stepName;
		_isReplaying = isReplaying;
	}

	/// <summary>Gets the capture a log call made now belongs to, or <see langword="null"/> when it is not to be kept.</summary>
	/// <remarks><see langword="null"/> outside a capture, after it closed, and while a workflow replays what it already did.</remarks>
	public static WorkflowLogScope? Current
		=> _current.Value is { _closed: false } scope && scope._isReplaying?.Invoke() != true ? scope : null;

	/// <summary>Opens a capture for the calling code and everything it goes on to run.</summary>
	/// <param name="sink">Takes each captured entry. Called from whatever thread logs, so it must be thread-safe and must not block.</param>
	/// <param name="maxEntryBytes">The size each entry is cut to.</param>
	/// <param name="timeProvider">Stamps the entries.</param>
	/// <param name="taskId">The task id of the step being run, or <see langword="null"/> for a workflow turn.</param>
	/// <param name="stepName">The name of the step being run, or <see langword="null"/> for a workflow turn.</param>
	/// <param name="isReplaying">Reports whether what is running now was already run, or <see langword="null"/> when nothing is ever replayed.</param>
	/// <returns>The open capture; disposing it ends it.</returns>
	public static WorkflowLogScope Open(Action<WorkflowLogEntry> sink, int maxEntryBytes, TimeProvider timeProvider, int? taskId = null, string? stepName = null, Func<bool>? isReplaying = null)
	{
		ArgumentNullException.ThrowIfNull(sink);
		ArgumentNullException.ThrowIfNull(timeProvider);

		WorkflowLogScope scope = new(sink, maxEntryBytes, timeProvider, taskId, stepName, isReplaying);
		_current.Value = scope;
		return scope;
	}

	/// <summary>Records one log call.</summary>
	/// <param name="category">The logger category.</param>
	/// <param name="level">The call's level.</param>
	/// <param name="eventId">The call's event id.</param>
	/// <param name="message">The formatted message, with classified values already redacted.</param>
	/// <param name="exception">The logged exception, or <see langword="null"/>.</param>
	public void Write(string category, LogLevel level, EventId eventId, string message, Exception? exception)
		=> _sink(WorkflowLogLimits.Fit(
			new WorkflowLogEntry
			{
				Timestamp = _timeProvider.GetUtcNow().UtcDateTime,
				Level = (WorkflowLogLevel)(int)level,
				Category = category,
				EventId = eventId.Id,
				EventName = eventId.Name,
				Message = message,
				ExceptionText = exception?.ToString(),
				TaskId = _taskId,
				StepName = _stepName,
			},
			_maxEntryBytes));

	/// <inheritdoc/>
	public void Dispose()
	{
		_closed = true;
		_current.Value = _previous;
	}
}
