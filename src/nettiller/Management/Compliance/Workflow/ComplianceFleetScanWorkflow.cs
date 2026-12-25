// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow;

/// <summary>
/// Lists the devices of an inventory source and scans each one as a child workflow, a bounded number at a time.
/// </summary>
/// <remarks>
/// <para>
/// The inventory is listed by the steps of the domain that <see cref="ComplianceFleetScanInputV1.ListingDomain"/> names,
/// by default the default domain; each device is then scanned by the steps of its own domain. A listing that fails, or
/// that gives no device, fails the workflow.
/// </para>
/// <para>
/// A failed device is recorded and the run goes on within its failure budget. After
/// <see cref="ComplianceFleetScanInputV1.ContinueAsNewEvery"/> devices the run continues as new, and carries the listed
/// devices and what it has done, so that its history stays bounded and the inventory is read once.
/// </para>
/// <para>
/// Only a run that continued as new may carry that state: a start request that sets
/// <see cref="ComplianceFleetScanInputV1.Devices"/> or <see cref="ComplianceFleetScanInputV1.Progress"/> fails the workflow,
/// so that no report can name a device that was not scanned. The workflow tells the two apart by a version value that it
/// pins before it continues and that the engine carries to the next execution.
/// </para>
/// </remarks>
[Workflow(Name = ComplianceWorkflowConstants.WORKFLOW_FLEET_SCAN_NAME, Version = ComplianceWorkflowConstants.WORKFLOW_FLEET_SCAN_VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The workflow engine creates it.")]
internal sealed class ComplianceFleetScanWorkflow : WorkflowBase<ComplianceFleetScanInputV1, ComplianceFleetScanResultV1>
{
	// A version value that is pinned in an execution this workflow continued into, and nowhere else.
	private const string ORIGIN_KEY = "compliance-fleet-scan-origin";
	private const string CONTINUED = "continued";
	private const string STARTED = "started";

	/// <inheritdoc/>
	protected override async Task<ComplianceFleetScanResultV1> ExecuteAsync(WorkflowRunContext context, ComplianceFleetScanInputV1 input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);
		ComplianceWorkflowSupport.Require(!string.IsNullOrWhiteSpace(input.Source), "The inventory source is required.");
		ComplianceWorkflowSupport.RequireFleetShape(input.MaxParallel, input.MaxFailurePercent, input.ContinueAsNewEvery);
		if (input.Devices is not null || input.Progress is not null)
		{
			ComplianceWorkflowSupport.Require(
				context.GetVersion(ORIGIN_KEY, STARTED) == CONTINUED,
				"Devices and Progress are set by the workflow when it continues as new. A start leaves them unset.");
		}

		IReadOnlyList<ComplianceDeviceV1> devices = input.Devices ?? await ListAsync(context, input).ConfigureAwait(true);
		ComplianceFleetScanSummaryV1 summary = input.Progress ?? new ComplianceFleetScanSummaryV1(devices.Count, []);
		ComplianceWorkflowSupport.Require(
			devices.Count is >= 1 and <= ComplianceWorkflowConstants.MAX_FLEET_DEVICES && summary.Total == devices.Count && summary.Devices.Count <= devices.Count,
			"The carried-over device list is empty or too long, or the progress does not match it.");

		int scannedHere = 0;
		while (summary.Devices.Count < devices.Count)
		{
			if (scannedHere >= input.ContinueAsNewEvery)
			{
				_ = context.GetVersion(ORIGIN_KEY, CONTINUED);
				context.ContinueAsNew(input with { Devices = devices, Progress = summary }, carryVersions: true);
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

	private static async Task<IReadOnlyList<ComplianceDeviceV1>> ListAsync(WorkflowRunContext context, ComplianceFleetScanInputV1 input)
	{
		ComplianceListDevicesStepResultV1 result = await ComplianceWorkflowSupport
			.CreateSteps(context, input.ListingDomain, input.Retry)
			.ListDevicesAsync(new ComplianceListDevicesStepRequestV1(input.Source) { Sites = input.Sites, Roles = input.Roles, Tags = input.Tags })
			.ConfigureAwait(true);
		return result.Devices;
	}

	private static async Task<ComplianceDeviceOutcomeV1> ScanAsync(WorkflowRunContext context, ComplianceFleetScanInputV1 input, ComplianceDeviceV1 device)
	{
		try
		{
			ComplianceDeviceScanResultV1 result = await context.CreateSubWorkflow<ComplianceDeviceScanResultV1>(
				ComplianceWorkflowConstants.WORKFLOW_DEVICE_SCAN_NAME,
				ComplianceWorkflowConstants.WORKFLOW_DEVICE_SCAN_VERSION,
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
		catch (SubWorkflowFailedException exception)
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
