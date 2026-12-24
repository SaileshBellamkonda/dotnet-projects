// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow.Steps;

/// <summary>
/// Which steps a fleet scan asks to list the inventory. One turn of the workflow body says it, so these tests need no
/// worker and no database.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ComplianceListingDomainTests
{
	[Theory]
	[InlineData(null, "ManagementCompliance/ListDevices")]
	[InlineData(ComplianceStepHost.BRANCH, "branch/ManagementCompliance/ListDevices")]
	public void FleetScan_ListsTheInventoryWithTheStepsOfTheDomainItIsGiven(string? domain, string step)
	{
		ComplianceFleetScanInputV1 input = new(ComplianceStepHost.SOURCE) { ListingDomain = domain };

		WorkflowAction action = Assert.Single(FirstTurn(ComplianceWorkflowConstants.WORKFLOW_FLEET_SCAN_NAME, input));

		Assert.Equal(step, Assert.IsType<ScheduleStepAction>(action).Name);
	}

	[Theory]
	[InlineData(null)]
	[InlineData(ComplianceStepHost.BRANCH)]
	public void FleetScheduledScan_PassesTheListingDomainToEachRound(string? domain)
	{
		ComplianceFleetScheduledScanInputV1 input = new(ComplianceStepHost.SOURCE) { ListingDomain = domain };

		WorkflowAction action = Assert.Single(FirstTurn(ComplianceWorkflowConstants.WORKFLOW_FLEET_SCHEDULED_SCAN_NAME, input));

		CreateSubWorkflowAction round = Assert.IsType<CreateSubWorkflowAction>(action);
		ComplianceFleetScanInputV1 passed = Assert.IsType<ComplianceFleetScanInputV1>(
			JsonPayloadSerializer.Default.Deserialize(round.Input!, typeof(ComplianceFleetScanInputV1)));
		Assert.Equal(domain, passed.ListingDomain);
	}

	// Runs the body from its start until it waits, and gives what it asked the engine to do.
	private static IReadOnlyList<WorkflowAction> FirstTurn(string workflow, object input)
	{
		RecordingWorkerBuilder builder = new();
		_ = builder.AddNetTillerManagementComplianceSteps();
		using ServiceProvider provider = builder.Services.BuildServiceProvider();
		WorkflowReplayState state = new(
		[
			new TurnStartedRecord { EventId = -1 },
			new ExecutionStartedRecord
			{
				EventId = -1,
				Name = workflow,
				Version = "V1",
				Instance = new WorkflowInstanceId { InstanceId = "scan", ExecutionId = "first" },
				Input = JsonPayloadSerializer.Default.Serialize(input),
			},
		]);

		return new WorkflowReplayExecutor(state, builder.Definitions[workflow](provider)).Execute();
	}
}
