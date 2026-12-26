// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Testing.Internal;

namespace GoldBull.Workflow.Testing;

/// <summary>Replays recorded histories against the current code of workflows, to find changes that running instances cannot take.</summary>
/// <remarks>
/// <para>
/// A replay runs the body of the workflow in the calling process, over what the history records. No step and no entity
/// runs, and nothing is read or written, unless the workflow body itself does so, which a workflow must not.
/// </para>
/// <para>
/// A finding is work of another kind or name than the history records, work beyond it, or an end that differs from the
/// recorded one in its state or result. The engine compares only the kind and name of work, so a changed input of a step
/// is not found.
/// </para>
/// </remarks>
public sealed class WorkflowReplayer
{
	private readonly ServiceCollection _services = new();
	private readonly ReplayRegistrations _registrations;

	/// <summary>Initializes a new instance of the <see cref="WorkflowReplayer"/> class.</summary>
	/// <param name="register">Registers the workflows, as for a worker. Steps and entities may be registered and are never built.</param>
	/// <param name="services">
	/// Registers what the workflows need to be built, and the <see cref="IPayloadSerializer"/> of the host when it has its
	/// own, or <see langword="null"/>.
	/// </param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="register"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when a workflow name and version are registered twice.</exception>
	public WorkflowReplayer(Action<IWorkflowWorkerBuilder> register, Action<IServiceCollection>? services = null)
	{
		ArgumentNullException.ThrowIfNull(register);
		_registrations = new ReplayRegistrations(_services);
		_services.AddLogging();
		register(_registrations);
		services?.Invoke(_services);
	}

	/// <summary>Replays one history.</summary>
	/// <param name="history">The history.</param>
	/// <returns>What the replay showed. Call <see cref="WorkflowReplayResult.EnsureDeterministic"/> to fail a test on a finding.</returns>
	/// <remarks>An exception that the workflow code throws outside its body, such as from an event handler, is not caught.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="history"/> is <see langword="null"/>.</exception>
	public WorkflowReplayResult Replay(WorkflowHistory history)
	{
		ArgumentNullException.ThrowIfNull(history);
		if (history.UnreadableReason is { } reason)
		{
			return Result(WorkflowReplayOutcome.Unreadable, reason);
		}

		WorkflowReplayState state = new(history.ReadEvents());
		string name = state.Name ?? string.Empty;
		if (string.IsNullOrWhiteSpace(name))
		{
			return Result(WorkflowReplayOutcome.Unreadable, "The history names no workflow.");
		}

		if (!_registrations.Workflows.TryGet(name, state.Version, out InstanceFactory<WorkflowDefinition>? factory))
		{
			return Result(WorkflowReplayOutcome.UnknownWorkflow, $"No workflow '{name}' (version '{state.Version}') is registered.");
		}

		using ServiceProvider provider = _services.BuildServiceProvider();
		using IServiceScope scope = provider.CreateScope();
		IPayloadSerializer serializer = provider.GetService<IPayloadSerializer>() ?? JsonPayloadSerializer.Default;
		IReadOnlyList<WorkflowAction> actions = new WorkflowReplayExecutor(state, factory.Create(scope.ServiceProvider), serializer).Execute();

		return ReplayFindings.Find(state, actions, serializer) is { } finding
			? Result(WorkflowReplayOutcome.NonDeterministic, finding)
			: Result(WorkflowReplayOutcome.Replayed, message: null);

		WorkflowReplayResult Result(WorkflowReplayOutcome outcome, string? message) => new(outcome, message, history.IsRedacted);
	}
}
