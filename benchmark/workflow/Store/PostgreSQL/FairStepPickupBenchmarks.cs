// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Measures step pickup as <see cref="StepPickupBenchmarks"/> does, on a hub with fairness on and the steps spread evenly
/// over a number of tenants.
/// </summary>
/// <remarks>With one tenant, every checkpoint that schedules steps waits for the same fairness lock.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "BenchmarkDotNet runs public classes only: it generates a program that references them.")]
public class FairStepPickupBenchmarks : StepPickupBenchmarks
{
	/// <summary>Gets or sets the number of fairness keys the steps are spread over.</summary>
	/// <value>The number of tenants.</value>
	[Params(1, 100, 10_000)]
	public int Tenants { get; set; }

	/// <inheritdoc/>
	protected override Task ConfigureAsync(IWorkflowStore store)
	{
		ArgumentNullException.ThrowIfNull(store);
		return ((IWorkflowLimitStore)store).SetFairnessSettingsAsync(new WorkflowFairnessSettings { Enabled = true });
	}

	/// <inheritdoc/>
	protected override WorkflowOutboundMessage CreateStep(string instanceId, int index) => new()
	{
		TargetInstanceId = instanceId,
		Payload = base.CreateStep(instanceId, index).Payload,
		FairnessKey = string.Create(CultureInfo.InvariantCulture, $"tenant-{index % Tenants}"),
	};

	/// <inheritdoc/>
	protected override string Describe() => $"{base.Describe()} Tenants={Tenants}";
}
