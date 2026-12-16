// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowDispatcherTests
{
	private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => now;
	}

	private sealed class SlowCheckpointRecorder(TimeSpan holdOpenFor)
	{
		private readonly TaskCompletionSource _completed = new();

		public List<WorkflowCheckpointRequest> Requests { get; } = [];

		public Task Completed => _completed.Task;

		public async Task Handle(WorkflowCheckpointRequest request)
		{
			Requests.Add(request);
			await Task.Delay(holdOpenFor).ConfigureAwait(false);
			_completed.TrySetResult();
		}
	}

	/// <summary>Captures every log entry and correlation scope a dispatcher writes, for assertion in the logging tests above.</summary>
	/// <remarks>
	/// Both collections snapshot under lock on read, not just on write — a "forced" stop returns once its
	/// checkpoint is recorded but does not guarantee every last background write (e.g. a renewal-loop shutdown
	/// log) has landed yet, so a test enumerating the live list right after can otherwise race a still-in-flight
	/// <see cref="Log{TState}"/> call.
	/// </remarks>
	private sealed class CapturingLogger : ILogger
	{
		private readonly List<(EventId EventId, LogLevel Level, string Message)> _entries = [];
		private readonly List<IReadOnlyDictionary<string, object?>> _scopes = [];

		public IReadOnlyList<(EventId EventId, LogLevel Level, string Message)> Entries
		{
			get
			{
				lock (_entries)
				{
					return [.. _entries];
				}
			}
		}

		public IReadOnlyList<IReadOnlyDictionary<string, object?>> Scopes
		{
			get
			{
				lock (_scopes)
				{
					return [.. _scopes];
				}
			}
		}

		public IDisposable? BeginScope<TState>(TState state) where TState : notnull
		{
			if (state is IReadOnlyDictionary<string, object?> scope)
			{
				lock (_scopes)
				{
					_scopes.Add(scope);
				}
			}

			return null;
		}

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			ArgumentNullException.ThrowIfNull(formatter);
			lock (_entries)
			{
				_entries.Add((eventId, logLevel, formatter(state, exception)));
			}
		}
	}

	private sealed class CheckpointRecorder
	{
		private readonly TaskCompletionSource<WorkflowCheckpointRequest> _first = new();
		private readonly object _gate = new();

		public List<WorkflowCheckpointRequest> Requests { get; } = [];

		public Task<WorkflowCheckpointRequest> FirstRequest => _first.Task;

		public Task Handle(WorkflowCheckpointRequest request)
		{
			lock (_gate)
			{
				Requests.Add(request);
			}

			_first.TrySetResult(request);
			return Task.CompletedTask;
		}
	}

	private sealed class ScriptedWorkflowDefinition(Func<WorkflowRunContext, string?, Task<string?>> execute, Func<string?>? getStatus = null) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);

		public override string? GetStatus() => getStatus is null ? base.GetStatus() : getStatus();
	}
}
