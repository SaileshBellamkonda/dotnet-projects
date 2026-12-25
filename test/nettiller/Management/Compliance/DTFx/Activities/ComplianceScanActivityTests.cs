// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.DTFx.Activities;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ComplianceScanActivityTests
{
	private const string DEVICE = "edge-1";

	private const string KEY = "round-1.edge-1";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task ScanAsync_OfADevice_ArchivesItsConfigurationAndCountsTheRules()
	{
		await using ComplianceActivityHost host = Host();

		ComplianceScanV1 scan = (await host.Activities().ScanAsync(Request())).Scan;

		ConfigArchiveVersion? latest = await host.Archive().GetLatestAsync("cmdb-" + DEVICE, ConfigSource.Running, Ct);
		Assert.NotNull(latest);
		Assert.Equal(latest.VersionId, scan.ArchiveVersionId);
		Assert.Equal(ComplianceCaptureStatus.Added, scan.Capture);
		Assert.Equal(ComplianceDriftStatus.NoBaseline, scan.Drift);
		Assert.Equal(new ComplianceRuleCountsV1(Passed: 1, Failed: 1, NotApplicable: 0, Error: 0), scan.Rules);
		Assert.Equal([SampleConfiguration.NO_TELNET], scan.FailedRuleIds);

		(ComplianceDeviceReport? report, ConfigDrift? drift, string key) = Assert.Single(host.Sink().Published);
		Assert.NotNull(report);
		Assert.Equal("cmdb-" + DEVICE, report.DeviceKey);
		Assert.NotNull(drift);
		Assert.Equal(KEY, key);
	}

	/// <summary>A scan looks at a device and never changes it.</summary>
	[Fact]
	public async Task ScanAsync_OfADevice_SendsOnlyReadCommands()
	{
		await using ComplianceActivityHost host = Host();

		_ = await host.Activities().ScanAsync(Request());

		Assert.Contains(host.DefaultFleet.Writes, static line => line.StartsWith("show running-config", StringComparison.Ordinal));
		Assert.All(host.DefaultFleet.Writes, static line => Assert.True(
			line is "" or "exit" || line.StartsWith("show ", StringComparison.Ordinal) || line.StartsWith("terminal ", StringComparison.Ordinal),
			$"A scan sent '{line}'."));
	}

	/// <summary>The result goes into the history of the orchestration, so it carries no line of the device and no way to reach it.</summary>
	[Fact]
	public async Task ScanAsync_Result_HoldsNoConfigurationTextHostOrCredential()
	{
		await using ComplianceActivityHost host = Host();

		ComplianceScanActivityResultV1 result = await host.Activities().ScanAsync(Request());

		string json = JsonSerializer.Serialize(result);
		Assert.All(
			[
				"transport input", "snmp-server", "branch-token", "service password-encryption", "line vty",
				SampleConfiguration.COMMUNITY, SampleConfiguration.BRANCH_TOKEN, ComplianceActivityHost.HostOf(DEVICE),
				ComplianceActivityHost.DEFAULT_USER, ComplianceActivityHost.DEFAULT_PASSWORD,
			],
			text => Assert.DoesNotContain(text, json, StringComparison.OrdinalIgnoreCase));
	}

	/// <summary>Asking is not enough: a line of evidence reaches the history only when the host allows it.</summary>
	[Fact]
	public async Task ScanAsync_AskingForEvidenceThatTheHostDidNotEnable_GivesNone()
	{
		await using ComplianceActivityHost host = Host();

		ComplianceScanV1 scan = (await host.Activities().ScanAsync(Request() with { IncludeEvidence = true })).Scan;

		Assert.Equal([SampleConfiguration.NO_TELNET], scan.FailedRuleIds);
		Assert.Empty(scan.Evidence);
	}

	/// <summary>
	/// A host that allows evidence gets the lines of the failed rules when a request asks, redacted as the archive keeps
	/// them. The switch belongs to one domain.
	/// </summary>
	[Fact]
	public async Task ScanAsync_WithEvidenceEnabledByTheHost_GivesTheLinesOfTheFailedRules()
	{
		await using ComplianceActivityHost host = new(
			[new(ComplianceActivityHost.SOURCE, ComplianceActivityHost.Entry(DEVICE), ComplianceActivityHost.Entry("edge-2", ComplianceActivityHost.BRANCH))],
			defaultOptions: static options => options.AllowEvidence = true);

		ComplianceScanV1 asked = (await host.Activities().ScanAsync(Request() with { IncludeEvidence = true })).Scan;
		ComplianceScanV1 notAsked = (await host.Activities().ScanAsync(Request())).Scan;
		ComplianceScanV1 otherDomain = (await host.Activities(ComplianceActivityHost.BRANCH).ScanAsync(
			Request() with { Device = "edge-2", CredentialDomain = ComplianceActivityHost.BRANCH, IncludeEvidence = true })).Scan;

		ComplianceEvidenceV1 line = Assert.Single(asked.Evidence);
		Assert.Equal(SampleConfiguration.NO_TELNET, line.RuleId);
		Assert.Equal(SampleConfiguration.TELNET_LINE.Trim(), line.Line.Trim());
		Assert.True(line.LineNumber > 0);
		Assert.Empty(notAsked.Evidence);
		Assert.Equal([SampleConfiguration.NO_TELNET], otherDomain.FailedRuleIds);
		Assert.Empty(otherDomain.Evidence);
	}

	/// <summary>The history has to stay small, so a scan sends a fixed number of lines at most.</summary>
	[Fact]
	public async Task ScanAsync_WithMoreEvidenceThanAResultHolds_CapsItsLines()
	{
		string lines = string.Concat(Enumerable.Range(1, ComplianceActivityConstants.MAX_EVIDENCE_LINES).Select(static _ => SampleConfiguration.TELNET_LINE + "\r\n"));
		await using ComplianceActivityHost host = new(
			[Source()],
			pack: """
				{ "id": "lab", "version": "1.0", "rules": [
					{ "id": "no-telnet", "title": "No Telnet", "severity": "high", "check": { "kind": "absent", "regex": "^transport input telnet" } },
					{ "id": "no-vty", "title": "No terminal lines", "severity": "low", "check": { "kind": "absent", "regex": "^line vty" } }
				] }
				""",
			defaultOptions: static options => options.AllowEvidence = true);
		host.DefaultFleet.DefaultConfiguration = SampleConfiguration.TEXT.Replace("end\r\n", lines + "end\r\n", StringComparison.Ordinal);

		ComplianceScanV1 scan = (await host.Activities().ScanAsync(Request() with { IncludeEvidence = true })).Scan;

		Assert.Equal(2, scan.FailedRuleIds.Count);
		Assert.Equal(ComplianceActivityConstants.MAX_EVIDENCE_LINES, scan.Evidence.Count);
	}

	/// <summary>
	/// A long line of evidence is cut, and the secrets of the domain are masked afterwards, which finds a secret only whole. So the
	/// cut falls between words and no part of a secret goes into the history. The password here starts four characters before the
	/// longest line that the evidence holds.
	/// </summary>
	[Fact]
	public async Task ScanAsync_WithASecretAcrossTheCutOfALongLine_KeepsNoPartOfIt()
	{
		string start = SampleConfiguration.TELNET_LINE + " " + new string('x', 508 - SampleConfiguration.TELNET_LINE.Length - 2);
		await using ComplianceActivityHost host = new([Source()], defaultOptions: static options => options.AllowEvidence = true);
		host.DefaultFleet.DefaultConfiguration = SampleConfiguration.TEXT.Replace(
			SampleConfiguration.TELNET_LINE, start + " " + ComplianceActivityHost.DEFAULT_PASSWORD, StringComparison.Ordinal);

		ComplianceScanV1 scan = (await host.Activities().ScanAsync(Request() with { IncludeEvidence = true })).Scan;

		string line = Assert.Single(scan.Evidence).Line;
		Assert.Equal(start, line);
	}

	/// <summary>
	/// The archive answers "unchanged" to every delivery after the one that added the version. With the version that was
	/// read before the first delivery, the scan still says that it added one.
	/// </summary>
	[Fact]
	public async Task ScanAsync_DeliveredAgainWithTheBaseline_StillSaysThatItAddedTheVersion()
	{
		await using ComplianceActivityHost host = Host();
		ComplianceReadBaselineActivityResultV1 baseline = await host.Activities().ReadBaselineAsync(new(ComplianceActivityHost.SOURCE, DEVICE));

		_ = await host.Activities().ScanAsync(Request() with { Baseline = baseline });
		ComplianceScanV1 second = (await host.Activities().ScanAsync(Request() with { Baseline = baseline })).Scan;

		Assert.Null(baseline.VersionId);
		Assert.Equal(ComplianceCaptureStatus.Added, second.Capture);
	}

	/// <summary>
	/// The baseline is what the archive holds, so a scan of an unchanged device says "unchanged" against it. Reading it
	/// contacts no device.
	/// </summary>
	[Fact]
	public async Task ReadBaselineAsync_AfterAScan_GivesItsVersionAndOpensNoSession()
	{
		await using ComplianceActivityHost host = Host();
		ComplianceScanV1 first = (await host.Activities().ScanAsync(Request())).Scan;
		int sessions = host.DefaultFleet.Sessions.Count;

		ComplianceReadBaselineActivityResultV1 baseline = await host.Activities().ReadBaselineAsync(new(ComplianceActivityHost.SOURCE, DEVICE));
		int afterTheRead = host.DefaultFleet.Sessions.Count;
		ComplianceScanV1 again = (await host.Activities().ScanAsync(Request() with { Baseline = baseline })).Scan;

		Assert.Equal(first.ArchiveVersionId, baseline.VersionId);
		Assert.Equal(sessions, afterTheRead);
		Assert.Equal(ComplianceCaptureStatus.Unchanged, again.Capture);
	}

	/// <summary>
	/// An activity can be delivered more than once. The second delivery adds no version and publishes under the same key, so
	/// a sink can drop it. A caller that read no baseline gets the answer of the archive.
	/// </summary>
	[Fact]
	public async Task ScanAsync_DeliveredAgain_GivesUnchangedAndTheSameSinkKey()
	{
		await using ComplianceActivityHost host = Host();

		ComplianceScanV1 first = (await host.Activities().ScanAsync(Request())).Scan;
		ComplianceScanV1 second = (await host.Activities().ScanAsync(Request())).Scan;

		Assert.Equal(ComplianceCaptureStatus.Unchanged, second.Capture);
		Assert.Equal(first.ArchiveVersionId, second.ArchiveVersionId);
		Assert.Equal([KEY, KEY], host.Sink().Published.Select(static published => published.Key));
	}

	/// <summary>
	/// The drift against the previous version is that of the last two versions, so it stays "changed" until the next
	/// change. The capture status is what says that nothing changed since the scan before.
	/// </summary>
	[Fact]
	public async Task ScanAsync_AfterAChange_ReportsItAgainWhileTheCaptureIsUnchanged()
	{
		await using ComplianceActivityHost host = Host();
		_ = await host.Activities().ScanAsync(Request());
		host.DefaultFleet.DefaultConfiguration = SampleConfiguration.TEXT.Replace(
			SampleConfiguration.TELNET_LINE,
			" transport input ssh",
			StringComparison.Ordinal);

		ComplianceScanV1 changed = (await host.Activities().ScanAsync(Request())).Scan;
		ComplianceScanV1 again = (await host.Activities().ScanAsync(Request())).Scan;

		Assert.Equal(ComplianceCaptureStatus.Added, changed.Capture);
		Assert.Equal(ComplianceDriftStatus.Changed, changed.Drift);
		Assert.True(changed.AddedCount > 0);
		Assert.True(changed.RemovedCount > 0);
		Assert.Empty(changed.FailedRuleIds);
		Assert.Equal(ComplianceCaptureStatus.Unchanged, again.Capture);
		Assert.Equal(ComplianceDriftStatus.Changed, again.Drift);
	}

	[Fact]
	public async Task ScanAsync_WithNoRulePack_ReportsTheDriftAlone()
	{
		await using ComplianceActivityHost host = Host();

		ComplianceScanV1 scan = (await host.Activities().ScanAsync(Request() with { RulePackId = null })).Scan;

		Assert.Equal(ComplianceDriftStatus.NoBaseline, scan.Drift);
		Assert.Null(scan.Rules);
		Assert.Empty(scan.FailedRuleIds);
		(ComplianceDeviceReport? report, ConfigDrift? drift, string _) = Assert.Single(host.Sink().Published);
		Assert.Null(report);
		Assert.NotNull(drift);
	}

	[Fact]
	public async Task ScanAsync_WithoutADriftComparison_GivesNoDrift()
	{
		await using ComplianceActivityHost host = Host();

		ComplianceScanV1 scan = (await host.Activities().ScanAsync(Request() with { DriftMode = ComplianceDriftMode.None })).Scan;

		Assert.Null(scan.Drift);
		Assert.Null(Assert.Single(host.Sink().Published).Drift);
	}

	/// <summary>The intended text is the one the host registered for the domain of the activity.</summary>
	[Fact]
	public async Task ScanAsync_AgainstTheIntendedText_ReportsTheDifference()
	{
		string intended = SampleConfiguration.TEXT.Replace(SampleConfiguration.TELNET_LINE, " transport input ssh", StringComparison.Ordinal);
		await using ComplianceActivityHost host = Host(services => services.AddSingleton<IIntendedConfigSource>(new FixedIntended(intended)));

		ComplianceScanV1 scan = (await host.Activities().ScanAsync(Request() with { DriftMode = ComplianceDriftMode.AgainstIntended })).Scan;

		Assert.Equal(ComplianceDriftStatus.Changed, scan.Drift);
	}

	[Fact]
	public async Task ScanAsync_AgainstTheIntendedTextWithoutASourceOfIt_Fails()
	{
		await using ComplianceActivityHost host = Host();

		_ = await ComplianceActivityHost.FailureOfAsync(
			() => host.Activities().ScanAsync(Request() with { DriftMode = ComplianceDriftMode.AgainstIntended }));
	}

	[Fact]
	public async Task ScanAsync_WithARulePackThatIsNotRegistered_Fails()
	{
		await using ComplianceActivityHost host = Host();

		_ = await ComplianceActivityHost.FailureOfAsync(() => host.Activities().ScanAsync(Request() with { RulePackId = "missing" }));
	}

	[Theory]
	[InlineData("missing", DEVICE)]
	[InlineData(ComplianceActivityHost.SOURCE, "missing")]
	public async Task ScanAsync_OfAnUnknownSourceOrDevice_FailsAndOpensNoSession(string source, string device)
	{
		await using ComplianceActivityHost host = Host();

		_ = await ComplianceActivityHost.FailureOfAsync(() => host.Activities().ScanAsync(Request() with { Source = source, Device = device }));

		Assert.Empty(host.DefaultFleet.Sessions);
		Assert.Empty(host.Sink().Published);
	}

	/// <summary>
	/// A device without a key of its own is kept under its source and its name, so two sources that name a device alike
	/// do not share one history.
	/// </summary>
	[Fact]
	public async Task ScanAsync_OfADeviceWithoutAKey_KeepsItUnderItsSourceAndName()
	{
		await using ComplianceActivityHost host = new(
		[
			new("north", ComplianceActivityHost.Entry("Edge-1", keyed: false)),
			new("south", ComplianceActivityHost.Entry("Edge-1", keyed: false)),
		]);

		ComplianceScanV1 north = (await host.Activities().ScanAsync(Request() with { Source = "north", Device = "Edge-1" })).Scan;
		ComplianceScanV1 south = (await host.Activities().ScanAsync(Request() with { Source = "south", Device = "Edge-1" })).Scan;

		Assert.Equal(ComplianceCaptureStatus.Added, north.Capture);
		Assert.Equal(ComplianceCaptureStatus.Added, south.Capture);
		IReadOnlyList<string> keys = await host.Archive().ListDevicesAsync(Ct);
		Assert.Equal(2, keys.Count);
		Assert.Contains(keys, static key => key.Contains("north", StringComparison.Ordinal) && key.Contains("edge-1", StringComparison.Ordinal));
		Assert.Contains(keys, static key => key.Contains("south", StringComparison.Ordinal) && key.Contains("edge-1", StringComparison.Ordinal));
	}

	/// <summary>The result goes into the history, so the list of failed rules stops at a fixed number.</summary>
	[Fact]
	public async Task ScanAsync_WithMoreFailedRulesThanAResultHolds_CapsTheirIds()
	{
		int rules = ComplianceActivityConstants.MAX_FAILED_RULE_IDS + 1;
		string pack = "{\"id\":\"lab\",\"version\":\"1.0\",\"rules\":[" + string.Join(',', Enumerable.Range(1, rules).Select(static number => string.Create(
			CultureInfo.InvariantCulture,
			$"{{\"id\":\"missing-{number}\",\"title\":\"Missing\",\"severity\":\"medium\",\"check\":{{\"kind\":\"present\",\"literal\":\"ntp server {number}\"}}}}"))) + "]}";
		await using ComplianceActivityHost host = new([Source()], pack: pack);

		ComplianceScanV1 scan = (await host.Activities().ScanAsync(Request())).Scan;

		Assert.Equal(rules, scan.Rules?.Failed);
		Assert.Equal(ComplianceActivityConstants.MAX_FAILED_RULE_IDS, scan.FailedRuleIds.Count);
	}

	private static ListInventorySource Source() => new(ComplianceActivityHost.SOURCE, ComplianceActivityHost.Entry(DEVICE));

	private static ComplianceActivityHost Host(Action<IServiceCollection>? services = null) => new([Source()], services);

	private static ComplianceScanActivityRequestV1 Request() => new(ComplianceActivityHost.SOURCE, DEVICE, KEY) { RulePackId = SampleConfiguration.RULE_PACK };

	private sealed class FixedIntended(string text) : IIntendedConfigSource
	{
		public Task<string?> GetAsync(ConfigArchiveEntry current, CancellationToken cancellationToken = default) => Task.FromResult<string?>(text);
	}
}
