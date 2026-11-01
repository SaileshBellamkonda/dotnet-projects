// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.PaloAlto;

/// <summary>
/// Tests of the data that travels with the PAN-OS driver: the detection fingerprint, the description of the platform, the port-state profile, the configuration family that the platform applies (the family <c>panos</c>, which has no volatile-line pattern of its
/// own, so a device of the platform applies only the patterns every platform shares), and the fact that each of them is in force exactly when the verb that adds the driver was called and is gone, or never was there, when it was not.
/// </summary>
/// <remarks>
/// <para>
/// Every expectation is a fixed literal. The fingerprint and the description are what the platform was written from, so a change to one of them is a change to what the platform recognizes and must be made on purpose. The device that the detection tests play is
/// scripted in the test: it prints the reply of <c>show system info</c> that the row of the theory asks for.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PaloAltoDataTests
{
	private const string DEVICE_TYPE = "paloalto_panos";

	// A configuration that holds a line that a rule of another family drops (the host adds the rule: no built-in pattern is written for a family other than the platform's) and a line that every platform shares (an uptime comment), between ordinary lines.
	private const string MIXED_CONFIG = "hostname fw1\nprobe-line: building\n# uptime 12 days\nend";

	// The family of the rule that the hosts of the tests add for "another family": no platform of the registry has it, so the rule applies to a device type that resolves to every family only.
	private const string OTHER_FAMILY = "probe_rule_family";

	private const string MIXED_CONFIG_WITH_THE_DRIVER = "hostname fw1\nprobe-line: building\nend";

	private const string MIXED_CONFIG_WITHOUT_THE_DRIVER = "hostname fw1\nend";

	// A running configuration as the operational mode prints it, with a trailing blank on one line and a blank line between two blocks: no built-in pattern touches a line of it.
	private const string RUNNING_CONFIG = "version 10.2.0;\ndeviceconfig {\n  system {\n    ip-address 192.0.2.10;\n    hostname fw1;  \n  }\n}\n\nnetwork {\n  interface {\n    ethernet {\n      ethernet1/1 {\n        layer3 {\n          ip {\n            192.0.2.2/30;\n          }\n        }\n      }\n    }\n  }\n}\n";

	private const string RUNNING_CONFIG_NORMALIZED = "version 10.2.0;\ndeviceconfig {\n  system {\n    ip-address 192.0.2.10;\n    hostname fw1;\n  }\n}\n\nnetwork {\n  interface {\n    ethernet {\n      ethernet1/1 {\n        layer3 {\n          ip {\n            192.0.2.2/30;\n          }\n        }\n      }\n    }\n  }\n}";

	// The prompt of a PAN-OS device in operational mode as a generic session sees it, with the line end before it.
	private const string PANOS_PROMPT = "\r\nadmin@PA-VM> ";

	private const string PANOS_UNKNOWN = "Unknown command: show";

	// The fixed text of the problem that a profile added for a platform whose description holds one gets.
	private const string HELD_TEXT = "The description of the platform holds an entry under this key, so this call changed nothing. Update the extension to replace the entry.";

	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies the fingerprint of the platform with fixed literals: one signature, the <c>model:</c> row of the reply to <c>show system info</c>, read as a command reply, matched without regard to letter case, at the priority of a fingerprint that only the platform prints.
	/// </summary>
	[Fact]
	public void Detection_OfThePlatform_HoldsTheModelRowOfTheSystemInformation()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddPaloAltoDriver());

		// Act
		bool described = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		DetectionSignature model = Assert.Single(platform!.Detection);
		Assert.Equal(DetectionSource.Command, model.Source);
		Assert.Equal("show system info", model.Command);
		Assert.Equal(@"model:[ \t]+PA", model.Pattern);
		Assert.Equal(RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, model.Options);
		Assert.Equal(90, model.Priority);
	}

	/// <summary>
	/// Verifies that the description of the platform names it <c>paloalto_panos</c>, gives it no alias, names the template platform and the config family of the platform (<c>panos</c>, so the family is the one of this platform and not every family), and accepts the two
	/// logins that a PAN-OS device offers: the login of the transport and the dialog in the session.
	/// </summary>
	[Fact]
	public void Descriptor_OfThePlatform_HasTheNameNoAliasTheTemplatePlatformTheFamilyAndTheLogins()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddPaloAltoDriver());

		// Act
		bool described = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		Assert.Equal("paloalto_panos", platform!.Name);
		Assert.Empty(platform.Aliases);
		Assert.Equal("paloalto_panos", platform.TemplatePlatform);
		Assert.Equal("panos", platform.ConfigFamily.Name);
		Assert.NotEqual(ConfigFamilyId.All, platform.ConfigFamily);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog], platform.AcceptedLogins);
	}

	/// <summary>
	/// Verifies the session setup of the platform with fixed literals: scripting mode first, then the pager off, then the terminal width of 500 columns, with the roles of the last two, and the command that reads the running configuration.
	/// </summary>
	[Fact]
	public void Descriptor_OfThePlatform_HasTheSetupCommandsInOrderAndTheRunningCommand()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddPaloAltoDriver());

		// Act
		bool described = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		string[] commands = [.. platform!.Setup.Select(static step => step.Command)];
		SetupStepRole[] roles = [.. platform.Setup.Select(static step => step.Role)];
		Assert.Equal(["set cli scripting-mode on", "set cli pager off", "set cli terminal width 500"], commands);
		Assert.Equal([SetupStepRole.Other, SetupStepRole.Paging, SetupStepRole.Width], roles);
		Assert.Equal("show config running", platform.Retrieval.RunningCommand);
	}

	/// <summary>
	/// Verifies that the description of the platform has the escape sequences of the terminal removed from everything the device prints, and logs out with <c>exit</c>: a PAN-OS device prints such sequences when it
	/// redraws a line, and the prompt would not be found behind one.
	/// </summary>
	[Fact]
	public void Descriptor_OfThePlatform_StripsTheEscapeSequencesOfTheTerminalAndLogsOutWithExit()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddPaloAltoDriver());

		// Act
		bool described = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		Assert.True(platform!.Terminal.RemovesEscapeSequences);
		Assert.Equal("exit", platform.Terminal.LogoutCommand);
	}

	/// <summary>
	/// Verifies the configuration and commit model of the platform with fixed literals: a candidate that every administrator shares, entered with <c>configure</c> and left with <c>exit</c>, discarded with <c>revert config</c>, compared with <c>run show config diff</c>, committed
	/// with <c>commit</c> that carries a comment and leaves the configuration mode, and a success only when the device prints that the configuration was committed.
	/// </summary>
	[Fact]
	public void Descriptor_OfThePlatform_HasTheSharedCandidateCommitModel()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddPaloAltoDriver());

		// Act
		bool described = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		Assert.NotNull(platform!.Config);
		Assert.Equal("configure", platform.Config.EnterCommand);
		Assert.Equal("exit", platform.Config.ExitCommand);
		Assert.Equal(CommitModel.Candidate, platform.Commit.Model);
		Assert.Equal(CandidateLifetime.Shared, platform.Commit.Lifetime);
		Assert.Equal("commit", platform.Commit.Command);
		Assert.Equal("revert config", platform.Commit.DiscardCommand);
		Assert.Equal("run show config diff", platform.Commit.CandidateDiffCommand);
		Assert.Equal(CommitFeatures.Comment, platform.Commit.Features);
		Assert.Equal("\"\\", platform.Commit.CommentRejectedCharacters);
		Assert.True(platform.Commit.LeavesModeAfterCommit);
		Assert.Equal(["(?i:Configuration committed successfully)"], platform.Commit.SuccessPatterns);
	}

	/// <summary>
	/// Verifies, for a line that a rule of another family drops, that the normalizer of a host that added the driver keeps it for the device type of the platform: the family <c>panos</c> has no pattern of its own and applies none of the patterns written for another family.
	/// </summary>
	/// <param name="line">A line that a rule that the host added for another family drops.</param>
	[Theory]
	[InlineData("probe-line: building")]
	[InlineData("probe-line: stamp Sat Oct 31 06:25:31 2026")]
	[InlineData("## Last commit: 2026-10-31 06:25:31 UTC by admin")]
	[InlineData("#config-version=FGT60F-6.4.8-FW-build1914-210421:opmode=0:vdom=0:user=admin")]
	[InlineData("probe-line: saved")]
	public void Normalize_OnAHostWithTheDriver_KeepsTheLineOfEveryOtherFamily(string line)
	{
		// Arrange
		string input = $"hostname fw1\n{line}\nend";

		// Act
		string normalized = NormalizerOf(static drivers => drivers.AddPaloAltoDriver(), line).Normalize(input, DEVICE_TYPE);

		// Assert
		Assert.Equal(input, normalized);
	}

	/// <summary>
	/// Verifies, for a line that a rule of another family drops, that a host that did not add the driver drops it for the device type <c>paloalto_panos</c>, which no platform describes there and which therefore applies every family, and that so does a host that added the driver and
	/// removed it again.
	/// </summary>
	/// <param name="line">A line that a rule that the host added for another family drops.</param>
	[Theory]
	[InlineData("probe-line: building")]
	[InlineData("probe-line: stamp Sat Oct 31 06:25:31 2026")]
	[InlineData("probe-line: saved")]
	public void Normalize_WithoutTheDriver_DropsTheLineOfEveryFamily(string line)
	{
		// Arrange
		string input = $"hostname fw1\n{line}\nend";

		// Act
		string never = NormalizerOf(null, line).Normalize(input, DEVICE_TYPE);
		string removed = NormalizerOf(static drivers => drivers.AddPaloAltoDriver().RemovePaloAltoDriver(), line).Normalize(input, DEVICE_TYPE);

		// Assert
		Assert.Equal("hostname fw1\nend", never);
		Assert.Equal("hostname fw1\nend", removed);
	}

	/// <summary>
	/// Verifies, for a line that every platform shares, that it is dropped for the device type of the platform with the driver and without it: the family of the platform applies the patterns every platform shares and no others.
	/// </summary>
	/// <param name="line">An uptime comment, the shape that the shared pattern drops.</param>
	[Theory]
	[InlineData("# uptime 12 days")]
	[InlineData("! System uptime 3 weeks")]
	[InlineData("; up time 4")]
	public void Normalize_OnAHostWithTheDriver_DropsTheLineThatEveryPlatformShares(string line)
	{
		// Arrange
		string input = $"hostname fw1\n{line}\nend";

		// Act
		string with = NormalizerOf(static drivers => drivers.AddPaloAltoDriver()).Normalize(input, DEVICE_TYPE);
		string without = NormalizerOf(null).Normalize(input, DEVICE_TYPE);

		// Assert
		Assert.Equal("hostname fw1\nend", with);
		Assert.Equal("hostname fw1\nend", without);
	}

	/// <summary>
	/// Verifies the two lines together: the text that holds a line of another family and a shared line is normalized to the text that keeps the first and drops the second with the driver, and to the text that drops both without it. The row of the theories above, in one text.
	/// </summary>
	[Fact]
	public void Normalize_OfAMixedConfig_DependsOnTheDriverOnlyForTheLineOfAnotherFamily()
	{
		// Act
		string with = NormalizerOf(static drivers => drivers.AddPaloAltoDriver(), "probe-line: building").Normalize(MIXED_CONFIG, DEVICE_TYPE);
		string without = NormalizerOf(null, "probe-line: building").Normalize(MIXED_CONFIG, DEVICE_TYPE);

		// Assert
		Assert.Equal(MIXED_CONFIG_WITH_THE_DRIVER, with);
		Assert.Equal(MIXED_CONFIG_WITHOUT_THE_DRIVER, without);
	}

	/// <summary>
	/// Verifies that the driver changes no hash: a running configuration of a PAN-OS device is normalized to the same text with the driver, without it, after the removal, and by the normalizer that is made with the public constructor, because no built-in pattern of any
	/// family matches a line of it.
	/// </summary>
	[Fact]
	public void Normalize_OfARunningConfig_IsTheSameWithAndWithoutTheDriver()
	{
		// Act
		string with = NormalizerOf(static drivers => drivers.AddPaloAltoDriver()).Normalize(RUNNING_CONFIG, DEVICE_TYPE);
		string without = NormalizerOf(null).Normalize(RUNNING_CONFIG, DEVICE_TYPE);
		string removed = NormalizerOf(static drivers => drivers.AddPaloAltoDriver().RemovePaloAltoDriver()).Normalize(RUNNING_CONFIG, DEVICE_TYPE);
		string publicConstructor = new ConfigNormalizer().Normalize(RUNNING_CONFIG, DEVICE_TYPE);

		// Assert
		Assert.Equal(RUNNING_CONFIG_NORMALIZED, with);
		Assert.Equal(RUNNING_CONFIG_NORMALIZED, without);
		Assert.Equal(RUNNING_CONFIG_NORMALIZED, removed);
		Assert.Equal(RUNNING_CONFIG_NORMALIZED, publicConstructor);
	}

	/// <summary>
	/// Verifies that the verbs add and take out no configuration rule: the feature log of a host that added the driver holds no record on the configuration rule seam that the host without it does not hold.
	/// </summary>
	[Fact]
	public void AddPaloAltoDriver_OnAHost_WritesNoConfigRule()
	{
		// Act
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddPaloAltoDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		ServiceCollection plain = new();
		_ = plain.AddNetTiller();
		using ServiceProvider plainProvider = plain.BuildServiceProvider();
		FeatureCatalog plainCatalog = plainProvider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Contains(plainCatalog.Effective, static record => record.Seam == FeatureSeams.CONFIG_RULE);
		Assert.Equal(
			[.. plainCatalog.Effective.Where(static record => record.Seam == FeatureSeams.CONFIG_RULE).Select(static record => record.Key)],
			[.. catalog.Effective.Where(static record => record.Seam == FeatureSeams.CONFIG_RULE).Select(static record => record.Key)]);
		Assert.Equal(plainCatalog.History.Count(static record => record.Seam == FeatureSeams.CONFIG_RULE), catalog.History.Count(static record => record.Seam == FeatureSeams.CONFIG_RULE));
	}

	/// <summary>
	/// Verifies that the port-state profile of the platform comes with the driver: a host that added the driver reads it from the registry, with the status command, the three diagnostic commands, no change line and no state pattern (the profile is diagnostics only), and
	/// the commit flags of a shared candidate, and a host that did not add the driver, or removed it again, has none.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheDriver_IsInTheRegistryOfAHostThatAddedItAndOnlyThere()
	{
		// Act
		ResolvedPortStateProfile? added = RegistryOf(static drivers => drivers.AddPaloAltoDriver()).GetPortStateProfile(DEVICE_TYPE);
		ResolvedPortStateProfile? never = RegistryOf(null).GetPortStateProfile(DEVICE_TYPE);
		ResolvedPortStateProfile? removed = RegistryOf(static drivers => drivers.AddPaloAltoDriver().RemovePaloAltoDriver()).GetPortStateProfile(DEVICE_TYPE);

		// Assert
		Assert.NotNull(added);
		Assert.Equal("show interface {interface}", added.Profile.StatusCommand);
		Assert.Equal(["show interface {interface}", "show counter interface {interface}", "show lldp neighbors {interface}"], added.Profile.DiagnosticCommands);
		Assert.False(added.Profile.SupportsRemediation);
		Assert.Empty(added.Profile.ShutdownCommands);
		Assert.Empty(added.Profile.NoShutdownCommands);
		Assert.Empty(added.Profile.AdminDownPatterns);
		Assert.Empty(added.Profile.OperUpPatterns);
		Assert.Empty(added.Profile.OperDownPatterns);
		Assert.Empty(added.Profile.ErrDisabledPatterns);
		Assert.Equal(["Server error : Interface '[^'\\r\\n]*' not found"], added.Profile.NotFoundPatterns);
		Assert.Empty(added.Profile.ManagementInterfacePatterns);
		Assert.Null(added.Profile.NamePattern);
		Assert.True(added.CommitAfter);
		Assert.True(added.SharedCandidate);
		Assert.Null(never);
		Assert.Null(removed);
	}

	/// <summary>
	/// Verifies that the profile is part of the description of the platform and not an attachment of the verb: the description holds the entry under the key of the port-state profile, so a host that replaces the profile with the update verb of the profiles package
	/// finds one to replace.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheDriver_IsAnEntryOfTheDescriptionOfThePlatform()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddPaloAltoDriver());

		// Act
		bool described = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		Assert.True(platform!.Extensions.ContainsKey("port-state"));
		Assert.True(platform.TryGetExtension("port-state", out PortStateProfile? profile));
		Assert.Equal("show interface {interface}", profile.StatusCommand);
	}

	/// <summary>
	/// Verifies that a host that adds a port-state profile for the platform while the driver is registered gets a start-up problem and no change, because the description of the platform already holds a profile, and that the update verb of the profiles package replaces
	/// the profile without a problem: the one finding, unfiltered, is the problem with the fixed text under the owner of the profiles package, it is the one open problem, the options of the container refuse to start with its text, and the profile read from the registry
	/// stays the one of the driver; with the update verb there is no finding and the read profile is the replacement.
	/// </summary>
	[Fact]
	public void AddPortStateProfile_ForThePlatformOfTheDriver_IsAStartupProblemAndTheUpdateVerbReplacesTheProfile()
	{
		// Arrange
		PortStateProfile held = ProfileOfTheDriver();
		PortStateProfile replacement = held with { EmptyReplyIsNotFound = true };
		ServiceCollection added = new();
		_ = added.AddNetTiller().ConfigureDrivers(drivers => drivers.AddPaloAltoDriver().AddPortStateProfile(DEVICE_TYPE, replacement));
		ServiceCollection updated = new();
		_ = updated.AddNetTiller().ConfigureDrivers(drivers => drivers.AddPaloAltoDriver().UpdatePortStateProfile(DEVICE_TYPE, replacement));
		using ServiceProvider addedProvider = added.BuildServiceProvider();
		using ServiceProvider updatedProvider = updated.BuildServiceProvider();
		FeatureCatalog addedCatalog = addedProvider.GetRequiredService<FeatureCatalog>();
		FeatureCatalog updatedCatalog = updatedProvider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => addedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		_ = updatedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		FeatureFinding problem = new(FeatureSeams.PLATFORM_DATA, "extension.paloalto_panos.port-state", null, FeatureSeverity.Problem, HELD_TEXT, "GoldBull.NetTiller.Profiles");
		Assert.Equal([problem], addedCatalog.Findings);
		Assert.Equal([problem], addedCatalog.OpenProblems);
		Assert.Equal(["NetTiller feature problem on the seam 'platform-data' (key 'extension.paloalto_panos.port-state'): " + HELD_TEXT], failure.Failures);
		Assert.False(addedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(DEVICE_TYPE)!.Profile.EmptyReplyIsNotFound);
		Assert.Empty(updatedCatalog.Findings);
		Assert.Empty(updatedCatalog.OpenProblems);
		Assert.True(updatedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(DEVICE_TYPE)!.Profile.EmptyReplyIsNotFound);
	}

	/// <summary>
	/// Verifies the detection end to end for a model that starts with the letters PA, in any letter case and after a blank or a tab (the model of a firewall, the virtual one, the management appliance Panorama): the registry of a host that added the driver reports PAN-OS
	/// for the device at the accuracy of a fingerprint that only the platform prints, and the registry of a host that did not add it reports no such platform, because the detector reads the fingerprints from the descriptions of the registry only.
	/// </summary>
	/// <param name="modelRow">The <c>model:</c> row of the reply of the device to <c>show system info</c>.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("model: PA-3220")]
	[InlineData("model: PA-VM")]
	[InlineData("model: Panorama")]
	[InlineData("model: pa-3220")]
	[InlineData("Model:\tPA-5220")]
	public async Task Detect_AModelThatStartsWithPA_IsReportedOnlyByAHostThatAddedTheDriver(string modelRow)
	{
		// Arrange
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddPaloAltoDriver());
		DeviceDriverRegistry without = RegistryOf(null);

		// Act
		DeviceTypeDetectionResult found = await DetectAsync(with, modelRow);
		DeviceTypeDetectionResult missed = await DetectAsync(without, modelRow);

		// Assert
		Assert.Equal(DEVICE_TYPE, found.BestMatch);
		Assert.Equal(90, found.BestAccuracy);
		Assert.Contains(found.Candidates, static candidate => candidate.DeviceType == DEVICE_TYPE);
		Assert.NotEqual(DEVICE_TYPE, missed.BestMatch);
		Assert.DoesNotContain(missed.Candidates, static candidate => candidate.DeviceType == DEVICE_TYPE);
	}

	/// <summary>
	/// Verifies that the fingerprint is strict: a model of the M-series appliances, a model whose letters PA do not start the name, and a row with no blank between the colon and the name are not PAN-OS, also for a host that added the driver.
	/// </summary>
	/// <param name="modelRow">The <c>model:</c> row of the reply of the device to <c>show system info</c>.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("model: M-600")]
	[InlineData("model: XPA-1")]
	[InlineData("model:PA-3220")]
	public async Task Detect_AModelThatDoesNotStartWithPA_IsNotReportedAsPanOs(string modelRow)
	{
		// Arrange
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddPaloAltoDriver());

		// Act
		DeviceTypeDetectionResult result = await DetectAsync(with, modelRow);

		// Assert
		Assert.NotEqual(DEVICE_TYPE, result.BestMatch);
		Assert.DoesNotContain(result.Candidates, static candidate => candidate.DeviceType == DEVICE_TYPE);
	}

	private static PortStateProfile ProfileOfTheDriver()
	{
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddPaloAltoDriver());
		Assert.True(registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform));
		Assert.True(platform.TryGetExtension("port-state", out PortStateProfile? profile));
		return profile;
	}

	private async Task<DeviceTypeDetectionResult> DetectAsync(DeviceDriverRegistry registry, string modelRow)
	{
		string systemInfo = "hostname: fw1\r\nip-address: 192.0.2.10\r\n" + modelRow + "\r\nserial: 000000000000\r\nsw-version: 10.2.3\r\noperational-mode: normal";
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, PANOS_PROMPT);
		_ = transport.Emit(PANOS_PROMPT);
		transport.Responder = write =>
		{
			string command = write.TrimEnd('\r', '\n');
			string output = command == "show system info" ? systemInfo : PANOS_UNKNOWN;
			return [new ScriptChunk(command + "\r\n" + output + "\r\n" + PANOS_PROMPT)];
		};

		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		SignatureDeviceTypeDetector detector = new(registry, _time);
		return await detector.DetectAsync(session, null, new DeviceTypeDetectionOptions(), TestSessions.Token);
	}

	// The normalizer of a host with the drivers of the callback; with a line of another family, also with a rule that drops exactly that line for a family that no platform has.
	private static ConfigNormalizer NormalizerOf(Action<IDriversBuilder>? configure, string? lineOfAnotherFamily = null)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		if (configure is not null)
		{
			_ = builder.ConfigureDrivers(configure);
		}

		if (lineOfAnotherFamily is not null)
		{
			FamilyVolatileLineRule otherFamilyRule = new(ConfigFamilyId.FromName(OTHER_FAMILY), "^" + Regex.Escape(lineOfAnotherFamily) + "$", "A line of another family.");
			_ = builder.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(otherFamilyRule));
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<ConfigNormalizer>();
	}

	private static DeviceDriverRegistry RegistryOf(Action<IDriversBuilder>? configure)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		if (configure is not null)
		{
			_ = builder.ConfigureDrivers(configure);
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<DeviceDriverRegistry>();
	}
}
