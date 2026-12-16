// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

public sealed partial class EntityDispatcherTests
{
	private sealed class CheckpointRecorder
	{
		private readonly TaskCompletionSource<WorkflowCheckpointRequest> _first = new();

		public Task<WorkflowCheckpointRequest> FirstRequest => _first.Task;

		public Task Handle(WorkflowCheckpointRequest request)
		{
			_first.TrySetResult(request);
			return Task.CompletedTask;
		}
	}

	/// <summary>Captures every correlation scope a dispatcher pushes, for <see cref="Batch_PushesACorrelationScopeCarryingInstanceAndExecutionId"/>.</summary>
	/// <remarks>Snapshots under lock on read, not just on write — a still-in-flight background write can otherwise race a test enumerating the live list.</remarks>
	private sealed class CapturingLogger : ILogger
	{
		private readonly List<IReadOnlyDictionary<string, object?>> _scopes = [];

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
		}
	}

	/// <summary>An entity whose state is a bare integer, so a test asserts on arithmetic rather than on JSON.</summary>
	private sealed class Counter : EntityDefinition
	{
		public override Task<EntityOperationResult> RunOperation(EntityOperationContext context)
		{
			int current = context.State is null ? 0 : int.Parse(context.State, System.Globalization.CultureInfo.InvariantCulture);

			return Task.FromResult(context.OperationName switch
			{
				"add" => new EntityOperationResult
				{
					State = (current + int.Parse(context.Input!, System.Globalization.CultureInfo.InvariantCulture))
						.ToString(System.Globalization.CultureInfo.InvariantCulture),
				},
				"delete" => new EntityOperationResult { State = null },
				_ => new EntityOperationResult
				{
					State = context.State,
					FailureDetails = new FailureDetails("System.InvalidOperationException", $"Unknown operation '{context.OperationName}'."),
				},
			});
		}
	}

	private sealed class ThrowingEntity : EntityDefinition
	{
		public override Task<EntityOperationResult> RunOperation(EntityOperationContext context)
			=> throw new InvalidOperationException("raised outside the operation body");
	}

	private sealed class SignalThenThrowEntity : EntityDefinition
	{
		public override Task<EntityOperationResult> RunOperation(EntityOperationContext context)
		{
			ArgumentNullException.ThrowIfNull(context);
			context.SignalEntity("@other@k", "ping", null);
			return Task.FromResult(new EntityOperationResult
			{
				State = context.State,
				FailureDetails = new FailureDetails("System.InvalidOperationException", "after signalling"),
			});
		}
	}

	private sealed class SignalThenSucceedEntity : EntityDefinition
	{
		public override Task<EntityOperationResult> RunOperation(EntityOperationContext context)
		{
			ArgumentNullException.ThrowIfNull(context);
			context.SignalEntity("@other@k", "ping", null);
			return Task.FromResult(new EntityOperationResult { State = "done" });
		}
	}

	/// <summary>An entity whose first operation blocks until the test releases it, so a test can act while a batch is mid-fold.</summary>
	private sealed class PausingEntity(TaskCompletionSource operationStarted, TaskCompletionSource release) : EntityDefinition
	{
		public override async Task<EntityOperationResult> RunOperation(EntityOperationContext context)
		{
			ArgumentNullException.ThrowIfNull(context);
			operationStarted.TrySetResult();
			await release.Task.ConfigureAwait(false);
			return new EntityOperationResult { State = context.State };
		}
	}
}
