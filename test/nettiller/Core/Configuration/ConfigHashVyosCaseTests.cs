// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Pins the configuration hash of a text that holds lines the volatile-line patterns of other families drop (an NX-OS and EOS header, the IOS progress line, an ASA marker, an IOS clock correction), for the three device types of VyOS (<c>vyos</c>,
/// <c>vyatta_vyos</c> and <c>brocade_vyos</c>), with the Vyos driver in the host and without it.
/// </summary>
/// <remarks>
/// <para>
/// With the Vyos driver the platform <c>vyos</c> resolves to the family that has no pattern of its own, which keeps every one of those lines and drops only the uptime comment that every family drops, and the two aliases resolve to the family that applies every family,
/// because the verb that adds the driver switches them to it by name (the description of a platform has one family for all of its names, and the family of the platform would change the hash of the snapshots made under the aliases). Without the driver (a normalizer made with
/// <see cref="ConfigNormalizer(ConfigNormalizerOptions?)"/>, the normalizer of a container that holds no vendor driver, and the normalizer of a container from which the driver was removed again) all three device types resolve to the family that applies every family and drop the lines of
/// all of them. So, as long as the patterns of the other vendors were in the core, the hash of such a text under <c>vyos</c> was different with and without the driver, which is the documented behaviour of the move of the VyOS driver. Now that every vendor pattern has left the core, a host
/// that holds no vendor driver applies the uptime comment alone under every device type, so its hash equals the one that the driver gives under <c>vyos</c>; only the host that holds the drivers of the other vendors (the container of the default drivers) still drops their lines under the
/// device types that apply every family. The matrix of the hashes (<see cref="ConfigHashMatrixTests"/>) is not extended with the texts because its counts are part of what it guards.
/// </para>
/// <para>
/// The literals of the rows with the driver in the host come from the code as it stood before the Linux, Frr and Vyos drivers moved into their packages: each text was normalized, for each device type below, by the container of a host with the default drivers, by a plain
/// normalizer and by a bare container, once, at the base commit of those moves, where VyOS was still part of the core and its family a row of the core table, the two aliases were name rules of the table, and the three names were registered drivers. The hash under <c>vyos</c>
/// at that commit is the literal of the family without patterns (the same text gives the same hash under <c>linux</c> with the Linux driver), and the hash under each alias is the literal of the family that applies every family (the same text gives the same hash under an absent device
/// type). The texts are the ones of the Linux case class. Which rows are base literals: every row of the hosts that hold the driver, and the rows under the two aliases and under every other device type in every host. Which rows are observations of the code after the move: the rows
/// under <c>vyos</c> in a host that holds no Vyos driver (the plain normalizer, the bare container and the container from which the driver was removed again). At the base commit there was no such host, and all three variants gave the family-without-patterns literal for <c>vyos</c>
/// there, because the platform was in the core table and in the default drivers; after the move the value under <c>vyos</c> in those hosts is the value of an absent device type, which the move changes on purpose.
/// </para>
/// <para>
/// The host named <c>removed</c> below is a container that added the driver and removed it again: the configuration-rules scope has no verb that takes a switch out, so the two switches of the aliases stay in force, and what a host sees is unchanged, because a device
/// type that no platform names applies every family anyway.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigHashVyosCaseTests
{
	private const string TEXT = "# /etc/ssh/sshd_config\nPort 22\n!Command: cat /etc/ssh/sshd_config\n!Time: Mon Jan  1 00:00:00 2030\nBuilding configuration...\n: Saved\nntp clock-period 17179869\n# uptime 12 days\nPermitRootLogin no";

	private const string TEXT_ONLY = "!Command: cat /etc/ssh/sshd_config\n!Time: Mon Jan  1 00:00:00 2030\nBuilding configuration...\n: Saved\nntp clock-period 17179869\n# uptime 12 days";

	private const string TEXT_CONTAINS = "# /etc/ssh/sshd_config\nPort 22 # !Time: Mon Jan  1 00:00:00 2030\nnote: Building configuration... done\nx : Saved\nntp clock-period 17179869 extra\n!Commands: nothing\nuptime 12 days\nPermitRootLogin no";

	private const string VYOS_KEPT = "B6EAF99972AE659E78676AEB6B0A357A691D98ABB83240E15256E861A56C905B";

	private const string ALL_DROPPED = "A32206BA611A69EDB74CAFB49FED2A74E6741E3581EBF0DC18D4B2031E063F4C";

	private const string ONLY_VYOS_KEPT = "B61C782E4D73FBECE9B04C8BD49E9D372A40505F1A3A18EC8CB774A545CEA230";

	private const string ONLY_ALL_DROPPED = "E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855";

	private const string CONTAINS_KEPT = "E38BDA05B1704ABDA2D9763E2070D4DDC762662B1A02784783DE4D56764A30B8";

	private const string HOST = "host";

	private const string ONLY_VYOS = "onlyVyos";

	private const string PLAIN = "plain";

	private const string BARE = "bare";

	private const string REMOVED = "removed";

	private static ConfigNormalizer NormalizerOf(string variant)
	{
		switch (variant)
		{
			case HOST:
				return HostNormalizer.Instance;

			case PLAIN:
				return new ConfigNormalizer();

			case BARE:
				return ContainerNormalizer(static services => services.AddNetTiller());

			case ONLY_VYOS:
				return ContainerNormalizer(static services => services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddVyosDriver()));

			case REMOVED:
				return ContainerNormalizer(static services => services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddVyosDriver().RemoveVyosDriver()));

			default:
				throw new ArgumentOutOfRangeException(nameof(variant), variant, "No such host.");
		}
	}

	private static ConfigNormalizer ContainerNormalizer(Action<IServiceCollection> register)
	{
		ServiceCollection services = new();
		register(services);
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<ConfigNormalizer>();
	}

	/// <summary>
	/// Verifies the hash of the text that holds lines of other families, and of the text that holds only such lines, under each device type of VyOS and a few others, in a host that holds the Vyos driver, against the literals that the code before the move produced:
	/// <c>vyos</c> in any letter case keeps the lines of the other families, and the aliases, a suffixed name that nothing names, an unknown one and an absent one drop them.
	/// </summary>
	/// <param name="variant">The host: the container of the default drivers, or a container that holds the Vyos driver only.</param>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	/// <param name="expected">The pinned hash of the text.</param>
	/// <param name="expectedOnly">The pinned hash of the text that holds only lines of other families.</param>
	[Theory]
	[InlineData(HOST, "vyos", VYOS_KEPT, ONLY_VYOS_KEPT)]
	[InlineData(HOST, "VYOS", VYOS_KEPT, ONLY_VYOS_KEPT)]
	[InlineData(HOST, "vyatta_vyos", ALL_DROPPED, ONLY_ALL_DROPPED)]
	[InlineData(HOST, "Vyatta_VyOS", ALL_DROPPED, ONLY_ALL_DROPPED)]
	[InlineData(HOST, "brocade_vyos", ALL_DROPPED, ONLY_ALL_DROPPED)]
	[InlineData(HOST, "BROCADE_VYOS", ALL_DROPPED, ONLY_ALL_DROPPED)]
	[InlineData(HOST, "vyos_ssh", ALL_DROPPED, ONLY_ALL_DROPPED)]
	[InlineData(HOST, "something_new", ALL_DROPPED, ONLY_ALL_DROPPED)]
	[InlineData(HOST, null, ALL_DROPPED, ONLY_ALL_DROPPED)]
	[InlineData(ONLY_VYOS, "vyos", VYOS_KEPT, ONLY_VYOS_KEPT)]
	[InlineData(ONLY_VYOS, "VYOS", VYOS_KEPT, ONLY_VYOS_KEPT)]
	[InlineData(ONLY_VYOS, "vyatta_vyos", VYOS_KEPT, ONLY_VYOS_KEPT)]
	[InlineData(ONLY_VYOS, "Vyatta_VyOS", VYOS_KEPT, ONLY_VYOS_KEPT)]
	[InlineData(ONLY_VYOS, "brocade_vyos", VYOS_KEPT, ONLY_VYOS_KEPT)]
	[InlineData(ONLY_VYOS, "BROCADE_VYOS", VYOS_KEPT, ONLY_VYOS_KEPT)]
	[InlineData(ONLY_VYOS, "vyos_ssh", VYOS_KEPT, ONLY_VYOS_KEPT)]
	[InlineData(ONLY_VYOS, "something_new", VYOS_KEPT, ONLY_VYOS_KEPT)]
	[InlineData(ONLY_VYOS, null, VYOS_KEPT, ONLY_VYOS_KEPT)]
	public void ComputeNormalized_OfATextWithLinesOfOtherFamilies_WithTheDriverInTheHost_IsThePinnedHash(string variant, string? deviceType, string expected, string expectedOnly)
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOf(variant);

		// Act
		string hash = ConfigHash.ComputeNormalized(TEXT, deviceType, normalizer);
		string onlyHash = ConfigHash.ComputeNormalized(TEXT_ONLY, deviceType, normalizer);

		// Assert
		Assert.Equal(expected, hash);
		Assert.Equal(expectedOnly, onlyHash);
	}

	/// <summary>
	/// Verifies that every host that holds no vendor driver resolves the three device types of VyOS to every family, which holds no pattern of a vendor in the core any more, so only the uptime comment goes: the hash is the literal that the driver gives under <c>vyos</c> (an
	/// observation of the code after the other vendors moved out of the core), and under each alias it is the literal of the rows above for a host that holds no vendor pattern.
	/// </summary>
	/// <param name="variant">The host: a plain normalizer, a bare container, or a container that added the driver and removed it again.</param>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData(PLAIN, "vyos")]
	[InlineData(PLAIN, "VYOS")]
	[InlineData(PLAIN, "vyatta_vyos")]
	[InlineData(PLAIN, "brocade_vyos")]
	[InlineData(BARE, "vyos")]
	[InlineData(BARE, "VYOS")]
	[InlineData(BARE, "vyatta_vyos")]
	[InlineData(BARE, "brocade_vyos")]
	[InlineData(REMOVED, "vyos")]
	[InlineData(REMOVED, "VYOS")]
	[InlineData(REMOVED, "vyatta_vyos")]
	[InlineData(REMOVED, "brocade_vyos")]
	public void ComputeNormalized_OnAHostWithoutTheDriver_KeepsTheLinesOfTheOtherFamilies(string variant, string deviceType)
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOf(variant);

		// Act
		string hash = ConfigHash.ComputeNormalized(TEXT, deviceType, normalizer);
		string onlyHash = ConfigHash.ComputeNormalized(TEXT_ONLY, deviceType, normalizer);

		// Assert
		Assert.Equal(VYOS_KEPT, hash);
		Assert.Equal(ONLY_VYOS_KEPT, onlyHash);
	}

	/// <summary>
	/// Verifies that lines that only contain the fragments of the patterns, or that begin like one with another word, stay for the three device types of VyOS in every host, with the driver and without it: the patterns match whole lines.
	/// </summary>
	/// <param name="variant">The host.</param>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData(HOST, "vyos")]
	[InlineData(HOST, "vyatta_vyos")]
	[InlineData(HOST, "brocade_vyos")]
	[InlineData(ONLY_VYOS, "vyos")]
	[InlineData(ONLY_VYOS, "vyatta_vyos")]
	[InlineData(ONLY_VYOS, "brocade_vyos")]
	[InlineData(PLAIN, "vyos")]
	[InlineData(PLAIN, "vyatta_vyos")]
	[InlineData(PLAIN, "brocade_vyos")]
	[InlineData(BARE, "vyos")]
	[InlineData(BARE, "vyatta_vyos")]
	[InlineData(BARE, "brocade_vyos")]
	[InlineData(REMOVED, "vyos")]
	[InlineData(REMOVED, "vyatta_vyos")]
	[InlineData(REMOVED, "brocade_vyos")]
	public void ComputeNormalized_OfATextWhoseLinesMerelyContainTheFragments_KeepsEveryLine(string variant, string deviceType)
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOf(variant);

		// Act
		string hash = ConfigHash.ComputeNormalized(TEXT_CONTAINS, deviceType, normalizer);

		// Assert
		Assert.Equal(CONTAINS_KEPT, hash);
	}
}
