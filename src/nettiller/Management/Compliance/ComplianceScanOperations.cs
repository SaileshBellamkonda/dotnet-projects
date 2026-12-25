// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>Which text a scan compares the captured configuration with. The values are those of the contracts of both engines.</summary>
internal enum ComplianceComparisonKind
{
	/// <summary>Nothing is compared.</summary>
	None = 0,

	/// <summary>The version before the latest one.</summary>
	AgainstPrevious = 1,

	/// <summary>The intended text of the host.</summary>
	AgainstIntended = 2,
}

/// <summary>Creates the failure of the engine that runs a scan.</summary>
/// <param name="refused">Whether the request cannot be served; otherwise something that the request relies on failed.</param>
/// <param name="reason">A fixed text that names no device and no address.</param>
/// <param name="cause">The exception behind the failure, or <see langword="null"/>.</param>
/// <returns>The exception to throw.</returns>
internal delegate Exception ComplianceFailureFactory(bool refused, string reason, Exception? cause);

/// <summary>What a scan does with a device, chosen before the device is contacted.</summary>
/// <param name="Entry">The inventory entry of the device.</param>
/// <param name="Target">The device.</param>
/// <param name="Source">The configuration that is scanned.</param>
/// <param name="Pack">The rule pack, or <see langword="null"/> for none.</param>
/// <param name="Compare">Compares the versions that the archive holds under a key.</param>
internal sealed record ComplianceScanPlan(
	DeviceInventoryEntry Entry,
	DeviceTarget Target,
	ConfigSource Source,
	ComplianceRulePack? Pack,
	Func<string, CancellationToken, Task<ConfigDrift?>> Compare);

/// <summary>What one scan found, before a layer writes it as its own contract.</summary>
/// <param name="Capture">What the archive did with the configuration.</param>
/// <param name="Report">How the rules came out, or <see langword="null"/> without a rule pack.</param>
/// <param name="Drift">What the comparison found, or <see langword="null"/> without one.</param>
internal sealed record ComplianceScanFindings(ConfigArchiveAddResult Capture, ComplianceDeviceReport? Report, ConfigDrift? Drift);

/// <summary>
/// What the workflow steps and the Durable Task activities of the compliance pack do alike: list the devices of an
/// inventory source, find one of them and scan it. Each layer maps its contract to these and brings its own failures.
/// </summary>
/// <param name="services">The services of the host.</param>
/// <param name="serviceKey">The key of the credential domain, or <see langword="null"/> for the domain without a key.</param>
/// <param name="failure">Creates the failures of the calling layer.</param>
internal sealed class ComplianceScanOperations(IServiceProvider services, string? serviceKey, ComplianceFailureFactory failure)
{
	private const string UNKNOWN_SOURCE = "No inventory source of this name is registered.";

	private const string SOURCE_FAILED = "The inventory source could not be listed.";

	private const string UNKNOWN_DEVICE = "The inventory source has no device of this name.";

	private const string OTHER_DOMAIN = "The device belongs to another credential domain than the scan.";

	private const string INVALID_ENTRY = "The inventory entry of the device is not valid.";

	private const string NO_DEVICE = "No device of the inventory source matches the request.";

	private const string TOO_MANY_DEVICES = "The request matches more devices than one fleet scan takes.";

	private const string UNKNOWN_PACK = "No rule pack of this id is registered for the credential domain.";

	private const string NO_INTENDED = "No intended configuration source is registered for the credential domain.";

	private const string UNKNOWN_DRIFT_MODE = "The drift mode is not one that the scan knows.";

	private const string VERSION_GONE = "The archive no longer holds the version that the scan captured.";

	private const string ARCHIVE_FAILED = "The configuration archive could not be read.";

	/// <summary>Lists the devices of a source that pass every filter.</summary>
	/// <param name="sourceName">The name of the inventory source.</param>
	/// <param name="sites">The sites to keep; empty for all.</param>
	/// <param name="roles">The roles to keep; empty for all.</param>
	/// <param name="tags">The tags of which a device needs one; empty for all.</param>
	/// <param name="maxDevices">The most devices an answer holds.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the entries, of every credential domain.</returns>
	public async Task<IReadOnlyList<DeviceInventoryEntry>> ListDevicesAsync(
		string sourceName,
		IReadOnlyList<string> sites,
		IReadOnlyList<string> roles,
		IReadOnlyList<string> tags,
		int maxDevices,
		CancellationToken cancellationToken = default)
	{
		(_, IReadOnlyList<DeviceInventoryEntry> entries) = await ReadSourceAsync(sourceName, cancellationToken).ConfigureAwait(false);
		List<DeviceInventoryEntry> devices =
		[
			.. entries.Where(entry =>
				HasOneOf(entry, ComplianceAppliesTo.SITE_ATTRIBUTE, sites)
				&& HasOneOf(entry, ComplianceAppliesTo.ROLE_ATTRIBUTE, roles)
				&& HasATag(entry, tags)),
		];

		// An empty answer would read as a fleet in which every device is compliant.
		if (devices.Count == 0)
		{
			throw failure(refused: true, NO_DEVICE, cause: null);
		}

		return devices.Count > maxDevices ? throw failure(refused: true, TOO_MANY_DEVICES, cause: null) : devices;
	}

