// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <content>The steps, workflows and stand-ins the catalogue tests register.</content>
public sealed partial class WorkflowWorkerCatalogueTests
{
	private interface IPingSteps
	{
		[Step(Name = "Cat/Ping", Version = "V1", Label = "Ping", Description = "Answers.", ConnectionsMarked = true)]
		Task<string> PingAsync([ConnectionName("http")] string connection);

		[Step(Name = "Cat/Ping", Version = "V2")]
		Task PingAgainAsync();
	}

	[SuppressMessage("Performance", "CA1812", Justification = "Only its type is read: the worker builder derives the input schema from it by reflection.")]
	private sealed record ConnectedInput : BaseInput
	{
		[ConnectionName("sql")]
		public string Database { get; init; } = string.Empty;
	}

	[SuppressMessage("Performance", "CA1812", Justification = "Found by reflection over its attribute; nothing runs it here.")]
	[Workflow(Name = "Labelled", Version = "V1", Label = "Order", Description = "Places an order.", ConnectionsMarked = true)]
	private sealed class LabelledWorkflow : WorkflowBase<ConnectedInput, EmptyResult>
	{
		protected override Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, ConnectedInput input)
			=> Task.FromResult(new EmptyResult());
	}

	private sealed class EchoStep : StepDefinition
	{
		public override Task<string?> Run(StepRunContext context, string? input) => Task.FromResult(input);
	}

	private sealed class ForwardingBuilder(IWorkflowWorkerBuilder inner) : IWorkflowWorkerBuilder
	{
		public IServiceCollection Services => inner.Services;

		public IWorkflowWorkerBuilder AddWorkflow(Func<IServiceProvider, WorkflowDefinition> factory, string name, string version)
			=> inner.AddWorkflow(factory, name, version);

		public IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version)
			=> inner.AddStep(factory, name, version);

		public IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version, string owner)
			=> inner.AddStep(factory, name, version, owner);

		public IWorkflowWorkerBuilder AddEntity(Func<IServiceProvider, EntityDefinition> factory, string name)
			=> inner.AddEntity(factory, name);

		public IWorkflowWorkerBuilder AddWorkflowDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware)
			=> inner.AddWorkflowDispatcherMiddleware(middleware);

		public IWorkflowWorkerBuilder AddStepDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware)
			=> inner.AddStepDispatcherMiddleware(middleware);

		public IWorkflowWorkerBuilder AddEntityDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware)
			=> inner.AddEntityDispatcherMiddleware(middleware);
	}

	private sealed class RegistryStore : ScriptedWorkflowStore, IWorkflowWorkerRegistry
	{
		private readonly TaskCompletionSource<WorkflowWorkerRegistration> _registration = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task<WorkflowWorkerRegistration> Registration => _registration.Task;

		public Task RegisterWorkerAsync(WorkflowWorkerRegistration registration, CancellationToken cancellationToken = default)
		{
			_registration.TrySetResult(registration);
			return Task.CompletedTask;
		}

		public Task<bool> HeartbeatWorkerAsync(string workerId, CancellationToken cancellationToken = default) => Task.FromResult(true);

		public Task RemoveWorkerAsync(string workerId, CancellationToken cancellationToken = default) => Task.CompletedTask;

		public Task<IReadOnlyList<WorkflowWorkerInfo>?> ListWorkersAsync(CancellationToken cancellationToken = default)
			=> Task.FromResult<IReadOnlyList<WorkflowWorkerInfo>?>([]);
	}

	private sealed class WarningCollector : ILoggerFactory, ILogger
	{
		private readonly ConcurrentQueue<string> _messages = new();

		// Only what is said about the registry: the dispatchers log to the same factory.
		public IEnumerable<string> Messages => _messages;

		public void AddProvider(ILoggerProvider provider)
		{
		}

		public ILogger CreateLogger(string categoryName) => this;

		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (logLevel >= LogLevel.Warning)
			{
				_messages.Enqueue(formatter(state, exception));
			}
		}

		public void Dispose()
		{
		}
	}
}
