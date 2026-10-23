// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// The characterization of the configuration hash: for every device type of an explicit list (the device types of the registry of the default drivers and the device types that fall to the name rules of the family table),
/// the hash of every text of the corpus (<see cref="ConfigHashMatrixCorpus"/>) is the one pinned in <see cref="ConfigHashMatrixData"/>.
/// </summary>
/// <remarks>
/// <para>
/// The hashes were made once, from the code as it stood before the config families became data, and they are not computed from anything under test. They are the contract that stored snapshot hashes depend on: a
/// change that moves one is a change of every snapshot hash of that device type, and has to be a deliberate one. The matrix is black-box (it asks <see cref="ConfigHash"/> only) and runs through the normalizer that
/// the container of a host with the default drivers hands to the client, so a device type that leaves the list, or a family that stops applying, fails here instead of shrinking the matrix. The device types are a literal
/// list of this class, never read from a registry or from the code under test, and 520 hashes (40 device types of 13 texts each) are pinned.
/// </para>
/// <para>
/// A package that contributes a volatile-line rule of a config family of its own moves the hash of every device type that resolves to <see cref="ConfigFamilyId.All"/> (a name nothing names, a blank or null name, a platform that
/// applies every family) as well as the hash of the device types of its own family, because a rule of a family applies to both, as a built-in pattern does. The matrix pins that on purpose: the device types of a built-in family keep
/// the pinned hash, the device types of every family get the fixed hash of the same text without the line the rule matches.
/// </para>
/// <para>
/// To change a row on purpose, read the actual hash from the failure message, replace the pinned one, and say why in the commit.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigHashMatrixTests
{
	// The device types of the matrix, as fixed text: the 24 device types of the registry of the default drivers and 16 further names that fall to the name rules of the family table ("<null>" stands for the device type null).
	private static readonly string[] _pinnedDeviceTypes =
	[
		"",
		"   ",
		" cisco_nxos ",
		"<null>",
		"BROCADE_VYOS_SSH",
		"CISCO_FTD_SSH",
		"CISCO_IOS_SSH",
		"arista_eos",
		"brocade_vyos",
		"cisco_asa",
		"cisco_ftd",
		"cisco_ios",
		"cisco_ios_myproto",
		"cisco_ios_telnet",
		"cisco_ioswlc",
		"cisco_iosxr",
		"cisco_nxos",
		"cisco_xe",
		"cisco_xe_serial",
		"cisco_xe_ssh",
		"cisco_xr",
		"fortinet",
		"frr",
		"generic",
		"generic_termserver",
		"huawei",
		"huawei_vrp",
		"huawei_vrpv8",
		"juniper",
		"juniper_junos",
		"juniper_telnet",
		"linux",
		"linux_serial",
		"mikrotik_routeros",
		"nokia_srl",
		"paloalto_panos",
		"something_new",
		"terminal_server",
		"vyatta_vyos",
		"vyos",
	];

	// The device types of the registry of the default drivers (the names of the platforms and their aliases), as fixed text.
	private static readonly string[] _registryDeviceTypes =
	[
		"arista_eos",
		"brocade_vyos",
		"cisco_asa",
		"cisco_ios",
		"cisco_ioswlc",
		"cisco_nxos",
		"cisco_xe",
		"cisco_xr",
		"fortinet",
		"frr",
		"generic",
		"generic_termserver",
		"huawei",
		"huawei_vrp",
		"huawei_vrpv8",
		"juniper",
		"juniper_junos",
		"linux",
		"mikrotik_routeros",
		"nokia_srl",
		"paloalto_panos",
		"terminal_server",
		"vyatta_vyos",
		"vyos",
	];

	// The device types of the matrix whose row is the row of the device type null, that is, that resolve to the family that applies every pattern: the names nothing names (a blank or unknown one, or one that carries a protocol suffix that no
	// platform has) and the platforms that apply every family. They are listed as fixed text, and the pinned rows say which they are (see EveryFamilyDeviceTypes_AreExactlyTheOnesWhoseRowIsTheRowOfNull).
	private static readonly string[] _everyFamilyDeviceTypes =
	[
		"",
		"   ",
		"<null>",
		"BROCADE_VYOS_SSH",
		"CISCO_FTD_SSH",
		"brocade_vyos",
		"frr",
		"generic",
		"generic_termserver",
		"huawei_vrpv8",
		"juniper_telnet",
		"linux_serial",
		"nokia_srl",
		"something_new",
		"terminal_server",
		"vyatta_vyos",
	];

	// The device types of the matrix that resolve to a built-in family of their own (and to none for linux).
	private static readonly string[] _builtInFamilyDeviceTypes =
	[
		" cisco_nxos ",
		"CISCO_IOS_SSH",
		"arista_eos",
		"cisco_asa",
		"cisco_ftd",
		"cisco_ios",
		"cisco_ios_myproto",
		"cisco_ios_telnet",
		"cisco_ioswlc",
		"cisco_iosxr",
		"cisco_nxos",
		"cisco_xe",
		"cisco_xe_serial",
		"cisco_xe_ssh",
		"cisco_xr",
		"fortinet",
		"huawei",
		"huawei_vrp",
		"juniper",
		"juniper_junos",
		"linux",
		"mikrotik_routeros",
		"paloalto_panos",
		"vyos",
	];

	private static readonly string[] _familyDeviceTypes =
	[
		"cisco_ios",
		"cisco_xr",
		"cisco_nxos",
		"cisco_asa",
		"arista_eos",
		"juniper_junos",
		"fortinet",
		"huawei",
		"mikrotik_routeros",
		"linux",
		ConfigHashMatrixCorpus.NULL_DEVICE_TYPE,
	];

	/// <summary>Gets the device types of the pinned rows, for theory data: the explicit list, in the order of the pinned data.</summary>
	public static TheoryData<string> DeviceTypes => [.. _pinnedDeviceTypes];

	/// <summary>Gets the device types of the pinned rows that resolve to a built-in family, for theory data.</summary>
	public static TheoryData<string> BuiltInFamilyDeviceTypes => [.. _builtInFamilyDeviceTypes];

	/// <summary>Gets the device types of the pinned rows that resolve to the family that applies every pattern, for theory data.</summary>
	public static TheoryData<string> EveryFamilyDeviceTypes => [.. _everyFamilyDeviceTypes];

	#region Rows

	/// <summary>
	/// Verifies that the explicit list has exactly 40 device types, so that a name that leaves the list fails here instead of being skipped.
	/// </summary>
	[Fact]
	public void PinnedDeviceTypes_AreForty()
	{
		// Arrange & Act
		int count = _pinnedDeviceTypes.Length;

		// Assert
		Assert.Equal(40, count);
	}

	/// <summary>
	/// Verifies that the explicit list holds exactly the device types that have a pinned row, so that a device type that has a row and is not in the list, or the other way round, fails here.
	/// </summary>
	[Fact]
	public void PinnedDeviceTypes_AreTheKeysOfThePinnedRows()
	{
		// Arrange
		string[] listed = [.. _pinnedDeviceTypes.Order(StringComparer.Ordinal)];

		// Act
		string[] pinned = [.. ConfigHashMatrixData.Rows.Keys.Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(listed, pinned);
	}

	/// <summary>
	/// Verifies that the rows of the listed device types hold 520 hashes in all, so that the matrix cannot cover fewer hashes than it pins.
	/// </summary>
	[Fact]
	public void PinnedRows_OfTheListedDeviceTypes_HoldFiveHundredTwentyHashes()
	{
		// Arrange & Act
		int total = _pinnedDeviceTypes.Sum(static deviceType => ConfigHashMatrixData.Rows[deviceType].Length);

		// Assert
		Assert.Equal(520, total);
	}

	/// <summary>
	/// Verifies that every pinned row holds one hash for each of the 13 texts of the corpus, so that a row that grows or shrinks fails here.
	/// </summary>
	[Fact]
	public void PinnedRows_HoldOneHashForEveryTextOfTheCorpus()
	{
		// Arrange & Act
		int[] lengths = [.. ConfigHashMatrixData.Rows.Values.Select(static row => row.Length)];

		// Assert
		Assert.All(lengths, static length => Assert.Equal(13, length));
	}

	/// <summary>
	/// Verifies that the corpus holds exactly 13 texts, so that a text that leaves the corpus fails here: the rows pin 13 hashes each, and a corpus of 12 would check 480 of the 520.
	/// </summary>
	[Fact]
	public void Corpus_HoldsThirteenTexts()
	{
		// Arrange & Act
		int count = ConfigHashMatrixCorpus.Samples.Count;

		// Assert
		Assert.Equal(13, count);
	}

	/// <summary>
	/// Verifies that the two lists of device types (the built-in families and the family that applies every pattern) split the 40 device types of the matrix, and that the pinned rows say the same: the row of a device type of every
	/// family is the row of the device type null, and the row of a device type of a built-in family is not, so that a name that moves between the lists fails here.
	/// </summary>
	[Fact]
	public void EveryFamilyDeviceTypes_AreExactlyTheOnesWhoseRowIsTheRowOfNull()
	{
		// Arrange
		string[] nullRow = ConfigHashMatrixData.Rows[ConfigHashMatrixCorpus.NULL_DEVICE_TYPE];
		string[] listed = [.. _everyFamilyDeviceTypes.Concat(_builtInFamilyDeviceTypes).Order(StringComparer.Ordinal)];

		// Act
		string[] sameAsNull = [.. _pinnedDeviceTypes.Where(deviceType => ConfigHashMatrixData.Rows[deviceType].SequenceEqual(nullRow, StringComparer.Ordinal)).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(40, listed.Length);
		Assert.Equal([.. _pinnedDeviceTypes.Order(StringComparer.Ordinal)], listed);
		Assert.Equal([.. _everyFamilyDeviceTypes.Order(StringComparer.Ordinal)], sameAsNull);
	}

	/// <summary>
	/// Verifies that the device types of the registry of the default drivers are the 24 fixed names, so that a driver that appears in the registry, or one that disappears from it, fails here.
	/// </summary>
	[Fact]
	public void RegistryDeviceTypes_OfTheDefaultDrivers_AreThePinnedNames()
	{
		// Arrange & Act
		string[] registered = [.. AllDrivers.Registry.DeviceTypes.Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(_registryDeviceTypes, registered);
	}

	/// <summary>
	/// Verifies that every device type of the registry of the default drivers is in the explicit list, so that a driver of the registry always has a row.
	/// </summary>
	[Fact]
	public void RegistryDeviceTypes_OfTheDefaultDrivers_AreAllInTheExplicitList()
	{
		// Arrange & Act
		string[] withoutRow = [.. _registryDeviceTypes.Except(_pinnedDeviceTypes, StringComparer.Ordinal)];

		// Assert
		Assert.Empty(withoutRow);
	}

	#endregion

	#region Hashes

	/// <summary>
	/// Verifies that the hash of every text under the device type, made with the normalizer that the container of a host with the default drivers hands to the client, is the pinned one: the families a client
	/// normalizes with are the ones the hashes were made with.
	/// </summary>
	/// <param name="name">The key of the pinned row.</param>
	[Theory]
	[MemberData(nameof(DeviceTypes))]
	public void Hash_OfEveryText_ThroughTheNormalizerOfTheContainer_EqualsThePinnedHash(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers();
		using ServiceProvider provider = services.BuildServiceProvider();
		ConfigNormalizer normalizer = provider.GetRequiredService<ConfigNormalizer>();

		// Act
		string[] wrong = Mismatches(name, (text, deviceType) => ConfigHash.ComputeNormalized(text, deviceType, normalizer));

		// Assert
		Assert.Empty(wrong);
	}

	/// <summary>
	/// Verifies that a package that contributes configuration data of its own (a switch of a name and of a prefix to a family of its own, a volatile-line rule of that family whose pattern matches a line that most texts of the
	/// corpus hold, and a stateful secret-line rule) does not move the pinned hash of a device type that resolves to a built-in family: the rule applies to its own family and to the family that applies every pattern, and to no other.
	/// </summary>
	/// <param name="name">The key of the pinned row; a device type of a built-in family.</param>
	[Theory]
	[MemberData(nameof(BuiltInFamilyDeviceTypes))]
	public void Hash_OfEveryText_OfABuiltInFamily_WithAContributionRegistered_EqualsThePinnedHash(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		using ServiceProvider provider = ProviderWithAContribution();
		ConfigNormalizer normalizer = provider.GetRequiredService<ConfigNormalizer>();

		// Act
		string[] wrong = Mismatches(name, (text, deviceType) => ConfigHash.ComputeNormalized(text, deviceType, normalizer));

		// Assert
		Assert.Empty(wrong);
	}

	/// <summary>
	/// Verifies, on fixed hashes, that the same package moves the hash of a device type that resolves to the family that applies every pattern, and only the texts that hold the line its rule matches: this is by design, a rule of a
	/// family applies to the device types of every family as a built-in pattern does, so the hash of a device type that nothing names (a blank, null or unknown name) depends on the packages that are registered. The hashes were made
	/// independently of the code under test: the 11 texts that hold the line normalize under every family to the same six lines, which is the pinned text of the row of null without its description line, and the layout text to its
	/// pinned normalized form without the same line; a text that does not hold the line (the empty one) keeps its pinned hash.
	/// </summary>
	/// <param name="name">The key of the pinned row; a device type of every family.</param>
	[Theory]
	[MemberData(nameof(EveryFamilyDeviceTypes))]
	public void Hash_OfEveryText_OfEveryFamily_WithAContributionRegistered_IsTheFixedHashWithoutTheMatchedLine(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		using ServiceProvider provider = ProviderWithAContribution();
		ConfigNormalizer normalizer = provider.GetRequiredService<ConfigNormalizer>();

		// Act
		string[] wrong = WrongHashes(name, (text, deviceType) => ConfigHash.ComputeNormalized(text, deviceType, normalizer), HashWithTheRule);

		// Assert
		Assert.Empty(wrong);
	}

	/// <summary>
	/// Verifies that the fixed hashes of the texts of a device type of every family, once the matched line is left out, differ from the pinned hashes of the same texts for every text but the empty one, so that the matrix of the device
	/// types of every family is not a second copy of the pinned rows.
	/// </summary>
	[Fact]
	public void HashesWithTheRule_DifferFromThePinnedHashesOfNull_ForEveryTextButTheEmptyOne()
	{
		// Arrange
		string[] pinned = ConfigHashMatrixData.Rows[ConfigHashMatrixCorpus.NULL_DEVICE_TYPE];

		// Act
		string[] same = [.. ConfigHashMatrixCorpus.Names.Where((sampleName, index) => string.Equals(HashWithTheRule(sampleName), pinned[index], StringComparison.Ordinal))];

		// Assert
		Assert.Equal(["empty"], same);
	}

	#endregion

	#region Corpus

	/// <summary>
	/// Verifies that the text that holds the volatile lines of every family gives each family its own hash, so that a device type that moves to another family is seen by the matrix.
	/// </summary>
	[Fact]
	public void SentinelHashes_OfTheFamilies_AreAllDifferent()
	{
		// Arrange
		string[] hashes = [.. _familyDeviceTypes.Select(static deviceType => SentinelHash(deviceType))];

		// Act
		int distinct = hashes.Distinct(StringComparer.Ordinal).Count();

		// Assert
		Assert.Equal(_familyDeviceTypes.Length, distinct);
	}

	/// <summary>
	/// Verifies, on the pinned hashes of the sentinel text, the device types whose family is not the one of the platform that a reader would expect: the names of the family table, the prefix rule, the names the
	/// registry does not know, the names that carry a protocol suffix, which are names like any other and so apply every family unless the prefix rule of the IOS family takes them.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="sameAs">The device type whose hash it must have.</param>
	[Theory]
	[InlineData("cisco_iosxr", "cisco_ios")]
	[InlineData("cisco_ios_myproto", "cisco_ios")]
	[InlineData("cisco_xe", "cisco_ios")]
	[InlineData("cisco_ios_telnet", "cisco_ios")]
	[InlineData("cisco_xe_serial", "cisco_ios")]
	[InlineData("cisco_ftd", "cisco_asa")]
	[InlineData("CISCO_FTD_SSH", ConfigHashMatrixCorpus.NULL_DEVICE_TYPE)]
	[InlineData("vyatta_vyos", ConfigHashMatrixCorpus.NULL_DEVICE_TYPE)]
	[InlineData("brocade_vyos", ConfigHashMatrixCorpus.NULL_DEVICE_TYPE)]
	[InlineData("BROCADE_VYOS_SSH", ConfigHashMatrixCorpus.NULL_DEVICE_TYPE)]
	[InlineData("something_new", ConfigHashMatrixCorpus.NULL_DEVICE_TYPE)]
	[InlineData("", ConfigHashMatrixCorpus.NULL_DEVICE_TYPE)]
	[InlineData("   ", ConfigHashMatrixCorpus.NULL_DEVICE_TYPE)]
	[InlineData("linux_serial", ConfigHashMatrixCorpus.NULL_DEVICE_TYPE)]
	[InlineData("juniper_telnet", ConfigHashMatrixCorpus.NULL_DEVICE_TYPE)]
	[InlineData(" cisco_nxos ", "cisco_nxos")]
	public void SentinelHash_OfADeviceTypeThatIsNotItsPlatform_IsTheHashOfItsFamily(string deviceType, string sameAs)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(deviceType);
		ArgumentNullException.ThrowIfNull(sameAs);

		// Act
		string actual = SentinelHash(deviceType);

		// Assert
		Assert.Equal(SentinelHash(sameAs), actual);
	}

	/// <summary>
	/// Verifies that VyOS keeps the family of its platform for its own name and applies every family for its two aliases, which is what the hashes of stored snapshots were made with.
	/// </summary>
	[Fact]
	public void SentinelHash_OfVyos_DiffersFromTheHashOfItsAliases()
	{
		// Arrange & Act
		string vyos = SentinelHash("vyos");
		string alias = SentinelHash("vyatta_vyos");

		// Assert
		Assert.NotEqual(vyos, alias);
		Assert.Equal(SentinelHash("linux"), vyos);
	}

	#endregion

	private sealed class IdleScan : IStatefulSecretLineScan
	{
		public void Observe(string line, int indent)
		{
		}

		public string Redact(string line, int indent) => line;
	}

	// A package that switches a name and a prefix to the family "probe_os", adds a volatile-line rule of that family that matches the description line of the corpus, and adds a stateful rule that masks nothing.
	private static ServiceProvider ProviderWithAContribution()
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureConfigRules(static rules => rules
			.AddConfigFamilyName("probe_device", ConfigFamilyId.FromName("probe_os"))
			.AddConfigFamilyPrefix("probe_", ConfigFamilyId.FromName("probe_os"))
			.AddFamilyVolatileLineRule(new FamilyVolatileLineRule(ConfigFamilyId.FromName("probe_os"), "^ description uplink$"))
			.AddStatefulSecretLineRule(new StatefulSecretLineRule("probe-rule", static () => new IdleScan())));
		return services.BuildServiceProvider();
	}

	// The hash of a text of the corpus under a device type of every family once the line " description uplink" is left out, as fixed text made outside the code under test.
	private static string HashWithTheRule(string sampleName) => sampleName switch
	{
		"layout" => "49570867D905827B1CD0D29E4AAFE5D3AED792D424E284AD20855DDE7AB4368D",
		"empty" => "E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855",
		_ => "B0A3C1DAB113104C99DF0F5462FC6451AFF63BBAD17EDA57F5B263301A1DD6FD",
	};

	private static string SentinelHash(string deviceType) =>
		ConfigHashMatrixData.Rows[deviceType][ConfigHashMatrixCorpus.Names.ToList().IndexOf(ConfigHashMatrixCorpus.SENTINEL)];

	private static string[] Mismatches(string name, Func<string, string?, string> hash)
	{
		string[] expected = ConfigHashMatrixData.Rows[name];
		return WrongHashes(name, hash, sample => expected[ConfigHashMatrixCorpus.Names.ToList().IndexOf(sample)]);
	}

	private static string[] WrongHashes(string name, Func<string, string?, string> hash, Func<string, string> expectedOf)
	{
		string? deviceType = ConfigHashMatrixCorpus.DeviceTypeOf(name);
		List<string> wrong = [];
		for (int index = 0; index < ConfigHashMatrixCorpus.Samples.Count; index++)
		{
			(string sample, string text) = ConfigHashMatrixCorpus.Samples[index];
			string expected = expectedOf(sample);
			string actual = hash(text, deviceType);
			if (!string.Equals(actual, expected, StringComparison.Ordinal))
			{
				wrong.Add($"{name} / {sample}: expected {expected}, actual {actual}");
			}
		}

		return [.. wrong];
	}
}
