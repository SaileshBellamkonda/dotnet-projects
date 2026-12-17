// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Frr;

/// <summary>
/// Tests of the data of the FRR platform with fixed literals: the description of the platform (name, no alias, config family, prompt, mode rule, session setup, retrieval, configuration mode, rejection pattern and save), the two fingerprints that detect FRRouting and their
/// priority, the port-state profile, and the fact that the platform changes no configuration text.
/// </summary>
/// <remarks>
/// <para>
/// Every expected value is a literal written out here and never a constant of the package, so a change of the package is a deliberate change of a test. The patterns are exercised with text rows that take the shapes the pattern must take and the look-alikes it must refuse: the bound
/// at the end of the text or the start of a line, a blank at the end, text after the pattern in the same chunk, the letter case, and the gaps made of tabs.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class FrrDataTests
{
	private const string KEY = "frr";

	private const string HOST_PROMPT = "\r\nn1# ";

	// The family of the rule that the hosts of these tests add for "another family": no platform has it, so the rule applies to a device type that resolves to every family only.
	private const string OTHER_FAMILY = "probe_rule_family";

	// The line that the rule of another family drops.
	private const string OTHER_FAMILY_LINE = "# probe 5";

	// A configuration that holds a line only another family drops and a line of the FRR text, which no family drops.
	private const string MIXED_CONFIG = OTHER_FAMILY_LINE + "\nfrr version 10.7.1_git\nhostname n1\nend";

	private const string MIXED_CONFIG_NORMALIZED = "frr version 10.7.1_git\nhostname n1\nend";

	private const string VERSION_REPLY = "FRRouting 10.7.1_git (n1) on Linux(6.8.0-generic).\r\nCopyright 1996-2005 Kunihiro Ishiguro, et al.";

	private const string UNKNOWN_REPLY = "% Unknown command: x";

	// The text of the answer to a command that is cut short or matches more than one command, written out here so that a change of one character in the package is a change of a test.
	private const string AMBIGUOUS_COMMAND = @"%\s*(?:Ambiguous|Incomplete) command";

	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies that the platform changes no configuration text: the normalizer of a host that added the driver, the normalizer of a host that did not and the one of a host that removed the driver again give the same text for the device
	/// type of the platform, and each applies every family to it, so the hash of a configuration of the platform does not depend on the driver.
	/// </summary>
	[Fact]
	public void Normalize_OfTheDeviceTypeOfThePlatform_IsTheSameWithAndWithoutTheDriver()
	{
		// Act
		string with = NormalizerOf(static drivers => drivers.AddFrrDriver(), OTHER_FAMILY_LINE).Normalize(MIXED_CONFIG, KEY);
		string without = NormalizerOf(null, OTHER_FAMILY_LINE).Normalize(MIXED_CONFIG, KEY);
		string removed = NormalizerOf(static drivers => drivers.AddFrrDriver().RemoveFrrDriver(), OTHER_FAMILY_LINE).Normalize(MIXED_CONFIG, KEY);

		// Assert
		Assert.Equal(MIXED_CONFIG_NORMALIZED, with);
		Assert.Equal(MIXED_CONFIG_NORMALIZED, without);
		Assert.Equal(MIXED_CONFIG_NORMALIZED, removed);
	}

	/// <summary>
	/// Verifies that the verbs add and take out no configuration rule: the feature log of a host that added the driver holds no record on the configuration rule seam that the host without it does not hold.
	/// </summary>
	[Fact]
	public void AddFrrDriver_OnAHost_WritesNoConfigRule()
	{
		// Act
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddFrrDriver());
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

	private static PortStateProfile ProfileOf()
	{
		Assert.True(RegistryOf(static drivers => drivers.AddFrrDriver()).TryGetPlatform(KEY, out PlatformDescriptor? platform));
		Assert.True(platform.TryGetExtension("port-state", out PortStateProfile? profile));
		return profile;
	}

	private async Task<DeviceTypeDetectionResult> DetectAsync(DeviceDriverRegistry registry, bool withGreeting, string versionReply) =>
		await DetectAsync(registry, withGreeting ? FrrScript.BANNER : string.Empty, versionReply);

	private async Task<DeviceTypeDetectionResult> DetectAsync(DeviceDriverRegistry registry, string banner, string versionReply)
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, HOST_PROMPT);
		_ = transport.Emit(banner + HOST_PROMPT);
		transport.Responder = write =>
		{
			string command = write.TrimEnd('\r', '\n');
			string output = command == "show version" ? versionReply : UNKNOWN_REPLY;
			return [new ScriptChunk(command + "\r\n" + output + "\r\n" + HOST_PROMPT)];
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
