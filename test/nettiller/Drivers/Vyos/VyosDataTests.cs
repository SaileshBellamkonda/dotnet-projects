// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Vyos;

/// <summary>
/// Tests of the data of the VyOS platform with fixed literals: the description of the platform (name and aliases, config family, prompt, mode rule, session setup, retrieval, configuration mode and the refusal to leave it, rejection patterns, commit and save), the two
/// fingerprints that detect VyOS and their priority against the Linux shell that VyOS also is, the port-state profile, and what the config family switches of the aliases do to the text of a configuration.
/// </summary>
/// <remarks>
/// <para>
/// Every expected value is a literal written out here and never a constant of the package, so a change of the package is a deliberate change of a test. The patterns are exercised with text rows that take the shapes the pattern must take and the look-alikes it must
/// refuse: the bound at the end of the text or the start of a line, a blank at the end, text after the pattern in the same chunk, the letter case, and the gaps made of tabs. A registry without the driver is a plain <c>AddNetTiller()</c> registry; the helpers of the test kit add
/// the default drivers, which include this package and the Linux and Frr packages, and are used where the other drivers matter.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class VyosDataTests
{
	private const string KEY = "vyos";

	private const string HOST_PROMPT = "\r\nuser@host:~$ ";

	// The family of the rule that the hosts of these tests add for "another family": no platform has it, so the rule applies to a device type that resolves to every family only.
	private const string OTHER_FAMILY = "probe_rule_family";

	// The line that the rule of another family drops.
	private const string OTHER_FAMILY_LINE = "# probe 5";

	// A configuration that holds a line only another family drops and two lines of the VyOS text, which no family drops.
	private const string MIXED_CONFIG = OTHER_FAMILY_LINE + "\nhostname n1\nend";

	// What a device type that applies every family makes of it.
	private const string MIXED_CONFIG_EVERY_FAMILY = "hostname n1\nend";

	// What a device type without a family of its own makes of it: only the patterns that every platform shares apply, so the line stays.
	private const string MIXED_CONFIG_NO_FAMILY = OTHER_FAMILY_LINE + "\nhostname n1\nend";

	// The three flag-list patterns of ip link, as the Linux platform holds them: fixed literals, written out so that a change of one character in the package is a change of a test.
	private const string LINK_OPER_UP = @"^(?:\d+:\s+)?\S+:\s+<(?:[^>]*,)?LOWER_UP(?:,[^>]*)?>";

	private const string LINK_ADMIN_DOWN = @"^(?:\d+:\s+)?\S+:\s+<(?:(?:[^,<>\sU][^,<>\s]*|U[^,<>\sP][^,<>\s]*|U|UP[^,<>\s]+)(?:,(?:[^,<>\sU][^,<>\s]*|U[^,<>\sP][^,<>\s]*|U|UP[^,<>\s]+))*)?>";

	private const string LINK_OPER_DOWN = @"^(?:\d+:\s+)?\S+:\s+<(?:(?:[^,<>\sL][^,<>\s]*|L[^,<>\sO][^,<>\s]*|L|LO[^,<>\sW][^,<>\s]*|LO|LOW[^,<>\sE][^,<>\s]*|LOW|LOWE[^,<>\sR][^,<>\s]*|LOWE|LOWER[^,<>\s\u005F][^,<>\s]*|LOWER|LOWER_[^,<>\sU][^,<>\s]*|LOWER_|LOWER_U[^,<>\sP][^,<>\s]*|LOWER_U|LOWER_UP[^,<>\s]+),)*UP(?:,(?:[^,<>\sL][^,<>\s]*|L[^,<>\sO][^,<>\s]*|L|LO[^,<>\sW][^,<>\s]*|LO|LOW[^,<>\sE][^,<>\s]*|LOW|LOWE[^,<>\sR][^,<>\s]*|LOWE|LOWER[^,<>\s\u005F][^,<>\s]*|LOWER|LOWER_[^,<>\sU][^,<>\s]*|LOWER_|LOWER_U[^,<>\sP][^,<>\s]*|LOWER_U|LOWER_UP[^,<>\s]+))*>";

	private const string KERNEL_LINE = "Linux vyos 6.6.31-amd64-vyos #1 SMP PREEMPT_DYNAMIC Fri May 31 2024 x86_64 GNU/Linux";

	private const string VYOS_VERSION = "Version:          VyOS 1.4.0\nRelease train:    sagitta";

	private static readonly string[] _threeKeys = ["brocade_vyos", "vyatta_vyos", "vyos"];

	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies what the config family of the platform does to the text of a configuration, for the platform name: with the driver the device type <c>vyos</c> has no family of its own, so only the patterns that every platform shares apply and a line that only another family drops
	/// (here a rule that the host added for a family of its own) stays; with a host that never added the driver and after the driver was removed the device type names no platform, so it applies every family and the line is dropped.
	/// </summary>
	[Fact]
	public void Normalize_OfTheDeviceTypeVyos_AppliesNoFamilyWithTheDriverAndEveryFamilyWithoutIt()
	{
		// Act
		string with = NormalizerOf(static drivers => drivers.AddVyosDriver(), OTHER_FAMILY_LINE).Normalize(MIXED_CONFIG, KEY);
		string without = NormalizerOf(null, OTHER_FAMILY_LINE).Normalize(MIXED_CONFIG, KEY);
		string removed = NormalizerOf(static drivers => drivers.AddVyosDriver().RemoveVyosDriver(), OTHER_FAMILY_LINE).Normalize(MIXED_CONFIG, KEY);

		// Assert
		Assert.Equal(MIXED_CONFIG_NO_FAMILY, with);
		Assert.Equal(MIXED_CONFIG_EVERY_FAMILY, without);
		Assert.Equal(MIXED_CONFIG_EVERY_FAMILY, removed);
	}

	/// <summary>
	/// Verifies what the config family switches do to the text of a configuration, for the two aliases: with the driver, with a host that never added it and after the driver was removed the aliases apply every family and the line that only
	/// another family drops is dropped, so the text and the hash of a configuration read under an alias are those of every variant. The switches stay in force after the removal, and without any switch a name that no platform holds applies every family anyway.
	/// </summary>
	/// <param name="alias">The alias of the platform.</param>
	[Theory]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	public void Normalize_OfTheAliases_AppliesEveryFamilyWithAndWithoutTheDriver(string alias)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(alias);

		// Act
		string with = NormalizerOf(static drivers => drivers.AddVyosDriver(), OTHER_FAMILY_LINE).Normalize(MIXED_CONFIG, alias);
		string withUpperCase = NormalizerOf(static drivers => drivers.AddVyosDriver(), OTHER_FAMILY_LINE).Normalize(MIXED_CONFIG, alias.ToUpperInvariant());
		string withBlanks = NormalizerOf(static drivers => drivers.AddVyosDriver(), OTHER_FAMILY_LINE).Normalize(MIXED_CONFIG, " " + alias + " ");
		string without = NormalizerOf(null, OTHER_FAMILY_LINE).Normalize(MIXED_CONFIG, alias);
		string removed = NormalizerOf(static drivers => drivers.AddVyosDriver().RemoveVyosDriver(), OTHER_FAMILY_LINE).Normalize(MIXED_CONFIG, alias);

		// Assert
		Assert.Equal(MIXED_CONFIG_EVERY_FAMILY, with);
		Assert.Equal(MIXED_CONFIG_EVERY_FAMILY, withUpperCase);
		Assert.Equal(MIXED_CONFIG_EVERY_FAMILY, withBlanks);
		Assert.Equal(MIXED_CONFIG_EVERY_FAMILY, without);
		Assert.Equal(MIXED_CONFIG_EVERY_FAMILY, removed);
	}

	/// <summary>
	/// Verifies that the name <c>vyos</c> is the only name of the platform that has no family switch: the family of the platform does the work for it while the driver is registered, so the name that the platform gets from the description and the names that the switches give differ
	/// only in the text of a configuration that another family treats differently, and the three names give three results only with the driver (one result for <c>vyos</c>, one for both aliases).
	/// </summary>
	[Fact]
	public void Normalize_OfTheThreeNames_GivesTwoDifferentResultsWithTheDriverAndOneWithout()
	{
		// Arrange
		ConfigNormalizer with = NormalizerOf(static drivers => drivers.AddVyosDriver(), OTHER_FAMILY_LINE);
		ConfigNormalizer without = NormalizerOf(null, OTHER_FAMILY_LINE);

		// Act
		string[] withDriver = [.. _threeKeys.Select(name => with.Normalize(MIXED_CONFIG, name))];
		string[] withoutDriver = [.. _threeKeys.Select(name => without.Normalize(MIXED_CONFIG, name))];

		// Assert
		Assert.Equal([MIXED_CONFIG_EVERY_FAMILY, MIXED_CONFIG_EVERY_FAMILY, MIXED_CONFIG_NO_FAMILY], withDriver);
		Assert.Equal([MIXED_CONFIG_EVERY_FAMILY, MIXED_CONFIG_EVERY_FAMILY, MIXED_CONFIG_EVERY_FAMILY], withoutDriver);
	}

	private static PortStateProfile ProfileOf()
	{
		Assert.True(RegistryOf(static drivers => drivers.AddVyosDriver()).TryGetPlatform(KEY, out PlatformDescriptor? platform));
		Assert.True(platform.TryGetExtension("port-state", out PortStateProfile? profile));
		return profile;
	}

	private async Task<DeviceTypeDetectionResult> DetectAsync(DeviceDriverRegistry registry, string banner, string unameReply, string showVersionReply)
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, HOST_PROMPT);
		_ = transport.Emit(banner + HOST_PROMPT);
		transport.Responder = write =>
		{
			string command = write.TrimEnd('\r', '\n');
			string output = command switch
			{
				"uname -a" => unameReply,
				"show version" => showVersionReply,
				_ => string.Empty,
			};
			return [new ScriptChunk(command + "\r\n" + (output.Length == 0 ? string.Empty : output + "\r\n") + HOST_PROMPT)];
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