	/// <summary>Finds a device of the credential domain, and the key its versions are kept under.</summary>
	/// <param name="sourceName">The name of the inventory source.</param>
	/// <param name="device">The name of the device.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the entry and the archive key.</returns>
	[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "The archive key of a device without one is its source and its name in lower case.")]
	public async Task<(DeviceInventoryEntry Entry, string ArchiveKey)> FindDeviceAsync(string sourceName, string device, CancellationToken cancellationToken = default)
	{
		(string source, IReadOnlyList<DeviceInventoryEntry> entries) = await ReadSourceAsync(sourceName, cancellationToken).ConfigureAwait(false);
		DeviceInventoryEntry entry = entries.FirstOrDefault(candidate => string.Equals(candidate.Name, device, StringComparison.OrdinalIgnoreCase))
			?? throw failure(refused: true, UNKNOWN_DEVICE, cause: null);

		// The target of an entry does not carry its domain, so this is the only place that can keep a device from being
		// reached with the credentials and the redaction settings of another domain.
		if (!string.Equals(entry.CredentialDomain, serviceKey, StringComparison.Ordinal))
		{
			throw failure(refused: true, OTHER_DOMAIN, cause: null);
		}

		return (entry, string.IsNullOrWhiteSpace(entry.DeviceKey) ? source + "/" + entry.Name.ToLowerInvariant() : entry.DeviceKey);
	}

	/// <summary>Reads the id of the latest version that the archive holds for a device.</summary>
	/// <param name="archiveKey">The key of the device.</param>
	/// <param name="source">The configuration.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the id, or <see langword="null"/> when the archive holds none.</returns>
	public async Task<string?> LatestVersionIdAsync(string archiveKey, ConfigSource source, CancellationToken cancellationToken = default)
	{
		IConfigArchiveStore store = services.GetRequiredKeyedService<IConfigArchiveStore>(serviceKey);
		try
		{
			ConfigArchiveVersion? latest = await store.GetLatestAsync(archiveKey, source, cancellationToken).ConfigureAwait(false);
			return latest?.VersionId;
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			throw failure(refused: false, ARCHIVE_FAILED, exception);
		}
	}

	/// <summary>Picks the rule pack, the comparison and the target, so that a request that cannot be answered opens no session.</summary>
	/// <param name="entry">The entry of the device.</param>
	/// <param name="rulePackId">The id of the rule pack, or <see langword="null"/> for none.</param>
	/// <param name="comparison">What to compare with.</param>
	/// <param name="source">The configuration.</param>
	/// <returns>The plan of the scan.</returns>
	public ComplianceScanPlan Plan(DeviceInventoryEntry entry, string? rulePackId, ComplianceComparisonKind comparison, ConfigSource source)
	{
		ComplianceRulePack? pack = rulePackId is null
			? null
			: services.GetKeyedServices<ComplianceRulePack>(serviceKey).FirstOrDefault(candidate => string.Equals(candidate.Id, rulePackId, StringComparison.OrdinalIgnoreCase))
				?? throw failure(refused: true, UNKNOWN_PACK, cause: null);
		Func<string, CancellationToken, Task<ConfigDrift?>> compare = Comparison(comparison, source);

		DeviceTarget target;
		try
		{
			target = entry.ToTarget();
		}
		catch (InvalidOperationException)
		{
			throw failure(refused: true, INVALID_ENTRY, cause: null);
		}

		return new ComplianceScanPlan(entry, target, source, pack, compare);
	}

	/// <summary>Captures the configuration of the device, checks it, compares it and hands the result to the sinks.</summary>
	/// <param name="plan">What to do.</param>
	/// <param name="client">The client of the credential domain.</param>
	/// <param name="archiveKey">The key of the device.</param>
	/// <param name="idempotencyKey">The key under which the sinks receive the result.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns what the scan found.</returns>
	public async Task<ComplianceScanFindings> ScanAsync(ComplianceScanPlan plan, INetTillerClient client, string archiveKey, string idempotencyKey, CancellationToken cancellationToken = default)
	{
		ConfigArchiver archiver = services.GetRequiredKeyedService<ConfigArchiver>(serviceKey);
		ConfigArchiveAddResult added = await archiver.CaptureAsync(client, plan.Target, plan.Source, archiveKey, cancellationToken).ConfigureAwait(false);

		ComplianceDeviceReport? report = plan.Pack is null ? null : await EvaluateAsync(added.VersionId, plan.Entry, plan.Pack, cancellationToken).ConfigureAwait(false);
		ConfigDrift? drift = await plan.Compare(archiveKey, cancellationToken).ConfigureAwait(false);

		if (report is not null || drift is not null)
		{
			foreach (IComplianceScanSink sink in services.GetKeyedServices<IComplianceScanSink>(serviceKey))
			{
				await sink.PublishAsync(report, drift, idempotencyKey, cancellationToken).ConfigureAwait(false);
			}
		}

		return new ComplianceScanFindings(added, report, drift);
	}

	/// <summary>Says whether a scan added a version, also when an earlier delivery of the same scan did.</summary>
	/// <param name="capture">What the archive did now.</param>
	/// <param name="baselineRead">Whether the version before the first delivery was read.</param>
	/// <param name="baselineVersionId">That version, or <see langword="null"/> when the archive held none.</param>
	/// <returns><see langword="true"/> when the scan added a version.</returns>
	public static bool Added(ConfigArchiveAddResult capture, bool baselineRead, string? baselineVersionId) =>
		// An earlier delivery may have archived the configuration and then failed, and the store says "unchanged" to the
		// next. The version read before the first delivery still tells that the scan added one.
		capture.Status == ConfigArchiveAddStatus.Added || (baselineRead && !string.Equals(baselineVersionId, capture.VersionId, StringComparison.Ordinal));

	/// <summary>Gets the rules of a report that failed, in the order of the report.</summary>
	/// <param name="report">The report, or <see langword="null"/>.</param>
	/// <returns>The failed results.</returns>
	public static IReadOnlyList<ComplianceRuleResult> FailedRules(ComplianceDeviceReport? report) =>
		report is null ? [] : [.. report.Results.Where(static result => result.Outcome == ComplianceOutcome.Failed)];

	/// <summary>
	/// Drops the last word of a line of evidence that the length cap may have cut. A layer masks the secrets of its domain in
	/// the line afterwards and finds a secret only whole, so no part of a word may stay.
	/// </summary>
	/// <param name="line">The line of evidence.</param>
	/// <returns>The line, or what stands before its last white space when it is as long as the cap.</returns>
	public static string WholeWords(string line) =>
		line.Length < ComplianceEvaluator.MAX_EVIDENCE_LINE_LENGTH ? line : line[..(line.AsSpan().LastIndexOfAny(' ', '\t') + 1)].TrimEnd();

	private static bool HasOneOf(DeviceInventoryEntry entry, string attribute, IReadOnlyList<string> wanted) =>
		wanted.Count == 0 || (entry.Attributes.TryGetValue(attribute, out string? value) && wanted.Contains(value, StringComparer.OrdinalIgnoreCase));

	private static bool HasATag(DeviceInventoryEntry entry, IReadOnlyList<string> wanted) =>
		wanted.Count == 0
		|| (entry.Attributes.TryGetValue(ComplianceAppliesTo.TAGS_ATTRIBUTE, out string? value)
			&& value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(tag => wanted.Contains(tag, StringComparer.OrdinalIgnoreCase)));

	private async Task<(string Source, IReadOnlyList<DeviceInventoryEntry> Entries)> ReadSourceAsync(string name, CancellationToken cancellationToken)
	{
		IDeviceInventorySource source = services.GetService<InventorySourceRegistry>()?.Find(name)
			?? throw failure(refused: true, UNKNOWN_SOURCE, cause: null);
		try
		{
			ComplianceInventoryCache cache = services.GetRequiredService<ComplianceInventoryCache>();
			return (source.Name, await cache.ListAsync(source, cancellationToken).ConfigureAwait(false));
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			throw failure(refused: false, SOURCE_FAILED, exception);
		}
	}

	// Picks the comparison before the device is contacted.
	private Func<string, CancellationToken, Task<ConfigDrift?>> Comparison(ComplianceComparisonKind comparison, ConfigSource source)
	{
		ConfigDriftAnalyzer Analyzer() => services.GetRequiredKeyedService<ConfigDriftAnalyzer>(serviceKey);
		switch (comparison)
		{
			case ComplianceComparisonKind.None:
				return static (_, _) => Task.FromResult<ConfigDrift?>(null);

			case ComplianceComparisonKind.AgainstPrevious:
				return async (key, token) => await Analyzer().AgainstPreviousAsync(key, source, token).ConfigureAwait(false);

			case ComplianceComparisonKind.AgainstIntended:
				IIntendedConfigSource intended = services.GetKeyedService<IIntendedConfigSource>(serviceKey)
					?? throw failure(refused: true, NO_INTENDED, cause: null);
				return async (key, token) => await Analyzer().AgainstIntendedAsync(key, intended, source, token).ConfigureAwait(false);

			default:
				throw failure(refused: true, UNKNOWN_DRIFT_MODE, cause: null);
		}
	}

	private async Task<ComplianceDeviceReport> EvaluateAsync(string versionId, DeviceInventoryEntry entry, ComplianceRulePack pack, CancellationToken cancellationToken)
	{
		IConfigArchiveStore store = services.GetRequiredKeyedService<IConfigArchiveStore>(serviceKey);
		ConfigArchiveVersion version = await store.GetAsync(versionId, cancellationToken).ConfigureAwait(false)
			?? throw new InvalidOperationException(VERSION_GONE);
		return ComplianceEvaluator.Evaluate(version, new ComplianceDeviceFacts { Attributes = entry.Attributes }, pack);
	}
}
