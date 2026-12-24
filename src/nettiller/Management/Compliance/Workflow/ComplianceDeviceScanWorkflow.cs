// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow;

/// <summary>
/// Scans one device of an inventory source, with the steps of the credential domain that the input names.
/// </summary>
/// <remarks>
/// A scan that the step refuses or cannot finish ends as a failed device in the result, not as a failed workflow. A
/// domain that no steps are registered for fails in the same way; the workflow never tries another domain.
/// </remarks>
[Workflow(Name = ComplianceWorkflowConstants.WORKFLOW_DEVICE_SCAN_NAME, Version = ComplianceWorkflowConstants.WORKFLOW_DEVICE_SCAN_VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The workflow engine creates it.")]
internal sealed class ComplianceDeviceScanWorkflow : WorkflowBase<ComplianceDeviceScanInputV1, ComplianceDeviceScanResultV1>
{
	/// <inheritdoc/>
	protected override async Task<ComplianceDeviceScanResultV1> ExecuteAsync(WorkflowRunContext context, ComplianceDeviceScanInputV1 input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);
		ComplianceWorkflowSupport.Require(!string.IsNullOrWhiteSpace(input.Source), "The inventory source is required.");
		ComplianceWorkflowSupport.Require(!string.IsNullOrWhiteSpace(input.Device), "The device is required.");

		ComplianceScanStepRequestV1 request = new(
			input.Source,
			input.Device,
			ComplianceWorkflowSupport.IdempotencyKey(context.Instance.InstanceId, input.Source, input.Device))
		{
			CredentialDomain = input.CredentialDomain,
			ConfigSource = input.ConfigSource,
			RulePackId = input.RulePackId,
			DriftMode = input.DriftMode,
			IncludeEvidence = input.IncludeEvidence,
		};

		try
		{
			IComplianceSteps steps = ComplianceWorkflowSupport.CreateSteps(context, input.CredentialDomain, input.Retry);

			// Read before the first delivery of the scan, so that the history keeps it for every later one.
			ComplianceReadBaselineStepResultV1 baseline = await steps
				.ReadBaselineAsync(new(input.Source, input.Device) { CredentialDomain = input.CredentialDomain, ConfigSource = input.ConfigSource })
				.ConfigureAwait(true);
			ComplianceScanStepResultV1 result = await steps
				.ScanAsync(request with { Baseline = baseline })
				.ConfigureAwait(true);

			return new ComplianceDeviceScanResultV1(new ComplianceDeviceOutcomeV1(input.Device, DeviceOutcome.Succeeded)
			{
				CredentialDomain = input.CredentialDomain,
				Scan = result.Scan,
			});
		}
		catch (StepFailedException exception)
		{
			return new ComplianceDeviceScanResultV1(new ComplianceDeviceOutcomeV1(input.Device, DeviceOutcome.Failed)
			{
				CredentialDomain = input.CredentialDomain,
				ErrorCode = NetTillerFailure.TryGetCode(exception, out string? code) ? code : DeviceErrorCodes.UNKNOWN,
			});
		}
	}
}
