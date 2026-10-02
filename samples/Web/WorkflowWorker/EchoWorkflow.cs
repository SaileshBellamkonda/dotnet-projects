// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowWorker;

/// <summary>The message <see cref="EchoWorkflow"/> echoes back.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via JSON deserialization when the engine dispatches a workflow declaring this as its input type.")]
internal sealed record EchoInput : BaseInput
{
	/// <summary>Gets the message to echo.</summary>
	public required string Message { get; init; }
}

/// <summary>The message <see cref="EchoWorkflow"/> echoed back, unchanged.</summary>
internal sealed record EchoResult : BaseResult
{
	/// <summary>Gets the echoed message.</summary>
	public required string Message { get; init; }
}

/// <summary>
/// The demonstration workflow this sample registers: echoes its input straight back. Exists purely to give
/// <c>AddWorkflowWorker</c> something to dispatch — this sample's point is the <c>AddHttpWorkflowStore</c> wiring
/// around it, not the workflow itself.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = nameof(EchoWorkflow), Version = "V1")]
internal sealed class EchoWorkflow : WorkflowBase<EchoInput, EchoResult>
{
	/// <inheritdoc/>
	protected override Task<EchoResult> ExecuteAsync(WorkflowRunContext context, EchoInput input)
	{
		ArgumentNullException.ThrowIfNull(input);
		return Task.FromResult(new EchoResult { Message = input.Message });
	}
}
