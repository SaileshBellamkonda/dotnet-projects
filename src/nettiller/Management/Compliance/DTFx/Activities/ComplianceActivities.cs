// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.DTFx.Activities;

/// <summary>
/// The compliance activities of one credential domain.
/// </summary>
internal sealed class ComplianceActivities(DeviceActivityContext context) : IComplianceActivities
{
	private const string TIMED_OUT = "The activity did not finish within its timeout.";

	private static readonly DeviceActivityRunOptions _reads = new() { ChangesDevice = false };

	/// <inheritdoc/>
	public Task<ComplianceListDevicesActivityResultV1> ListDevicesAsync(ComplianceListDevicesActivityRequestV1 request)
	{
		ArgumentNullException.ThrowIfNull(request);

		string activity = ComplianceActivityConstants.ACT_LIST_DEVICES_NAME;
		return WithDeadlineAsync(activity, async token =>
		{
			IReadOnlyList<DeviceInventoryEntry> entries = await Operations(activity)
				.ListDevicesAsync(request.Source, request.Sites, request.Roles, request.Tags, ComplianceActivityConstants.MAX_FLEET_DEVICES, token)
				.ConfigureAwait(false);
			return new ComplianceListDevicesActivityResultV1([.. entries.Select(static entry => new ComplianceDeviceV1(entry.Name, entry.CredentialDomain))]);
		});
	}

	/// <inheritdoc/>
	public Task<ComplianceReadBaselineActivityResultV1> ReadBaselineAsync(ComplianceReadBaselineActivityRequestV1 request)
	{
		ArgumentNullException.ThrowIfNull(request);

		string activity = ComplianceActivityConstants.ACT_READ_BASELINE_NAME;
		return WithDeadlineAsync(activity, async token =>
		{
			ComplianceScanOperations operations = Operations(activity);
			(_, string archiveKey) = await operations.FindDeviceAsync(request.Source, request.Device, token).ConfigureAwait(false);
			return new ComplianceReadBaselineActivityResultV1(
				await operations.LatestVersionIdAsync(archiveKey, ToConfigSource(request.ConfigSource), token).ConfigureAwait(false));
		});
	}

	/// <inheritdoc/>
	public async Task<ComplianceScanActivityResultV1> ScanAsync(ComplianceScanActivityRequestV1 request)
	{
		ArgumentNullException.ThrowIfNull(request);

		string activity = ComplianceActivityConstants.ACT_SCAN_NAME;
		ComplianceScanOperations operations = Operations(activity);
		(DeviceInventoryEntry entry, string archiveKey) = await WithDeadlineAsync(activity, token => operations.FindDeviceAsync(request.Source, request.Device, token)).ConfigureAwait(false);
		ComplianceScanPlan plan = operations.Plan(entry, request.RulePackId, (ComplianceComparisonKind)request.DriftMode, ToConfigSource(request.ConfigSource));

		return await context.Runner.RunAsync(
			activity,
			plan.Target,
			async token =>
			{
				ComplianceScanFindings found = await operations.ScanAsync(plan, context.Client, archiveKey, request.IdempotencyKey, token).ConfigureAwait(false);
				return new ComplianceScanActivityResultV1(Summarize(found, request));
			},
			_reads).ConfigureAwait(false);
	}

	// The engine passes no token and the device runner bounds only work on a device, so the archive and inventory reads
	// get the activity timeout of the domain here.
	private async Task<T> WithDeadlineAsync<T>(string activity, Func<CancellationToken, Task<T>> body)
	{
		TimeSpan timeout = context.Services.GetRequiredService<IOptionsMonitor<NetTillerActivityOptions>>()
			.Get(context.ServiceKey ?? Options.DefaultName)
			.ActivityTimeout;
		using CancellationTokenSource deadline = new(timeout, context.Services.GetService<TimeProvider>() ?? TimeProvider.System);
		try
		{
			return await body(deadline.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException exception) when (deadline.IsCancellationRequested)
		{
			throw context.Runner.CreateFailure(activity, target: null, DeviceErrorCodes.TIMEOUT, TIMED_OUT, deviceMayHaveChanged: false, exception);
		}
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
		_ => throw new ArgumentOutOfRangeException(nameof(status), status, "The drift status is not one that the activity knows."),
	};

	private ComplianceScanOperations Operations(string activity) => new(
		context.Services,
		context.ServiceKey,
		(refused, reason, cause) => context.Runner.CreateFailure(
			activity, target: null, refused ? DeviceErrorCodes.UNSUPPORTED : DeviceErrorCodes.UNKNOWN, reason, deviceMayHaveChanged: false, cause));

	private ComplianceScanV1 Summarize(ComplianceScanFindings found, ComplianceScanActivityRequestV1 request)
	{
		(ConfigArchiveAddResult capture, ComplianceDeviceReport? report, ConfigDrift? drift) = found;
		IReadOnlyList<ComplianceRuleResult> failed = ComplianceScanOperations.FailedRules(report);
		bool evidenceAllowed = context.Services.GetRequiredService<IOptionsMonitor<ComplianceActivityOptions>>()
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
			FailedRuleIds = [.. failed.Take(ComplianceActivityConstants.MAX_FAILED_RULE_IDS).Select(static result => result.RuleId)],
			Evidence = request.IncludeEvidence && evidenceAllowed ? Evidence(failed) : [],
		};
	}

	private List<ComplianceEvidenceV1> Evidence(IReadOnlyList<ComplianceRuleResult> failed) =>
	[
		.. failed
			.SelectMany(static result => result.Evidence, static (result, line) => (result.RuleId, Line: line))
			.Take(ComplianceActivityConstants.MAX_EVIDENCE_LINES)
			.Select(found => new ComplianceEvidenceV1(found.RuleId, found.Line.LineNumber, context.Runner.Scrub(ComplianceScanOperations.WholeWords(found.Line.Line)))),
	];
}
