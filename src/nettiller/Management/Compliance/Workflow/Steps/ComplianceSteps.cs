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
	// Fixed texts: the reason of a failed step is kept in the workflow history, so it names no device and no address.
	private const string UNKNOWN_SOURCE = "No inventory source of this name is registered.";

	private const string SOURCE_FAILED = "The inventory source could not be listed.";

	private const string UNKNOWN_DEVICE = "The inventory source has no device of this name.";

	private const string OTHER_DOMAIN = "The device belongs to another credential domain than the step.";

	private const string INVALID_ENTRY = "The inventory entry of the device is not valid.";

	private const string NO_DEVICE = "No device of the inventory source matches the request.";

	private const string TOO_MANY_DEVICES = "The request matches more devices than one fleet scan takes.";

	private const string UNKNOWN_PACK = "No rule pack of this id is registered for the credential domain.";

	private const string NO_INTENDED = "No intended configuration source is registered for the credential domain.";

	private const string UNKNOWN_DRIFT_MODE = "The drift mode is not one that the step knows.";

	private const string VERSION_GONE = "The archive no longer holds the version that the scan captured.";

	private const string ARCHIVE_FAILED = "The configuration archive could not be read.";

	private static readonly DeviceStepRunOptions _reads = new() { ChangesDevice = false };

	/// <inheritdoc/>
	public async Task<ComplianceListDevicesStepResultV1> ListDevicesAsync(ComplianceListDevicesStepRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		string step = ComplianceWorkflowConstants.STEP_LIST_DEVICES_NAME;
		(_, IReadOnlyList<DeviceInventoryEntry> entries) = await ReadSourceAsync(step, request.Source, cancellationToken).ConfigureAwait(false);
		List<ComplianceDeviceV1> devices =
		[
			.. entries.Where(entry => Passes(entry, request)).Select(static entry => new ComplianceDeviceV1(entry.Name, entry.CredentialDomain)),
		];

		// An empty answer would read as a fleet in which every device is compliant.
		if (devices.Count == 0)
		{
			throw Refuse(step, NO_DEVICE);
		}

		return devices.Count > ComplianceWorkflowConstants.MAX_FLEET_DEVICES
			? throw Refuse(step, TOO_MANY_DEVICES)
			: new ComplianceListDevicesStepResultV1(devices);
	}

	/// <inheritdoc/>
	public async Task<ComplianceReadBaselineStepResultV1> ReadBaselineAsync(ComplianceReadBaselineStepRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		string step = ComplianceWorkflowConstants.STEP_READ_BASELINE_NAME;
		(_, string archiveKey) = await FindDeviceAsync(step, request.Source, request.Device, cancellationToken).ConfigureAwait(false);
		IConfigArchiveStore store = context.Services.GetRequiredKeyedService<IConfigArchiveStore>(context.ServiceKey);
		try
		{
			ConfigArchiveVersion? latest = await store.GetLatestAsync(archiveKey, ToConfigSource(request.ConfigSource), cancellationToken).ConfigureAwait(false);
			return new ComplianceReadBaselineStepResultV1(latest?.VersionId);
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			throw context.Runner.CreateFailure(step, target: null, DeviceErrorCodes.UNKNOWN, ARCHIVE_FAILED, deviceMayHaveChanged: false, exception);
		}
	}

	/// <inheritdoc/>
	public async Task<ComplianceScanStepResultV1> ScanAsync(ComplianceScanStepRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		string step = ComplianceWorkflowConstants.STEP_SCAN_NAME;
		(DeviceInventoryEntry entry, string archiveKey) = await FindDeviceAsync(step, request.Source, request.Device, cancellationToken).ConfigureAwait(false);
		ComplianceRulePack? pack = request.RulePackId is null ? null : RulePack(step, request.RulePackId);
		Func<string, CancellationToken, Task<ConfigDrift?>> compare = Comparison(step, request);
		DeviceTarget target = Target(step, entry);

		return await context.Runner.RunAsync(
			step,
			target,
			async token =>
			{
				ConfigArchiver archiver = context.Services.GetRequiredKeyedService<ConfigArchiver>(context.ServiceKey);
				ConfigArchiveAddResult added = await archiver
					.CaptureAsync(context.Client, target, ToConfigSource(request.ConfigSource), archiveKey, token)
					.ConfigureAwait(false);

				ComplianceDeviceReport? report = pack is null ? null : await EvaluateAsync(added.VersionId, entry, pack, token).ConfigureAwait(false);
				ConfigDrift? drift = await compare(archiveKey, token).ConfigureAwait(false);
				await PublishAsync(report, drift, request.IdempotencyKey, token).ConfigureAwait(false);

				return new ComplianceScanStepResultV1(Summarize(Captured(added, request.Baseline), added.VersionId, report, drift, request.IncludeEvidence));
			},
			_reads,
			cancellationToken).ConfigureAwait(false);
	}

	private static bool Passes(DeviceInventoryEntry entry, ComplianceListDevicesStepRequestV1 request) =>
		HasOneOf(entry, ComplianceAppliesTo.SITE_ATTRIBUTE, request.Sites)
		&& HasOneOf(entry, ComplianceAppliesTo.ROLE_ATTRIBUTE, request.Roles)
		&& HasATag(entry, request.Tags);

	private static bool HasOneOf(DeviceInventoryEntry entry, string attribute, IReadOnlyList<string> wanted) =>
		wanted.Count == 0 || (entry.Attributes.TryGetValue(attribute, out string? value) && wanted.Contains(value, StringComparer.OrdinalIgnoreCase));

	private static bool HasATag(DeviceInventoryEntry entry, IReadOnlyList<string> wanted) =>
		wanted.Count == 0
		|| (entry.Attributes.TryGetValue(ComplianceAppliesTo.TAGS_ATTRIBUTE, out string? value)
			&& value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(tag => wanted.Contains(tag, StringComparer.OrdinalIgnoreCase)));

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

	// An earlier delivery may have archived the configuration and then failed, and the store says "unchanged" to the next.
	// The version read before the first delivery still tells that the scan added one.
	private static ComplianceCaptureStatus Captured(ConfigArchiveAddResult added, ComplianceReadBaselineStepResultV1? baseline) =>
		added.Status == ConfigArchiveAddStatus.Added || (baseline is not null && !string.Equals(baseline.VersionId, added.VersionId, StringComparison.Ordinal))
			? ComplianceCaptureStatus.Added
			: ComplianceCaptureStatus.Unchanged;

	private StepFailureException Refuse(string step, string reason) =>
		context.Runner.CreateFailure(step, target: null, DeviceErrorCodes.UNSUPPORTED, reason, deviceMayHaveChanged: false);

	// The entry of a device of the step's own domain, and the key its versions are kept under.
	[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "The archive key of a device without one is its source and its name in lower case.")]
	private async Task<(DeviceInventoryEntry Entry, string ArchiveKey)> FindDeviceAsync(string step, string sourceName, string device, CancellationToken cancellationToken)
	{
		(string source, IReadOnlyList<DeviceInventoryEntry> entries) = await ReadSourceAsync(step, sourceName, cancellationToken).ConfigureAwait(false);
		DeviceInventoryEntry entry = entries.FirstOrDefault(candidate => string.Equals(candidate.Name, device, StringComparison.OrdinalIgnoreCase))
			?? throw Refuse(step, UNKNOWN_DEVICE);

		// The target of an entry does not carry its domain, so this is the only place that can keep a device from being
		// reached with the credentials and the redaction settings of another domain.
		if (!string.Equals(entry.CredentialDomain, context.ServiceKey, StringComparison.Ordinal))
		{
			throw Refuse(step, OTHER_DOMAIN);
		}

		return (entry, string.IsNullOrWhiteSpace(entry.DeviceKey) ? source + "/" + entry.Name.ToLowerInvariant() : entry.DeviceKey);
	}

	private async Task<(string Source, IReadOnlyList<DeviceInventoryEntry> Entries)> ReadSourceAsync(string step, string name, CancellationToken cancellationToken)
	{
		IDeviceInventorySource source = context.Services.GetService<InventorySourceRegistry>()?.Find(name)
			?? throw Refuse(step, UNKNOWN_SOURCE);
		try
		{
			ComplianceInventoryCache cache = context.Services.GetRequiredService<ComplianceInventoryCache>();
			return (source.Name, await cache.ListAsync(source, cancellationToken).ConfigureAwait(false));
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			throw context.Runner.CreateFailure(step, target: null, DeviceErrorCodes.UNKNOWN, SOURCE_FAILED, deviceMayHaveChanged: false, exception);
		}
	}

	private ComplianceRulePack RulePack(string step, string id) =>
		context.Services.GetKeyedServices<ComplianceRulePack>(context.ServiceKey)
			.FirstOrDefault(pack => string.Equals(pack.Id, id, StringComparison.OrdinalIgnoreCase))
		?? throw Refuse(step, UNKNOWN_PACK);

	// Picks the comparison before the device is contacted, so that a request that cannot be answered opens no session.
	private Func<string, CancellationToken, Task<ConfigDrift?>> Comparison(string step, ComplianceScanStepRequestV1 request)
	{
		ConfigSource source = ToConfigSource(request.ConfigSource);
		ConfigDriftAnalyzer Analyzer() => context.Services.GetRequiredKeyedService<ConfigDriftAnalyzer>(context.ServiceKey);
		switch (request.DriftMode)
		{
			case ComplianceDriftMode.None:
				return static (_, _) => Task.FromResult<ConfigDrift?>(null);

			case ComplianceDriftMode.AgainstPrevious:
				return async (key, token) => await Analyzer().AgainstPreviousAsync(key, source, token).ConfigureAwait(false);

			case ComplianceDriftMode.AgainstIntended:
				IIntendedConfigSource intended = context.Services.GetKeyedService<IIntendedConfigSource>(context.ServiceKey)
					?? throw Refuse(step, NO_INTENDED);
				return async (key, token) => await Analyzer().AgainstIntendedAsync(key, intended, source, token).ConfigureAwait(false);

			default:
				throw Refuse(step, UNKNOWN_DRIFT_MODE);
		}
	}

	private DeviceTarget Target(string step, DeviceInventoryEntry entry)
	{
		try
		{
			return entry.ToTarget();
		}
		catch (InvalidOperationException)
		{
			throw Refuse(step, INVALID_ENTRY);
		}
	}

	private async Task<ComplianceDeviceReport> EvaluateAsync(string versionId, DeviceInventoryEntry entry, ComplianceRulePack pack, CancellationToken cancellationToken)
	{
		IConfigArchiveStore store = context.Services.GetRequiredKeyedService<IConfigArchiveStore>(context.ServiceKey);
		ConfigArchiveVersion version = await store.GetAsync(versionId, cancellationToken).ConfigureAwait(false)
			?? throw new InvalidOperationException(VERSION_GONE);
		return ComplianceEvaluator.Evaluate(version, new ComplianceDeviceFacts { Attributes = entry.Attributes }, pack);
	}

	private async Task PublishAsync(ComplianceDeviceReport? report, ConfigDrift? drift, string idempotencyKey, CancellationToken cancellationToken)
	{
		if (report is null && drift is null)
		{
			return;
		}

		foreach (IComplianceScanSink sink in context.Services.GetKeyedServices<IComplianceScanSink>(context.ServiceKey))
		{
			await sink.PublishAsync(report, drift, idempotencyKey, cancellationToken).ConfigureAwait(false);
		}
	}

	private ComplianceScanV1 Summarize(ComplianceCaptureStatus capture, string versionId, ComplianceDeviceReport? report, ConfigDrift? drift, bool evidenceAsked)
	{
		ComplianceRuleResult[] failed = report is null ? [] : [.. report.Results.Where(static result => result.Outcome == ComplianceOutcome.Failed)];
		bool evidenceAllowed = context.Services.GetRequiredService<IOptionsMonitor<ComplianceStepOptions>>()
			.Get(context.ServiceKey ?? Options.DefaultName)
			.AllowEvidence;

		return new ComplianceScanV1(capture, versionId)
		{
			Drift = drift is null ? null : ToContract(drift.Status),
			AddedCount = drift?.AddedCount ?? 0,
			RemovedCount = drift?.RemovedCount ?? 0,
			Rules = report is null
				? null
				: new ComplianceRuleCountsV1(report.Counts.Passed, report.Counts.Failed, report.Counts.NotApplicable, report.Counts.Error),
			FailedRuleIds = [.. failed.Take(ComplianceWorkflowConstants.MAX_FAILED_RULE_IDS).Select(static result => result.RuleId)],
			Evidence = evidenceAsked && evidenceAllowed ? Evidence(failed) : [],
		};
	}

	private List<ComplianceEvidenceV1> Evidence(ComplianceRuleResult[] failed) =>
	[
		.. failed
			.SelectMany(static result => result.Evidence, static (result, line) => (result.RuleId, Line: line))
			.Take(ComplianceWorkflowConstants.MAX_EVIDENCE_LINES)
			.Select(found => new ComplianceEvidenceV1(found.RuleId, found.Line.LineNumber, context.Runner.Scrub(found.Line.Line))),
	];
}
