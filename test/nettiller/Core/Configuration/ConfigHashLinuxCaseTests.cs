// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Pins the configuration hash of the text of a Linux host that holds lines the volatile-line patterns of other families drop (an NX-OS and EOS header, the IOS progress line, an ASA marker, an IOS clock correction), for the <c>linux</c> device type and others, with the
/// Linux driver in the host and without it.
/// </summary>
/// <remarks>
/// <para>
/// The text is what <c>cat /etc/ssh/sshd_config</c> could print if a file carried the lines of the other families, so that the rows tell the family of <c>linux</c> apart: with the Linux driver the device type <c>linux</c> resolves to the family that has no pattern of its own, which
/// keeps every one of those lines and drops only the uptime comment that every family drops; without the driver (a normalizer made with <see cref="ConfigNormalizer(ConfigNormalizerOptions?)"/>, and the normalizer of a container that holds no vendor driver) the family table of
/// the core knows nothing about <c>linux</c>, so the device type resolves to the family that applies every family. When the Linux driver moved, the core still held the patterns of the other vendors, so that family dropped the lines of all of them and the hash was different with and
/// without the driver; now that every vendor pattern has left the core, a host without any vendor driver applies only the uptime comment, and the hash is the same as the one with the Linux driver. A host that holds the drivers of the other vendors (the container of the default drivers)
/// still drops them under the device types that apply every family. The matrix of the hashes (<see cref="ConfigHashMatrixTests"/>) is not extended with the texts because its counts are part of what it guards.
/// </para>
/// <para>
/// The literals with the driver come from the code as it stood before the Linux driver moved into its package: each text was normalized by the container of a host with the default drivers at the base commit of that move, once, for each of the device types below. The literal of
/// the device types that resolve to every family without the driver is the literal that the base commit gave for the device type that applies every family (an absent one), because the text holds no line that a rule of a vendor package drops.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigHashLinuxCaseTests
{
	private const string TEXT = "# /etc/ssh/sshd_config\nPort 22\n!Command: cat /etc/ssh/sshd_config\n!Time: Mon Jan  1 00:00:00 2030\nBuilding configuration...\n: Saved\nntp clock-period 17179869\n# uptime 12 days\nPermitRootLogin no";

	private const string TEXT_ONLY = "!Command: cat /etc/ssh/sshd_config\n!Time: Mon Jan  1 00:00:00 2030\nBuilding configuration...\n: Saved\nntp clock-period 17179869\n# uptime 12 days";

	private const string TEXT_CONTAINS = "# /etc/ssh/sshd_config\nPort 22 # !Time: Mon Jan  1 00:00:00 2030\nnote: Building configuration... done\nx : Saved\nntp clock-period 17179869 extra\n!Commands: nothing\nuptime 12 days\nPermitRootLogin no";

	private const string LINUX_KEPT = "B6EAF99972AE659E78676AEB6B0A357A691D98ABB83240E15256E861A56C905B";

	private const string ALL_DROPPED = "A32206BA611A69EDB74CAFB49FED2A74E6741E3581EBF0DC18D4B2031E063F4C";

	private const string ONLY_LINUX_KEPT = "B61C782E4D73FBECE9B04C8BD49E9D372A40505F1A3A18EC8CB774A545CEA230";

	private const string ONLY_ALL_DROPPED = "E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855";

	private const string CONTAINS_KEPT = "E38BDA05B1704ABDA2D9763E2070D4DDC762662B1A02784783DE4D56764A30B8";

	/// <summary>
	/// Verifies the hash of the text under each device type, for a host that holds the Linux driver, against the literal that the code before the move produced: <c>linux</c> in any letter case keeps the lines of the other families, and the device types that apply every
	/// family (a name the table does not know, a suffixed name that the prefix rule does not reach, an absent one) drop them.
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	/// <param name="expected">The pinned hash.</param>
	[Theory]
	[InlineData("linux", LINUX_KEPT)]
	[InlineData("LINUX", LINUX_KEPT)]
	[InlineData("linux_serial", ALL_DROPPED)]
	[InlineData("something_new", ALL_DROPPED)]
	[InlineData(null, ALL_DROPPED)]
	public void ComputeNormalized_OfALinuxTextWithLinesOfOtherFamilies_WithTheDriverInTheHost_IsThePinnedHash(string? deviceType, string expected)
	{
		// Act
		string hash = ConfigHash.ComputeNormalized(TEXT, deviceType, HostNormalizer.Instance);

		// Assert
		Assert.Equal(expected, hash);
	}

	/// <summary>
	/// Verifies the hash of the text that holds only such lines, for a host that holds the Linux driver, against the literal that the code before the move produced: with the driver only the uptime comment goes, so the text still hashes to something, and for the device types that
	/// apply every family every line goes, so the text hashes like an empty one.
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	/// <param name="expected">The pinned hash.</param>
	[Theory]
	[InlineData("linux", ONLY_LINUX_KEPT)]
	[InlineData("something_new", ONLY_ALL_DROPPED)]
	[InlineData(null, ONLY_ALL_DROPPED)]
	public void ComputeNormalized_OfATextWithOnlyLinesOfOtherFamilies_WithTheDriverInTheHost_IsThePinnedHash(string? deviceType, string expected)
	{
		// Act
		string hash = ConfigHash.ComputeNormalized(TEXT_ONLY, deviceType, HostNormalizer.Instance);

		// Assert
		Assert.Equal(expected, hash);
	}

	/// <summary>
	/// Verifies that a normalizer made without the Linux driver resolves <c>linux</c> to every family, which holds no pattern of a vendor in the core any more: the hash is the one that the driver gives (only the uptime comment goes), an observation of the code after the vendors moved, equal to the literal of the first theory for <c>linux</c>.
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	[Theory]
	[InlineData("linux")]
	[InlineData("LINUX")]
	[InlineData("linux_serial")]
	[InlineData("something_new")]
	[InlineData(null)]
	public void ComputeNormalized_OnANormalizerWithoutTheDriver_KeepsTheLinesOfTheOtherFamilies(string? deviceType)
	{
		// Arrange
		ConfigNormalizer normalizer = new();

		// Act
		string hash = ConfigHash.ComputeNormalized(TEXT, deviceType, normalizer);
		string onlyHash = ConfigHash.ComputeNormalized(TEXT_ONLY, deviceType, normalizer);

		// Assert
		Assert.Equal(LINUX_KEPT, hash);
		Assert.Equal(ONLY_LINUX_KEPT, onlyHash);
	}

	/// <summary>
	/// Verifies that the normalizer of a container that holds no vendor driver resolves <c>linux</c> to every family, like a normalizer made without the driver: the hash of the text is the one that the driver gives, because no vendor pattern is left to apply.
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	[Theory]
	[InlineData("linux")]
	[InlineData("LINUX")]
	[InlineData("linux_serial")]
	[InlineData("something_new")]
	[InlineData(null)]
	public void ComputeNormalized_OnABareContainer_KeepsTheLinesOfTheOtherFamilies(string? deviceType)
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
		Assert.Equal(LINUX_KEPT, hash);
		Assert.Equal(ONLY_LINUX_KEPT, onlyHash);
	}

	/// <summary>
	/// Verifies that the normalizer of a container that adds the Linux driver with its verb, and nothing else, resolves <c>linux</c> to the family without patterns: the hash is the one of a host with the default drivers, so the driver and not the umbrella package puts the family
	/// in force.
	/// </summary>
	[Fact]
	public void ComputeNormalized_OnAContainerThatAddsOnlyTheLinuxDriver_KeepsTheLinesOfTheOtherFamilies()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddLinuxDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		ConfigNormalizer normalizer = provider.GetRequiredService<ConfigNormalizer>();

		// Act
		string hash = ConfigHash.ComputeNormalized(TEXT, "linux", normalizer);
		string onlyHash = ConfigHash.ComputeNormalized(TEXT_ONLY, "linux", normalizer);
		string other = ConfigHash.ComputeNormalized(TEXT, "something_new", normalizer);

		// Assert
		Assert.Equal(LINUX_KEPT, hash);
		Assert.Equal(ONLY_LINUX_KEPT, onlyHash);
		Assert.Equal(LINUX_KEPT, other);
	}

	/// <summary>
	/// Verifies that lines that only contain the fragments of the patterns, or that begin like one with another word, stay for every device type with the driver and without it: the patterns match whole lines.
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	[Theory]
	[InlineData("linux")]
	[InlineData("something_new")]
	[InlineData(null)]
	public void ComputeNormalized_OfATextWhoseLinesMerelyContainTheFragments_KeepsEveryLine(string? deviceType)
	{
		// Arrange
		ConfigNormalizer withoutDriver = new();

		// Act
		string withDriver = ConfigHash.ComputeNormalized(TEXT_CONTAINS, deviceType, HostNormalizer.Instance);
		string without = ConfigHash.ComputeNormalized(TEXT_CONTAINS, deviceType, withoutDriver);

		// Assert
		Assert.Equal(CONTAINS_KEPT, withDriver);
		Assert.Equal(CONTAINS_KEPT, without);
	}
}
