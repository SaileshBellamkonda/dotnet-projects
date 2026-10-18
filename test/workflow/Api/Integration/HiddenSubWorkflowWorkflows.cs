// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Integration;

/// <summary>Starts one sub-workflow without saying whether it is hidden, and completes once it has.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = nameof(DefaultChildParentWorkflow), Version = "V1")]
internal sealed class DefaultChildParentWorkflow : WorkflowBase<EmptyInput, EmptyResult>
{
	/// <inheritdoc/>
	protected override async Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, EmptyInput input)
	{
		ArgumentNullException.ThrowIfNull(context);

		await context.CreateSubWorkflow<EmptyResult>(nameof(CompletingChildWorkflow), "V1", null, new EmptyInput()).ConfigureAwait(true);
		return new();
	}
}

/// <summary>Starts one sub-workflow that asks to be visible, and completes once it has.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = nameof(VisibleChildParentWorkflow), Version = "V1")]
internal sealed class VisibleChildParentWorkflow : WorkflowBase<EmptyInput, EmptyResult>
{
	/// <inheritdoc/>
	protected override async Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, EmptyInput input)
	{
		ArgumentNullException.ThrowIfNull(context);

		await context.CreateSubWorkflow<EmptyResult>(nameof(CompletingChildWorkflow), "V1", null, new EmptyInput(), new SubWorkflowOptions { IsHidden = false }).ConfigureAwait(true);
		return new();
	}
}

/// <summary>Starts a sub-workflow that fails the first time, so the parent fails and leaves a failed child to rewind.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = nameof(FailingChildParentWorkflow), Version = "V1")]
internal sealed class FailingChildParentWorkflow : WorkflowBase<EmptyInput, EmptyResult>
{
	/// <inheritdoc/>
	protected override async Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, EmptyInput input)
	{
		ArgumentNullException.ThrowIfNull(context);

		await context.CreateSubWorkflow<EmptyResult>(nameof(FailingFirstChildWorkflow), "V1", null, new EmptyInput()).ConfigureAwait(true);
		return new();
	}
}

/// <summary>The sub-workflow that completes at once.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = nameof(CompletingChildWorkflow), Version = "V1")]
internal sealed class CompletingChildWorkflow : WorkflowBase<EmptyInput, EmptyResult>
{
	/// <inheritdoc/>
	protected override Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, EmptyInput input)
		=> Task.FromResult(new EmptyResult());
}

/// <summary>Fails the first time an instance of it runs and completes every later time, so that a rewind succeeds.</summary>
/// <remarks>
/// The process-wide record of what ran makes the body differ between runs, which only a test fixture may do: see
/// <see cref="FailsOnceSubWorkflow"/>.
/// </remarks>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = nameof(FailingFirstChildWorkflow), Version = "V1")]
internal sealed class FailingFirstChildWorkflow : WorkflowBase<EmptyInput, EmptyResult>
{
	private static readonly ConcurrentDictionary<string, byte> _attempted = new(StringComparer.Ordinal);

	/// <inheritdoc/>
	protected override Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, EmptyInput input)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (_attempted.TryAdd(context.Instance.InstanceId, 0))
		{
			throw new InvalidOperationException("Deliberate first failure, to give a rewind something to run again.");
		}

		return Task.FromResult(new EmptyResult());
	}
}
