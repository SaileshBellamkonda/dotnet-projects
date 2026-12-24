// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow.Steps;

/// <summary>
/// The device list and the progress of a fleet scan belong to the run that continues as new. A start request that sets
/// them could report a device as scanned that nobody contacted, and could get past the filters, so it is refused. That a
/// real continuation is accepted is covered by the fleet scan that runs on a worker.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ComplianceCarriedStateTests
{
	[Theory]
	[InlineData(true, true)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	public void FleetScan_StartedWithCarriedState_FailsBeforeItDoesAnything(bool devices, bool progress)
	{
		ComplianceFleetScanInputV1 input = new(ComplianceStepHost.SOURCE)
		{
			Devices = devices ? [new ComplianceDeviceV1("never-scanned")] : null,
			Progress = progress
				? new ComplianceFleetScanSummaryV1(1, [new ComplianceDeviceOutcomeV1("never-scanned", DeviceOutcome.Succeeded)]) { Succeeded = 1 }
				: null,
		};

		IReadOnlyList<WorkflowAction> actions = RecordingWorkerBuilder.FirstTurn(ComplianceWorkflowConstants.WORKFLOW_FLEET_SCAN_NAME, input);

		CompleteWorkflowAction end = Assert.Single(actions.OfType<CompleteWorkflowAction>());
		Assert.Equal(WorkflowStatus.Failed, end.Status);
		Assert.Contains("continues as new", end.FailureDetails?.ErrorMessage, StringComparison.Ordinal);
		Assert.Empty(actions.OfType<ScheduleStepAction>());
		Assert.Empty(actions.OfType<CreateSubWorkflowAction>());
	}
}
