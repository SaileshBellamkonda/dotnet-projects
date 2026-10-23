// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Pins the configuration hash of texts that hold the two lines a VRP device prints with a time (the comment with the time of the last update or save, and a line that holds only a time stamp), written in other letter case than the corpus of the hash matrix uses
/// (<see cref="ConfigHashMatrixTests"/>), for the device types that apply the VRP family and for the ones that do not, with the Huawei drivers in the host and without them.
/// </summary>
/// <remarks>
/// <para>
/// The corpus of the matrix holds the comment in the case that the device prints it and no line that merely contains a time stamp, so it cannot tell a rule that ignores letter case from one that does not, or a rule that matches the whole line from one that matches
/// part of it. This class pins the hashes of a text with upper-case and mixed-case comments (<c>!LAST CONFIGURATION WAS UPDATED AT</c>, <c>!Last Configuration Was Saved At</c>, <c>  !last configuration was SAVED at</c> with leading white space) and with bare time-stamp
/// lines (without and with a fraction of a second, without and with an offset), of a text that holds only such lines, and of a text whose lines merely contain a time stamp, as literals. The literals come from the code as it stood before the VRP rules moved into the
/// Huawei package, where the patterns ignored letter case: each text was normalized by the container of a host with the default drivers at the base commit of that move, once, for each of the device types below. The matrix is not extended with the texts because its
/// counts are part of what it guards.
/// </para>
/// <para>
/// With the drivers in the host, the device types <c>huawei</c> and <c>huawei_vrp</c> resolve to the VRP family, and <c>huawei_vrpv8</c>, an absent device type and an unknown one resolve to the family that applies every family: all of them drop the volatile lines and hash like
/// the stable lines alone, while a device type of another family keeps them. A line that merely contains a time stamp, or a comment that begins like the one of the rule but with another verb, stays for every device type. Without the drivers (a normalizer made with
/// <see cref="ConfigNormalizer(ConfigNormalizerOptions?)"/> and the normalizer of a container that holds no vendor driver) no rule of the VRP family exists and the three Huawei device types resolve to the family that applies every family, so every device type keeps the
/// volatile lines: the hash of a VRP text that holds one differs from the one with the drivers, which is the documented behaviour of the move and is pinned here with the literal of the kept text.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigHashHuaweiCaseTests
{
	private const string TEXT = "sysname edge-r1\n!LAST CONFIGURATION WAS UPDATED AT 2030-01-01 00:00:00 UTC\n!Last Configuration Was Saved At 2030-01-01 00:00:00 UTC\n  !last configuration was SAVED at 2031-02-03 04:05:06 UTC\n2030-01-01 00:00:00\n2030-01-01 00:00:00.123\n2030-01-01 00:00:00+08:00\n  2031-02-03 04:05:06.45 -05:30  \ninterface GigabitEthernet0/0/1\n description uplink\n#\nreturn";

	private const string TEXT_ONLY = "!LAST CONFIGURATION WAS UPDATED AT 2030-01-01 00:00:00 UTC\n!Last Configuration Was Saved At 2030-01-01 00:00:00 UTC\n  !last configuration was SAVED at 2031-02-03 04:05:06 UTC\n2030-01-01 00:00:00\n2030-01-01 00:00:00.123\n2030-01-01 00:00:00+08:00\n  2031-02-03 04:05:06.45 -05:30  ";

	private const string TEXT_CONTAINS = "sysname edge-r1\n last saved 2030-01-01 00:00:00 by admin\nLast login 2030-01-01 00:00:00\n2030-01-01 00:00:00 UTC\n!Last configuration was changed at 2030-01-01 00:00:00 UTC\n x !Last configuration was updated at 2030-01-01 00:00:00 UTC\ninterface GigabitEthernet0/0/1\n description uplink\nreturn";

	private const string DROPPED = "8EC80416351732BD66D0334CD8D3D0FC6918C5043FECAAF602B89AF8FAF0C925";

	private const string KEPT = "116F954654FC1A8AB856BB0F5EF982B251B61E74272B7E4AE32CD12278FD1E0E";

	private const string ONLY_DROPPED = "E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855";

	private const string ONLY_KEPT = "ACB62E84D4BAF2210B56EFB5BA1A07389D93AEA4FF5647E3BECC90DAE18934E1";

	private const string CONTAINS_KEPT = "99FCBF6B17F13D8245D125F1A292822ECDABEB15754905A3E5C8564025FFC32D";

	/// <summary>
	/// Verifies the hash of the text with the volatile lines in other letter case under each device type against the literal that the code before the move produced: the device types of the VRP family and the ones that apply every family drop the lines, and the other
	/// families keep them.
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	/// <param name="expected">The pinned hash.</param>
	[Theory]
	[InlineData("huawei", DROPPED)]
	[InlineData("HUAWEI", DROPPED)]
	[InlineData("huawei_vrp", DROPPED)]
	[InlineData("huawei_vrpv8", DROPPED)]
	[InlineData(null, DROPPED)]
	[InlineData("something_new", DROPPED)]
	[InlineData("cisco_ios", KEPT)]
	[InlineData("cisco_xr", KEPT)]
	[InlineData("arista_eos", KEPT)]
	[InlineData("linux", KEPT)]
	public void ComputeNormalized_OfATextWithVrpVolatileLinesInOtherLetterCase_IsThePinnedHash(string? deviceType, string expected)
	{
		// Act
		string hash = ConfigHash.ComputeNormalized(TEXT, deviceType, HostNormalizer.Instance);

		// Assert
		Assert.Equal(expected, hash);
	}

	/// <summary>
	/// Verifies the hash of the text that holds only volatile lines under each device type against the literal that the code before the move produced: the device types of the VRP family and the ones that apply every family drop every line, so the text hashes like an empty
	/// one, and the other families keep them.
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	/// <param name="expected">The pinned hash.</param>
	[Theory]
	[InlineData("huawei", ONLY_DROPPED)]
	[InlineData("huawei_vrp", ONLY_DROPPED)]
	[InlineData("huawei_vrpv8", ONLY_DROPPED)]
	[InlineData(null, ONLY_DROPPED)]
	[InlineData("cisco_ios", ONLY_KEPT)]
	[InlineData("linux", ONLY_KEPT)]
	public void ComputeNormalized_OfATextWithOnlyVrpVolatileLines_IsThePinnedHash(string? deviceType, string expected)
	{
		// Act
		string hash = ConfigHash.ComputeNormalized(TEXT_ONLY, deviceType, HostNormalizer.Instance);

		// Assert
		Assert.Equal(expected, hash);
	}

	/// <summary>
	/// Verifies that lines that only contain a time stamp, or that begin like the comment of the rule with another verb, stay for every device type, the Huawei ones included, with the drivers in the host and without them: the rules match whole lines.
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("huawei_vrp")]
	[InlineData("huawei_vrpv8")]
	[InlineData(null)]
	[InlineData("cisco_ios")]
	public void ComputeNormalized_OfATextWhoseLinesMerelyContainATimeStamp_KeepsEveryLine(string? deviceType)
	{
		// Arrange
		ConfigNormalizer withoutDrivers = new();

		// Act
		string withDrivers = ConfigHash.ComputeNormalized(TEXT_CONTAINS, deviceType, HostNormalizer.Instance);
		string without = ConfigHash.ComputeNormalized(TEXT_CONTAINS, deviceType, withoutDrivers);

		// Assert
		Assert.Equal(CONTAINS_KEPT, withDrivers);
		Assert.Equal(CONTAINS_KEPT, without);
	}

	/// <summary>
	/// Verifies that a normalizer made without the Huawei drivers keeps the volatile lines for every device type, the three Huawei ones included, so the hash is the one of the kept text: the VRP rules and the family of the platforms exist only with the drivers.
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("HUAWEI")]
	[InlineData("huawei_vrp")]
	[InlineData("huawei_vrpv8")]
	[InlineData(null)]
	[InlineData("something_new")]
	[InlineData("cisco_ios")]
	public void ComputeNormalized_OnANormalizerWithoutTheDrivers_KeepsTheVrpVolatileLines(string? deviceType)
	{
		// Arrange
		ConfigNormalizer normalizer = new();

		// Act
		string hash = ConfigHash.ComputeNormalized(TEXT, deviceType, normalizer);
		string onlyHash = ConfigHash.ComputeNormalized(TEXT_ONLY, deviceType, normalizer);

		// Assert
		Assert.Equal(KEPT, hash);
		Assert.Equal(ONLY_KEPT, onlyHash);
	}

	/// <summary>
	/// Verifies that the normalizer of a container that holds no vendor driver keeps the volatile lines for every device type, the three Huawei ones included, so the hash is the one of the kept text.
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("HUAWEI")]
	[InlineData("huawei_vrp")]
	[InlineData("huawei_vrpv8")]
	[InlineData(null)]
	[InlineData("something_new")]
	[InlineData("cisco_ios")]
	public void ComputeNormalized_OnABareContainer_KeepsTheVrpVolatileLines(string? deviceType)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller();
		using ServiceProvider provider = services.BuildServiceProvider();
		ConfigNormalizer normalizer = provider.GetRequiredService<ConfigNormalizer>();

		// Act
		string hash = ConfigHash.ComputeNormalized(TEXT, deviceType, normalizer);
		string onlyHash = ConfigHash.ComputeNormalized(TEXT_ONLY, deviceType, normalizer);

		// Assert
		Assert.Equal(KEPT, hash);
		Assert.Equal(ONLY_KEPT, onlyHash);
	}
}
