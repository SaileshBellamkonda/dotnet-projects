// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow;
using GoldBull.Workflow.Attributes;

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// An automation workflow that a rule may start. It takes whatever input the rule configures and does nothing with it.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The workflow engine creates it.")]
[Workflow(Name = NAME, Version = "V1")]
internal sealed class RepairWorkflow : WorkflowBase<RepairInput, RepairResult>
{
	public const string NAME = "Test/Repair";

	protected override Task<RepairResult> ExecuteAsync(WorkflowRunContext context, RepairInput input)
		=> Task.FromResult(new RepairResult());
}

/// <summary>An automation workflow that fails.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The workflow engine creates it.")]
[Workflow(Name = NAME, Version = "V1")]
internal sealed class BrokenRepairWorkflow : WorkflowBase<RepairInput, RepairResult>
{
	public const string NAME = "Test/BrokenRepair";

	protected override Task<RepairResult> ExecuteAsync(WorkflowRunContext context, RepairInput input)
		=> throw new InvalidOperationException("The repair failed.");
}

[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Deserialized by the engine.")]
internal sealed record RepairInput : BaseInput;

internal sealed record RepairResult : BaseResult;
