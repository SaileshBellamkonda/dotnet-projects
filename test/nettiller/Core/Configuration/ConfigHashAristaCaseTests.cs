// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Pins the configuration hash of texts that hold the three comment lines an EOS device prints with a time or a command (the time of the read, the command that produced the output, and the time and user of the last change of the startup configuration), written in other letter
/// case than the corpus of the hash matrix uses (<see cref="ConfigHashMatrixTests"/>), for the device types that apply the EOS family and for the ones that do not, with the Arista driver in the host and without it.
/// </summary>
/// <remarks>
/// <para>
/// The corpus of the matrix holds the comments in the case that the device prints them, so it cannot tell a rule that ignores letter case from one that does not, or a rule that matches the whole line from one that matches part of it. This class pins the hashes of a text with
/// upper-case, mixed-case and indented comments, of a text that holds only such lines, and of a text whose lines merely look like them, as literals. The matrix is not extended with the texts because its counts are part of what it guards.
/// </para>
/// <para>
/// With the driver in the host, the device type <c>arista_eos</c> resolves to the EOS family, and an absent device type and an unknown one resolve to the family that applies every family: all of them drop the volatile lines and hash like the stable lines alone, while a device type
/// of another family keeps them (the one of NX-OS reads the <c>!Time:</c> and <c>!Command:</c> lines written without a blank after the mark as its own and drops those). A line that merely looks like a comment of the rules stays for every device type.
/// </para>
/// <para>
/// Where the literals come from, row by row. Nineteen rows are base literals: the rows of the first three theories and the <c>cisco_ios</c> row of each of the two theories for a host without the driver. Each text was normalized for each device type of those rows by the code as
/// it stood at the base commit of the move (the container of a host with the default drivers, a normalizer made with the public constructor, and the normalizer of a bare container), where the EOS patterns ignored letter case; those rows are green there. Eight rows are observations made after the
/// move: the rows <c>arista_eos</c>, <c>ARISTA_EOS</c>, <see langword="null"/> and <c>something_new</c> of each of the two theories for a host without the driver. After the move these device types resolve to the family that applies every family without the EOS rules, and since the Cisco rules have left the core as well no vendor rule remains for them: they keep every line, like the <c>cisco_ios</c> row (<c>KEPT</c> and <c>ONLY_KEPT</c>), and at the base commit these eight rows are red, because all three kinds of EOS line are dropped there.
/// </para>
/// <para>
/// What a host without the driver does with an EOS text. Without the driver no pattern of EOS exists, and a host that has the Cisco drivers too reads the lines through the patterns of NX-OS (<c>^\s*!Time:</c> and <c>^\s*!Command:</c>, ignoring letter case) for the device types that apply every family; those
/// need the word directly after the exclamation mark, so they would not drop the lines that EOS prints with a blank after the mark (<c>! Time:</c>, <c>!   time:</c> and <c>! Command:</c>), only the spellings of the test text written without a blank (<c>!TIME:</c>, <c>!COMMAND:</c> and <c>!command:</c>). The rows
/// of a host without any vendor driver keep every line, so the hash of an EOS text that holds such lines differs from the one with the driver, which is the documented behaviour of the move; the device type of IOS keeps every line as well.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigHashAristaCaseTests
{
	private const string TEXT = "hostname leaf1\n! Time: Tue Jan  1 00:00:00 2030\n!TIME: Tue Jan  1 00:00:00 2030\n   !   time: Tue Jan  1 00:00:00 2030\n! Command: show running-config\n!COMMAND: show running-config\n  !command: show running-config all\n! Startup-config last modified at  Tue Jan  1 00:00:00 2030 by backupsvc\n!STARTUP-CONFIG LAST MODIFIED AT  Tue Jan  1 00:00:00 2030 BY BACKUPSVC\n   ! startup-config Last Modified at x\ninterface Ethernet1\n   description uplink\nend";

	private const string TEXT_ONLY = "! Time: Tue Jan  1 00:00:00 2030\n!TIME: Tue Jan  1 00:00:00 2030\n   !   time: Tue Jan  1 00:00:00 2030\n! Command: show running-config\n!COMMAND: show running-config\n  !command: show running-config all\n! Startup-config last modified at  Tue Jan  1 00:00:00 2030 by backupsvc\n!STARTUP-CONFIG LAST MODIFIED AT  Tue Jan  1 00:00:00 2030 BY BACKUPSVC\n   ! startup-config Last Modified at x";

	private const string TEXT_LOOKS_LIKE = "hostname leaf1\n!!Time: Tue Jan  1 00:00:00 2030\n! Timeout 5\n x ! Time: Tue Jan  1 00:00:00 2030\n! Commands follow\n!! Command: show running-config\n! Startup-config last modified\n! Startup-config is empty\n x ! Startup-config last modified at Tue Jan  1 00:00:00 2030\ninterface Ethernet1\n   description uplink\nend";

	private const string DROPPED = "4C09738C53A73BCEB86A95321E8E5A14437D6CCDB29C9B056580E001C41F3BCB";

	private const string KEPT = "6F80A0A7AB127CD49A23E07232BF765DB1023BCE446B87AF317599BA7E7486AD";

	private const string ONLY_DROPPED = "E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855";

	private const string ONLY_KEPT = "0476D9A4C9F8B9F420B7F16E856769911CD61E6F681939707797B08A398418FA";

	private const string NXOS_DROPPED = "1114C4ED42B30B2EC4352C056E47239D463C7FD98D88C77DB81888C496C7926C";

	private const string NXOS_ONLY_DROPPED = "08EE6525BEF341F8E73175B3EFFDDB67C0B59659FF850E661E491483878326EF";

	private const string LOOKS_LIKE_KEPT = "C9BE0DFC853D9E860490D64FD406C9A8DBBE128373390A0AF4D63B01ED96DD64";

	/// <summary>
	/// Verifies the hash of the text with the volatile lines in other letter case under each device type against the literal that the code before the move produced: the device type of the EOS family and the ones that apply every family drop the lines, and the other
	/// families keep them, except that NX-OS drops the lines of its own <c>!Time:</c> and <c>!Command:</c> rules (those written without a blank after the mark).
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	/// <param name="expected">The pinned hash.</param>
	[Theory]
	[InlineData("arista_eos", DROPPED)]
	[InlineData("ARISTA_EOS", DROPPED)]
	[InlineData(null, DROPPED)]
	[InlineData("something_new", DROPPED)]
	[InlineData("cisco_nxos", NXOS_DROPPED)]
	[InlineData("cisco_ios", KEPT)]
	[InlineData("cisco_xr", KEPT)]
	[InlineData("juniper_junos", KEPT)]
	[InlineData("linux", KEPT)]
	public void ComputeNormalized_OfATextWithEosVolatileLinesInOtherLetterCase_IsThePinnedHash(string? deviceType, string expected)
	{
		// Act
		string hash = ConfigHash.ComputeNormalized(TEXT, deviceType, HostNormalizer.Instance);

		// Assert
		Assert.Equal(expected, hash);
	}

	/// <summary>
	/// Verifies the hash of the text that holds only volatile lines under each device type against the literal that the code before the move produced: the device type of the EOS family and the ones that apply every family drop every line, so the text hashes like an empty
	/// one, and the other families keep them, except that NX-OS drops the lines of its own <c>!Time:</c> and <c>!Command:</c> rules (those written without a blank after the mark).
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	/// <param name="expected">The pinned hash.</param>
	[Theory]
	[InlineData("arista_eos", ONLY_DROPPED)]
	[InlineData(null, ONLY_DROPPED)]
	[InlineData("cisco_nxos", NXOS_ONLY_DROPPED)]
	[InlineData("cisco_ios", ONLY_KEPT)]
	[InlineData("linux", ONLY_KEPT)]
	public void ComputeNormalized_OfATextWithOnlyEosVolatileLines_IsThePinnedHash(string? deviceType, string expected)
	{
		// Act
		string hash = ConfigHash.ComputeNormalized(TEXT_ONLY, deviceType, HostNormalizer.Instance);

		// Assert
		Assert.Equal(expected, hash);
	}

	/// <summary>
	/// Verifies that lines that only look like a comment of the rules (another number of exclamation marks, another word that starts the same, a sentence without its preposition, text in front of the mark) stay for every device type, the Arista one included, with the
	/// driver in the host and without it: the rules match whole lines.
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	[Theory]
	[InlineData("arista_eos")]
	[InlineData(null)]
	[InlineData("cisco_ios")]
	public void ComputeNormalized_OfATextWhoseLinesMerelyLookLikeAComment_KeepsEveryLine(string? deviceType)
	{
		// Arrange
		ConfigNormalizer withoutDriver = new();

		// Act
		string withDriver = ConfigHash.ComputeNormalized(TEXT_LOOKS_LIKE, deviceType, HostNormalizer.Instance);
		string without = ConfigHash.ComputeNormalized(TEXT_LOOKS_LIKE, deviceType, withoutDriver);

		// Assert
		Assert.Equal(LOOKS_LIKE_KEPT, withDriver);
		Assert.Equal(LOOKS_LIKE_KEPT, without);
	}

	/// <summary>
	/// Verifies the hash under each device type of a normalizer made without the Arista driver. The <c>cisco_ios</c> row is a base literal: IOS keeps every line. The rows <c>arista_eos</c>, <c>ARISTA_EOS</c>, <see langword="null"/> and <c>something_new</c> are observations made after the move (red at
	/// the base commit): the EOS rules and the family of the platform exist only with the driver, and no other vendor rule exists in the core, so these device types keep every line, like <c>cisco_ios</c>.
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	/// <param name="expected">The pinned hash of the text with the volatile lines in other letter case.</param>
	/// <param name="expectedOnly">The pinned hash of the text that holds only volatile lines.</param>
	[Theory]
	[InlineData("arista_eos", KEPT, ONLY_KEPT)]
	[InlineData("ARISTA_EOS", KEPT, ONLY_KEPT)]
	[InlineData(null, KEPT, ONLY_KEPT)]
	[InlineData("something_new", KEPT, ONLY_KEPT)]
	[InlineData("cisco_ios", KEPT, ONLY_KEPT)]
	public void ComputeNormalized_OnANormalizerWithoutTheDriver_KeepsEveryEosLine(string? deviceType, string expected, string expectedOnly)
	{
		// Arrange
		ConfigNormalizer normalizer = new();

		// Act
		string hash = ConfigHash.ComputeNormalized(TEXT, deviceType, normalizer);
		string onlyHash = ConfigHash.ComputeNormalized(TEXT_ONLY, deviceType, normalizer);

		// Assert
		Assert.Equal(expected, hash);
		Assert.Equal(expectedOnly, onlyHash);
	}

	/// <summary>
	/// Verifies the hash under each device type of the normalizer of a container that holds no vendor driver, with the same expectations as the normalizer made without the driver: the <c>cisco_ios</c> row is a base literal, and the rows <c>arista_eos</c>, <c>ARISTA_EOS</c>,
	/// <see langword="null"/> and <c>something_new</c> are observations made after the move (red at the base commit) that keep every line.
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	/// <param name="expected">The pinned hash of the text with the volatile lines in other letter case.</param>
	/// <param name="expectedOnly">The pinned hash of the text that holds only volatile lines.</param>
	[Theory]
	[InlineData("arista_eos", KEPT, ONLY_KEPT)]
	[InlineData("ARISTA_EOS", KEPT, ONLY_KEPT)]
	[InlineData(null, KEPT, ONLY_KEPT)]
	[InlineData("something_new", KEPT, ONLY_KEPT)]
	[InlineData("cisco_ios", KEPT, ONLY_KEPT)]
	public void ComputeNormalized_OnABareContainer_KeepsEveryEosLine(string? deviceType, string expected, string expectedOnly)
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
		Assert.Equal(expected, hash);
		Assert.Equal(expectedOnly, onlyHash);
	}
}
