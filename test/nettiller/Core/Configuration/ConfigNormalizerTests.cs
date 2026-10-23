// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Unit tests for <see cref="ConfigNormalizer"/>: the canonical form, device-type scoping, and extension by options.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigNormalizerTests
{
	private const string IOS_RUN_1 = "Building configuration...\r\n\r\nCurrent configuration : 19796 bytes\r\n!\r\n! Last configuration change at 00:00:00 UTC Tue Jan  1 2030\r\n! NVRAM config last updated at 00:00:10 UTC Tue Jan  1 2030 by backupsvc\r\n!\r\nversion 17.6\r\nntp clock-period 17179869\r\nhostname edge-r1\r\n!\r\nend\r\n";

	private const string IOS_RUN_2 = "Building configuration...\n\nCurrent configuration : 19801 bytes\n!\n! Last configuration change at 00:05:00 UTC Tue Jan  1 2030 by backupsvc\n! NVRAM config last updated at 00:05:10 UTC Tue Jan  1 2030 by backupsvc\n!\nversion 17.6\nntp clock-period 17179999\nhostname edge-r1\n!\nend";

	#region Normalize

	/// <summary>
	/// Verifies the canonical form: unified line feeds, trimmed trailing whitespace, no leading or trailing blank lines, and no final terminator.
	/// </summary>
	[Fact]
	public void Normalize_WithCrLfTrailingWhitespaceAndBlankEdges_ReturnsTheCanonicalForm()
	{
		// Arrange
		const string INPUT = "\r\n\r\nhostname r1  \r\ninterface Gi0/1\t\r\n description x \r\n\r\nend\r\n\r\n\r\n";

		// Act
		string normalized = HostNormalizer.Instance.Normalize(INPUT);

		// Assert
		Assert.Equal("hostname r1\ninterface Gi0/1\n description x\n\nend", normalized);
	}

	/// <summary>
	/// Verifies that a lone carriage return is a line break, and that interior blank lines are kept.
	/// </summary>
	[Fact]
	public void Normalize_WithLoneCarriageReturnsAndInteriorBlankLines_KeepsTheStructure()
	{
		// Arrange
		const string INPUT = "a\rb\n\n\nc";

		// Act
		string normalized = HostNormalizer.Instance.Normalize(INPUT);

		// Assert
		Assert.Equal("a\nb\n\n\nc", normalized);
	}

	/// <summary>
	/// Verifies that null, empty, and blank-only text normalize to the empty string.
	/// </summary>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("  \r\n\t\r\n")]
	[InlineData("Building configuration...\n\n")]
	public void Normalize_WithNothingSignificant_ReturnsEmpty(string? input)
	{
		// Arrange & Act
		string normalized = HostNormalizer.Instance.Normalize(input, "cisco_ios");

		// Assert
		Assert.Equal(string.Empty, normalized);
	}

	/// <summary>
	/// Verifies that two reads of the same IOS configuration that differ only in volatile lines normalize identically.
	/// </summary>
	[Fact]
	public void Normalize_WithTwoReadsOfTheSameIosConfiguration_ReturnsTheSameText()
	{
		// Arrange & Act
		string first = HostNormalizer.Instance.Normalize(IOS_RUN_1, "cisco_ios");
		string second = HostNormalizer.Instance.Normalize(IOS_RUN_2, "cisco_ios");

		// Assert
		Assert.Equal("!\n!\nversion 17.6\nhostname edge-r1\n!\nend", first);
		Assert.Equal(first, second);
	}

	/// <summary>
	/// Verifies that normalizing is idempotent.
	/// </summary>
	[Theory]
	[InlineData(IOS_RUN_1)]
	[InlineData(IOS_RUN_2)]
	[InlineData("a  \r\n\r\nb\r\n")]
	public void Normalize_AppliedTwice_ReturnsTheSameText(string input)
	{
		// Arrange
		string once = HostNormalizer.Instance.Normalize(input, "cisco_ios");

		// Act
		string twice = HostNormalizer.Instance.Normalize(once, "cisco_ios");

		// Assert
		Assert.Equal(once, twice);
	}

	/// <summary>
	/// Verifies that the result does not depend on the current culture (the Turkish dotless i breaks case-insensitive matching that is not culture invariant).
	/// </summary>
	[Fact]
	public void Normalize_UnderTurkishCulture_StillDropsCaseInsensitiveMatches()
	{
		// Arrange
		CultureInfo original = CultureInfo.CurrentCulture;
		CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
		try
		{
			// Act
			string normalized = HostNormalizer.Instance.Normalize("BUILDING CONFIGURATION...\nCURRENT CONFIGURATION : 10 BYTES\nhostname r1", "cisco_ios");

			// Assert
			Assert.Equal("hostname r1", normalized);
		}
		finally
		{
			CultureInfo.CurrentCulture = original;
		}
	}

	/// <summary>
	/// Verifies that a device type without volatile patterns (a Linux shell) still gets the common handling.
	/// </summary>
	[Fact]
	public void Normalize_WithLinuxDeviceType_DoesNotApplyNetworkPatterns()
	{
		// Arrange
		const string INPUT = "Building configuration...\n!Time: Mon\nhostname r1";

		// Act
		string normalized = HostNormalizer.Instance.Normalize(INPUT, "linux");

		// Assert
		Assert.Equal(INPUT, normalized);
	}

	#endregion

	#region Family table

	/// <summary>
	/// Verifies that the built-in table, which holds no name rule, resolves every device type name of the registry, a blank name and a null to the family that applies every family: the families of the vendor platforms are data of the vendor packages.
	/// </summary>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("CISCO_IOS")]
	[InlineData("cisco_xe")]
	[InlineData("cisco_ioswlc")]
	[InlineData("CISCO_XR")]
	[InlineData("cisco_nxos")]
	[InlineData("cisco_asa")]
	[InlineData("cisco_ftd")]
	[InlineData("arista_eos")]
	[InlineData("juniper_junos")]
	[InlineData("juniper")]
	[InlineData("paloalto_panos")]
	[InlineData("fortinet")]
	[InlineData("huawei")]
	[InlineData("huawei_vrp")]
	[InlineData("huawei_vrpv8")]
	[InlineData("vyos")]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	[InlineData("mikrotik_routeros")]
	[InlineData("linux")]
	[InlineData("frr")]
	[InlineData("nokia_srl")]
	[InlineData("NOKIA_SRL")]
	[InlineData("something_new")]
	[InlineData("")]
	[InlineData(null)]
	public void Resolve_WithDeviceType_AppliesEveryFamily(string? deviceType)
	{
		// Arrange & Act
		ConfigFamilyId family = ConfigFamilyTable.BuiltIn.Resolve(deviceType);

		// Assert
		Assert.Equal(ConfigFamilyId.All, family);
	}

	#endregion

	#region Options

	/// <summary>
	/// Verifies that an additional pattern without a device type applies to every device type.
	/// </summary>
	[Fact]
	public void Normalize_WithGlobalAdditionalPattern_DropsMatchingLines()
	{
		// Arrange
		ConfigNormalizerOptions options = new();
		options.AdditionalPatterns.Add(@"^ntp server .* prefer$");
		ConfigNormalizer normalizer = new(options);

		// Act
		string normalized = normalizer.Normalize("ntp server 10.0.0.1 prefer\nntp server 10.0.0.2\nend", "cisco_ios");

		// Assert
		Assert.Equal("ntp server 10.0.0.2\nend", normalized);
	}

	/// <summary>
	/// Verifies that a per-device-type pattern applies to that device type (ignoring letter case) and to no other, a name that carries a protocol suffix included.
	/// </summary>
	[Theory]
	[InlineData("cisco_ios", "end")]
	[InlineData("CISCO_IOS", "end")]
	[InlineData("cisco_ios_ssh", "banner motd x\nend")]
	[InlineData("cisco_nxos", "banner motd x\nend")]
	[InlineData(null, "banner motd x\nend")]
	public void Normalize_WithDeviceTypeAdditionalPattern_AppliesOnlyToThatDeviceType(string? deviceType, string expected)
	{
		// Arrange
		ConfigNormalizerOptions options = new();
		options.AdditionalPatternsByDeviceType["cisco_ios"] = ["^banner motd"];
		ConfigNormalizer normalizer = new(options);

		// Act
		string normalized = normalizer.Normalize("banner motd x\nend", deviceType);

		// Assert
		Assert.Equal(expected, normalized);
	}

	/// <summary>
	/// Verifies that the built-in patterns can be switched off.
	/// </summary>
	[Fact]
	public void Normalize_WithBuiltInPatternsDisabled_KeepsVolatileLines()
	{
		// Arrange
		ConfigNormalizer normalizer = new(new ConfigNormalizerOptions { UseBuiltInPatterns = false });
		const string INPUT = "Building configuration...\nhostname r1";

		// Act
		string normalized = normalizer.Normalize(INPUT, "cisco_ios");

		// Assert
		Assert.Equal(INPUT, normalized);
	}

	/// <summary>
	/// Verifies that blank additional patterns are ignored rather than dropping every line.
	/// </summary>
	[Fact]
	public void Normalize_WithBlankAdditionalPattern_IgnoresIt()
	{
		// Arrange
		ConfigNormalizerOptions options = new();
		options.AdditionalPatterns.Add("  ");
		options.AdditionalPatterns.Add(string.Empty);
		ConfigNormalizer normalizer = new(options);

		// Act
		string normalized = normalizer.Normalize("a\nb");

		// Assert
		Assert.Equal("a\nb", normalized);
	}

	/// <summary>
	/// Verifies that an invalid additional pattern fails at construction with an argument error that does not hide the cause.
	/// </summary>
	[Fact]
	public void Constructor_WithInvalidAdditionalPattern_Throws()
	{
		// Arrange
		ConfigNormalizerOptions options = new();
		options.AdditionalPatterns.Add("(unclosed");

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => new ConfigNormalizer(options));

		// Assert
		Assert.IsAssignableFrom<ArgumentException>(exception.InnerException);
	}

	/// <summary>
	/// Verifies that an additional pattern that backtracks catastrophically on a backtracking engine completes in linear time with a normal result: the pattern is built for the linear-time engine, so no match timeout is reached.
	/// </summary>
	[Fact]
	public void Normalize_WithCatastrophicAdditionalPattern_CompletesInLinearTime()
	{
		// Arrange
		ConfigNormalizerOptions options = new();
		options.AdditionalPatterns.Add("^(a+)+$");
		ConfigNormalizer normalizer = new(options);
		string kept = new string('a', 60) + "!";
		string dropped = new string('a', 60);

		// Act
		string result = normalizer.Normalize(kept + "\n" + dropped);

		// Assert
		Assert.Equal(kept, result);
	}

	/// <summary>
	/// Verifies that an additional pattern the linear-time engine cannot run (a lookahead) is still built for the backtracking engine, and that it still ends in the documented timeout instead of hanging.
	/// </summary>
	[Fact]
	public void Normalize_WithCatastrophicPatternThatNeedsBacktracking_ThrowsTimeoutInsteadOfHanging()
	{
		// Arrange
		ConfigNormalizerOptions options = new();
		options.AdditionalPatterns.Add("^(?=a)(a+)+$");
		ConfigNormalizer normalizer = new(options);
		string hostile = new string('a', 60) + "!";

		// Act & Assert
		Assert.Throws<RegexMatchTimeoutException>(() => normalizer.Normalize(hostile));
	}

	#endregion

	#region IsVolatileLine

	/// <summary>
	/// Verifies the single-line test.
	/// </summary>
	[Theory]
	[InlineData("Building configuration...", "cisco_ios", true)]
	[InlineData("interface Gi0/1", "cisco_ios", false)]
	[InlineData("!Time: Tue Jan  1 00:00:00 2030", "cisco_nxos", true)]
	[InlineData("", "cisco_ios", false)]
	[InlineData(null, "cisco_ios", false)]
	public void IsVolatileLine_WithLine_ReturnsWhetherItWouldBeDropped(string? line, string deviceType, bool expected)
	{
		// Arrange & Act
		bool result = HostNormalizer.Instance.IsVolatileLine(line, deviceType);

		// Assert
		Assert.Equal(expected, result);
	}

	#endregion
}
