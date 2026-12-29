// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using DurableTask.Core.Exceptions;

namespace GoldBull.NetTiller.Management.Compliance.DTFx;

/// <summary>Scans the devices of an inventory source, each in an orchestration of its own.</summary>
/// <remarks>
/// The engine does not tell an orchestration whether it continued as new, so a start that sets
/// <see cref="ComplianceFleetScanInputV1.Devices"/> and <see cref="ComplianceFleetScanInputV1.Progress"/> is taken as a
/// continuation when the two match. Each listed device is still looked up in the inventory and checked against the
/// domain of the activity that scans it.
/// </remarks>
[Orchestration(Name = ComplianceActivityConstants.ORCH_FLEET_SCAN_NAME, Version = ComplianceActivityConstants.ORCH_FLEET_SCAN_VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The Durable Task engine creates it.")]
internal sealed class ComplianceFleetScanOrchestration : OrchestrationBase<ComplianceFleetScanInputV1, ComplianceFleetScanResultV1>
{
	/// <inheritdoc/>
	protected override async Task<ComplianceFleetScanResultV1> ExecuteAsync(EOrchestrationContext context, ComplianceFleetScanInputV1 input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);
		ComplianceOrchestrationSupport.Require(!string.IsNullOrWhiteSpace(input.Source), "The inventory source is required.");
		ComplianceOrchestrationSupport.RequireFleetShape(input.MaxParallel, input.MaxFailurePercent, input.ContinueAsNewEvery);
		ComplianceOrchestrationSupport.Require(
			(input.Devices is null) == (input.Progress is null),
			"Devices and Progress are set by the orchestration when it continues as new. A start leaves them unset.");

		IReadOnlyList<ComplianceDeviceV1> devices = input.Devices ?? await ListAsync(context, input).ConfigureAwait(true);
		ComplianceFleetScanSummaryV1 summary = input.Progress ?? new ComplianceFleetScanSummaryV1(devices.Count, []);
		ComplianceOrchestrationSupport.Require(
			devices.Count is >= 1 and <= ComplianceActivityConstants.MAX_FLEET_DEVICES && summary.Total == devices.Count && summary.Devices.Count <= devices.Count,
			"The carried-over device list is empty or too long, or the progress does not match it.");

		int scannedHere = 0;
		while (summary.Devices.Count < devices.Count)
		{
			if (scannedHere >= input.ContinueAsNewEvery)
			{
				context.ContinueAsNew(input with { Devices = devices, Progress = summary });
				return new ComplianceFleetScanResultV1(summary);
			}

			int start = summary.Devices.Count;
			int count = Math.Min(input.MaxParallel, devices.Count - start);
			ComplianceDeviceOutcomeV1[] outcomes = await Task
				.WhenAll(Enumerable.Range(start, count).Select(index => ScanAsync(context, input, devices[index])))
				.ConfigureAwait(true);
			summary = Append(summary, outcomes);
			scannedHere += count;

			if (IsOverBudget(input, summary))
			{
				return new ComplianceFleetScanResultV1(Abort(input, summary));
			}
		}

		return new ComplianceFleetScanResultV1(summary);
	}

	private static async Task<IReadOnlyList<ComplianceDeviceV1>> ListAsync(EOrchestrationContext context, ComplianceFleetScanInputV1 input)
	{
		ComplianceListDevicesActivityResultV1 result = await ComplianceOrchestrationSupport
			.CreateActivities(context, input.ListingDomain, input.Retry)
			.ListDevicesAsync(new ComplianceListDevicesActivityRequestV1(input.Source) { Sites = input.Sites, Roles = input.Roles, Tags = input.Tags })
			.ConfigureAwait(true);
		return result.Devices;
	}

	private static async Task<ComplianceDeviceOutcomeV1> ScanAsync(EOrchestrationContext context, ComplianceFleetScanInputV1 input, ComplianceDeviceV1 device)
	{
		try
		{
			ComplianceDeviceScanResultV1 result = await context.CreateSubOrchestrationInstance<ComplianceDeviceScanResultV1>(
				ComplianceActivityConstants.ORCH_DEVICE_SCAN_NAME,
				ComplianceActivityConstants.ORCH_DEVICE_SCAN_VERSION,
				context.NewGuid().ToString("N"),
				new ComplianceDeviceScanInputV1(input.Source, device.Name)
				{
					CredentialDomain = device.CredentialDomain,
					ConfigSource = input.ConfigSource,
					RulePackId = input.RulePackId,
					DriftMode = input.DriftMode,
					IncludeEvidence = input.IncludeEvidence,
					Retry = input.Retry,
				}).ConfigureAwait(true);
			return result.Device;
		}
		catch (SubOrchestrationFailedException exception)
		{
			return new ComplianceDeviceOutcomeV1(device.Name, DeviceOutcome.Failed)
			{
				CredentialDomain = device.CredentialDomain,
				ErrorCode = NetTillerFailure.TryGetCode(exception, out string? code) ? code : DeviceErrorCodes.UNKNOWN,
			};
		}
	}

	private static ComplianceFleetScanSummaryV1 Append(ComplianceFleetScanSummaryV1 summary, ComplianceDeviceOutcomeV1[] outcomes)
	{
		List<ComplianceDeviceOutcomeV1> devices = [.. summary.Devices, .. outcomes];
		int failed = devices.Count(static device => device.Outcome == DeviceOutcome.Failed);
		return summary with { Devices = devices, Failed = failed, Succeeded = devices.Count - failed };
	}

	private static bool IsOverBudget(ComplianceFleetScanInputV1 input, ComplianceFleetScanSummaryV1 summary) =>
		summary.Failed > 0 && (!input.ContinueOnDeviceFailure || summary.Failed * 100L > (long)input.MaxFailurePercent * summary.Total);

	private static ComplianceFleetScanSummaryV1 Abort(ComplianceFleetScanInputV1 input, ComplianceFleetScanSummaryV1 summary)
	{
		string reason = input.ContinueOnDeviceFailure
			? string.Create(CultureInfo.InvariantCulture, $"{summary.Failed} of {summary.Total} devices failed, more than the allowed {input.MaxFailurePercent}%.")
			: string.Create(CultureInfo.InvariantCulture, $"{summary.Failed} of {summary.Total} devices failed and the run does not continue after a failure.");
		return summary with { Aborted = true, AbortReason = reason, NotAttempted = summary.Total - summary.Devices.Count };
	}
}
