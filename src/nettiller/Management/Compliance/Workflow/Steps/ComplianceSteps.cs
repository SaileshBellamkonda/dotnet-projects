// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow.Steps;

/// <summary>
/// The compliance steps of one credential domain.
/// </summary>
internal sealed class ComplianceSteps(DeviceStepContext context) : IComplianceSteps
{
	private static readonly DeviceStepRunOptions _reads = new() { ChangesDevice = false };

	/// <inheritdoc/>
	public async Task<ComplianceListDevicesStepResultV1> ListDevicesAsync(ComplianceListDevicesStepRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		IReadOnlyList<DeviceInventoryEntry> entries = await Operations(ComplianceWorkflowConstants.STEP_LIST_DEVICES_NAME)
			.ListDevicesAsync(request.Source, request.Sites, request.Roles, request.Tags, ComplianceWorkflowConstants.MAX_FLEET_DEVICES, cancellationToken)
			.ConfigureAwait(false);
		return new ComplianceListDevicesStepResultV1([.. entries.Select(static entry => new ComplianceDeviceV1(entry.Name, entry.CredentialDomain))]);
	}

	/// <inheritdoc/>
	public async Task<ComplianceReadBaselineStepResultV1> ReadBaselineAsync(ComplianceReadBaselineStepRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		ComplianceScanOperations operations = Operations(ComplianceWorkflowConstants.STEP_READ_BASELINE_NAME);
		(_, string archiveKey) = await operations.FindDeviceAsync(request.Source, request.Device, cancellationToken).ConfigureAwait(false);
		return new ComplianceReadBaselineStepResultV1(
			await operations.LatestVersionIdAsync(archiveKey, ToConfigSource(request.ConfigSource), cancellationToken).ConfigureAwait(false));
	}

	/// <inheritdoc/>
	public async Task<ComplianceScanStepResultV1> ScanAsync(ComplianceScanStepRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		string step = ComplianceWorkflowConstants.STEP_SCAN_NAME;
		ComplianceScanOperations operations = Operations(step);
		(DeviceInventoryEntry entry, string archiveKey) = await operations.FindDeviceAsync(request.Source, request.Device, cancellationToken).ConfigureAwait(false);
		ComplianceScanPlan plan = operations.Plan(entry, request.RulePackId, (ComplianceComparisonKind)request.DriftMode, ToConfigSource(request.ConfigSource));

		return await context.Runner.RunAsync(
			step,
			plan.Target,
			async token =>
			{
				ComplianceScanFindings found = await operations.ScanAsync(plan, context.Client, archiveKey, request.IdempotencyKey, token).ConfigureAwait(false);
				return new ComplianceScanStepResultV1(Summarize(found, request));
			},
			_reads,
			cancellationToken).ConfigureAwait(false);
	}

	private static ConfigSource ToConfigSource(DeviceConfigSource source) =>
		source == DeviceConfigSource.Startup ? ConfigSource.Startup : ConfigSource.Running;

	private static ComplianceDriftStatus ToContract(ConfigDriftStatus status) => status switch
	{
		ConfigDriftStatus.NoChange => ComplianceDriftStatus.NoChange,
		ConfigDriftStatus.Changed => ComplianceDriftStatus.Changed,
		ConfigDriftStatus.SecretOnlyChange => ComplianceDriftStatus.SecretOnlyChange,
		ConfigDriftStatus.NoBaseline => ComplianceDriftStatus.NoBaseline,
		ConfigDriftStatus.TooLarge => ComplianceDriftStatus.TooLarge,
		ConfigDriftStatus.NotComparable => ComplianceDriftStatus.NotComparable,
		_ => throw new ArgumentOutOfRangeException(nameof(status), status, "The drift status is not one that the step knows."),
	};

	private ComplianceScanOperations Operations(string step) => new(
		context.Services,
		context.ServiceKey,
		(refused, reason, cause) => context.Runner.CreateFailure(
			step, target: null, refused ? DeviceErrorCodes.UNSUPPORTED : DeviceErrorCodes.UNKNOWN, reason, deviceMayHaveChanged: false, cause));

	private ComplianceScanV1 Summarize(ComplianceScanFindings found, ComplianceScanStepRequestV1 request)
	{
		(ConfigArchiveAddResult capture, ComplianceDeviceReport? report, ConfigDrift? drift) = found;
		IReadOnlyList<ComplianceRuleResult> failed = ComplianceScanOperations.FailedRules(report);
		bool evidenceAllowed = context.Services.GetRequiredService<IOptionsMonitor<ComplianceStepOptions>>()
			.Get(context.ServiceKey ?? Options.DefaultName)
			.AllowEvidence;

		return new ComplianceScanV1(
			ComplianceScanOperations.Added(capture, request.Baseline is not null, request.Baseline?.VersionId) ? ComplianceCaptureStatus.Added : ComplianceCaptureStatus.Unchanged,
			capture.VersionId)
		{
			Drift = drift is null ? null : ToContract(drift.Status),
			AddedCount = drift?.AddedCount ?? 0,
			RemovedCount = drift?.RemovedCount ?? 0,
			Rules = report is null
				? null
				: new ComplianceRuleCountsV1(report.Counts.Passed, report.Counts.Failed, report.Counts.NotApplicable, report.Counts.Error),
			FailedRuleIds = [.. failed.Take(ComplianceWorkflowConstants.MAX_FAILED_RULE_IDS).Select(static result => result.RuleId)],
			Evidence = request.IncludeEvidence && evidenceAllowed ? Evidence(failed) : [],
		};
	}

	private List<ComplianceEvidenceV1> Evidence(IReadOnlyList<ComplianceRuleResult> failed) =>
	[
		.. failed
			.SelectMany(static result => result.Evidence, static (result, line) => (result.RuleId, Line: line))
			.Take(ComplianceWorkflowConstants.MAX_EVIDENCE_LINES)
			.Select(found => new ComplianceEvidenceV1(found.RuleId, found.Line.LineNumber, context.Runner.Scrub(ComplianceScanOperations.WholeWords(found.Line.Line)))),
	];
}
