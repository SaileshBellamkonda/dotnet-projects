// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Exceptions;

namespace GoldBull.NetTiller.Management.Compliance.DTFx;

/// <summary>Scans one device: reads what the archive holds for it, then scans it with the activities of its domain.</summary>
[Orchestration(Name = ComplianceActivityConstants.ORCH_DEVICE_SCAN_NAME, Version = ComplianceActivityConstants.ORCH_DEVICE_SCAN_VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The Durable Task engine creates it.")]
internal sealed class ComplianceDeviceScanOrchestration : OrchestrationBase<ComplianceDeviceScanInputV1, ComplianceDeviceScanResultV1>
{
	/// <inheritdoc/>
	protected override async Task<ComplianceDeviceScanResultV1> ExecuteAsync(EOrchestrationContext context, ComplianceDeviceScanInputV1 input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);
		ComplianceOrchestrationSupport.Require(!string.IsNullOrWhiteSpace(input.Source), "The inventory source is required.");
		ComplianceOrchestrationSupport.Require(!string.IsNullOrWhiteSpace(input.Device), "The device is required.");

		ComplianceScanActivityRequestV1 request = new(
			input.Source,
			input.Device,
			ComplianceOrchestrationSupport.IdempotencyKey(context.OrchestrationInstance.InstanceId, input.Source, input.Device))
		{
			CredentialDomain = input.CredentialDomain,
			ConfigSource = input.ConfigSource,
			RulePackId = input.RulePackId,
			DriftMode = input.DriftMode,
			IncludeEvidence = input.IncludeEvidence,
		};

		try
		{
			IComplianceActivities activities = ComplianceOrchestrationSupport.CreateActivities(context, input.CredentialDomain, input.Retry);

			// Read before the first delivery of the scan, so that the history keeps it for every later one.
			ComplianceReadBaselineActivityResultV1 baseline = await activities
				.ReadBaselineAsync(new(input.Source, input.Device) { CredentialDomain = input.CredentialDomain, ConfigSource = input.ConfigSource })
				.ConfigureAwait(true);
			ComplianceScanActivityResultV1 result = await activities.ScanAsync(request with { Baseline = baseline }).ConfigureAwait(true);

			return new ComplianceDeviceScanResultV1(new ComplianceDeviceOutcomeV1(input.Device, DeviceOutcome.Succeeded)
			{
				CredentialDomain = input.CredentialDomain,
				Scan = result.Scan,
			});
		}
		catch (DurableTaskFailedException exception)
		{
			return new ComplianceDeviceScanResultV1(new ComplianceDeviceOutcomeV1(input.Device, DeviceOutcome.Failed)
			{
				CredentialDomain = input.CredentialDomain,
				ErrorCode = NetTillerFailure.TryGetCode(exception, out string? code) ? code : DeviceErrorCodes.UNKNOWN,
			});
		}
	}
}
