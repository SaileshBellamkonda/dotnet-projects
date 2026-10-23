// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Pins the configuration hash of the text of an FRRouting host that holds lines the volatile-line patterns of other families drop (an NX-OS and EOS header, the IOS progress line, an ASA marker, an IOS clock correction), for the <c>frr</c> device type, with the Frr driver in the
/// host and without it.
/// </summary>
/// <remarks>
/// <para>
/// The Frr driver moved into a package of its own and its configuration family did not change: <c>frr</c> resolves to the family that applies every family, which is also what the core resolves for a device type that its table does not know, so the hash of a text is
/// the same in a host that holds the Frr driver, in a normalizer made with <see cref="ConfigNormalizer(ConfigNormalizerOptions?)"/> and in a container that holds no vendor driver (and in a container that holds the Frr driver and nothing else), as long as the patterns of the other
/// vendors are in the core. Now that they have left, only a host that holds their drivers (the container of the default drivers) drops the lines of the other families under <c>frr</c>; a host without them applies the uptime comment alone, so the text hashes to the literal
/// <c>UPTIME_DROPPED</c> (the literal that the Linux and Vyos case classes pin for the same text under a family without patterns). The move of the Frr driver changed no hash.
/// </para>
/// <para>
/// The literals come from the code as it stood before the Linux and Frr drivers moved into their packages: each text was normalized, for the <c>frr</c> device type, by the container of a host with the default drivers, by a plain normalizer and by a bare container, once, at the base
/// commit of those moves, where the Frr driver was still part of the core and its family was a row of the core table. The three came out equal; the texts are the ones of the Linux case class, which was probed in the same run.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigHashFrrCaseTests
{
	private const string TEXT = "# /etc/ssh/sshd_config\nPort 22\n!Command: cat /etc/ssh/sshd_config\n!Time: Mon Jan  1 00:00:00 2030\nBuilding configuration...\n: Saved\nntp clock-period 17179869\n# uptime 12 days\nPermitRootLogin no";

	private const string TEXT_ONLY = "!Command: cat /etc/ssh/sshd_config\n!Time: Mon Jan  1 00:00:00 2030\nBuilding configuration...\n: Saved\nntp clock-period 17179869\n# uptime 12 days";

	private const string TEXT_CONTAINS = "# /etc/ssh/sshd_config\nPort 22 # !Time: Mon Jan  1 00:00:00 2030\nnote: Building configuration... done\nx : Saved\nntp clock-period 17179869 extra\n!Commands: nothing\nuptime 12 days\nPermitRootLogin no";

	private const string ALL_DROPPED = "A32206BA611A69EDB74CAFB49FED2A74E6741E3581EBF0DC18D4B2031E063F4C";

	private const string ONLY_ALL_DROPPED = "E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855";

	// The hashes of the texts when only the uptime comment goes: observations of the code after the other vendors moved out of the core, equal to the literals that the Linux and Vyos case classes pin for the same texts under a family without patterns.
	private const string UPTIME_DROPPED = "B6EAF99972AE659E78676AEB6B0A357A691D98ABB83240E15256E861A56C905B";

	private const string ONLY_UPTIME_DROPPED = "B61C782E4D73FBECE9B04C8BD49E9D372A40505F1A3A18EC8CB774A545CEA230";

	private const string CONTAINS_KEPT = "E38BDA05B1704ABDA2D9763E2070D4DDC762662B1A02784783DE4D56764A30B8";

	private const string HOST = "host";

	private const string PLAIN = "plain";

	private const string BARE = "bare";

	private const string ONLY_FRR = "onlyFrr";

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

			case ONLY_FRR:
				return ContainerNormalizer(static services => services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddFrrDriver()));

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
	/// Verifies the hash of the text that holds lines of other families under the <c>frr</c> device type, in each host: every family applies, so in the host that holds the drivers of the other vendors every one of those lines goes (the literal that the code before the move produced),
	/// and in a host that holds none only the uptime comment goes.
	/// </summary>
	/// <param name="variant">The host: the container of the default drivers, a plain normalizer, a bare container, or a container that holds the Frr driver only.</param>
	/// <param name="deviceType">The device type, in any letter case.</param>
	/// <param name="expected">The pinned hash.</param>
	[Theory]
	[InlineData(HOST, "frr", ALL_DROPPED)]
	[InlineData(HOST, "FRR", ALL_DROPPED)]
	[InlineData(PLAIN, "frr", UPTIME_DROPPED)]
	[InlineData(PLAIN, "FRR", UPTIME_DROPPED)]
	[InlineData(BARE, "frr", UPTIME_DROPPED)]
	[InlineData(BARE, "FRR", UPTIME_DROPPED)]
	[InlineData(ONLY_FRR, "frr", UPTIME_DROPPED)]
	[InlineData(ONLY_FRR, "FRR", UPTIME_DROPPED)]
	public void ComputeNormalized_OfATextWithLinesOfOtherFamilies_UnderFrr_IsThePinnedHashOfTheHost(string variant, string deviceType, string expected)
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOf(variant);

		// Act
		string hash = ConfigHash.ComputeNormalized(TEXT, deviceType, normalizer);

		// Assert
		Assert.Equal(expected, hash);
	}

	/// <summary>
	/// Verifies the hash of the text that holds only such lines under the <c>frr</c> device type, in each host: in the host that holds the drivers of the other vendors every line goes, so the text hashes like an empty one (the literal that the code before the move produced), and in a host that holds none only the uptime comment goes.
	/// </summary>
	/// <param name="variant">The host: the container of the default drivers, a plain normalizer, a bare container, or a container that holds the Frr driver only.</param>
	/// <param name="expected">The pinned hash.</param>
	[Theory]
	[InlineData(HOST, ONLY_ALL_DROPPED)]
	[InlineData(PLAIN, ONLY_UPTIME_DROPPED)]
	[InlineData(BARE, ONLY_UPTIME_DROPPED)]
	[InlineData(ONLY_FRR, ONLY_UPTIME_DROPPED)]
	public void ComputeNormalized_OfATextWithOnlyLinesOfOtherFamilies_UnderFrr_IsTheHashOfTheHost(string variant, string expected)
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOf(variant);

		// Act
		string hash = ConfigHash.ComputeNormalized(TEXT_ONLY, "frr", normalizer);

		// Assert
		Assert.Equal(expected, hash);
	}

	/// <summary>
	/// Verifies that lines that only contain the fragments of the patterns, or that begin like one with another word, stay under the <c>frr</c> device type in every host: the patterns match whole lines.
	/// </summary>
	/// <param name="variant">The host: the container of the default drivers, a plain normalizer, a bare container, or a container that holds the Frr driver only.</param>
	[Theory]
	[InlineData(HOST)]
	[InlineData(PLAIN)]
	[InlineData(BARE)]
	[InlineData(ONLY_FRR)]
	public void ComputeNormalized_OfATextWhoseLinesMerelyContainTheFragments_UnderFrr_KeepsEveryLineInEveryHost(string variant)
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOf(variant);

		// Act
		string hash = ConfigHash.ComputeNormalized(TEXT_CONTAINS, "frr", normalizer);

		// Assert
		Assert.Equal(CONTAINS_KEPT, hash);
	}
}
