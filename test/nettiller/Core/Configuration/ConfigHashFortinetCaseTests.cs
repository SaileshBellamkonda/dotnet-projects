// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Pins the configuration hash of one text whose FortiOS header comments are written in other letter case than the corpus of the hash matrix uses (<see cref="ConfigHashMatrixTests"/>), for the device types that apply the FortiOS
/// family and for the ones that do not, with the Fortinet driver in the host and without it.
/// </summary>
/// <remarks>
/// <para>
/// The corpus of the matrix holds the two comments in the case that the device prints them (<c>#config-version=</c>, <c>#conf_file_ver=</c>), so it cannot tell a rule that ignores letter case from one that does not. This class pins the hashes of a
/// text with upper-case and mixed-case comments (<c>#CONFIG-VERSION=</c>, <c>#Conf_File_Ver=</c>, <c>  #config-VERSION=</c> with leading white space, <c>#CONF_FILE_VER=</c>) as literals, and the literals come from the code as it stood before the FortiOS rules moved into the
/// Fortinet package, where the patterns ignored letter case: the text was normalized by the container of a host with the default drivers at the base commit of that move, once, for each of the device types below. The matrix is not extended with the text because
/// its counts are part of what it guards.
/// </para>
/// <para>
/// With the driver in the host, a device type that resolves to the FortiOS family, or to the family that applies every family, drops all four comments and hashes like the stable lines alone; a device type of another family keeps them. Without the driver
/// (a normalizer made with <see cref="ConfigNormalizer(ConfigNormalizerOptions?)"/> and the normalizer of a container that holds no vendor driver) no rule of the FortiOS family exists and <c>fortinet</c> resolves to the family that applies every family,
/// so every device type keeps the four comments: the hash of a FortiOS text that holds a header comment differs from the one with the driver, which is the documented behaviour of the move and is pinned here with the literal of the kept text.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigHashFortinetCaseTests
{
	private const string TEXT = "config system global\n    set hostname edge-fw1\nend\n#CONFIG-VERSION=FGT00X-7.0.0-FW-build0000-300101:opmode=1:vdom=0:user=backupsvc\n#Conf_File_Ver=100000000000001\n  #config-VERSION=FGT60F-6.4.8-FW-build1914-210421:opmode=0:vdom=0:user=admin\n#CONF_FILE_VER=100000000000002\nconfig system interface\n    edit port1\n    next\nend";

	private const string COMMENTS_DROPPED = "0404A200FC3CF0B2FB0C6914FEBC7B2C2D9A3953AF0AF35C480663265A8C4C0D";

	private const string COMMENTS_KEPT = "B5CBE5DCEFB022CADD14C31CEC0F63E3E0BB30A79A5D242EA497BD9DC1123A4F";

	/// <summary>
	/// Verifies the hash of the text under each device type against the literal that the code before the move produced: the device types of the FortiOS family and the ones that apply every family drop the four comments, and the other families keep
	/// them.
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	/// <param name="expected">The pinned hash.</param>
	[Theory]
	[InlineData("fortinet", COMMENTS_DROPPED)]
	[InlineData("FORTINET", COMMENTS_DROPPED)]
	[InlineData(null, COMMENTS_DROPPED)]
	[InlineData("something_new", COMMENTS_DROPPED)]
	[InlineData("cisco_ios", COMMENTS_KEPT)]
	[InlineData("cisco_xr", COMMENTS_KEPT)]
	[InlineData("arista_eos", COMMENTS_KEPT)]
	[InlineData("linux", COMMENTS_KEPT)]
	public void ComputeNormalized_OfATextWithFortinetCommentsInOtherLetterCase_IsThePinnedHash(string? deviceType, string expected)
	{
		// Act
		string hash = ConfigHash.ComputeNormalized(TEXT, deviceType, HostNormalizer.Instance);

		// Assert
		Assert.Equal(expected, hash);
	}

	/// <summary>
	/// Verifies that a normalizer made without the Fortinet driver keeps the four comments for every device type, <c>fortinet</c> in each spelling included, so the hash is the one of the kept text: the FortiOS rules and the family of the platform exist
	/// only with the driver.
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	[Theory]
	[InlineData("fortinet")]
	[InlineData("FORTINET")]
	[InlineData(null)]
	[InlineData("something_new")]
	[InlineData("cisco_ios")]
	public void ComputeNormalized_OnANormalizerWithoutTheDriver_KeepsTheFortinetComments(string? deviceType)
	{
		// Arrange
		ConfigNormalizer normalizer = new();

		// Act
		string hash = ConfigHash.ComputeNormalized(TEXT, deviceType, normalizer);

		// Assert
		Assert.Equal(COMMENTS_KEPT, hash);
	}

	/// <summary>
	/// Verifies that the normalizer of a container that holds no vendor driver keeps the four comments for every device type, <c>fortinet</c> in each spelling included, and that the container resolves the family of the device type to the one that
	/// applies every family.
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	[Theory]
	[InlineData("fortinet")]
	[InlineData("FORTINET")]
	[InlineData(null)]
	[InlineData("something_new")]
	[InlineData("cisco_ios")]
	public void ComputeNormalized_OnABareContainer_KeepsTheFortinetComments(string? deviceType)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller();
		using ServiceProvider provider = services.BuildServiceProvider();
		ConfigNormalizer normalizer = provider.GetRequiredService<ConfigNormalizer>();

		// Act
		string hash = ConfigHash.ComputeNormalized(TEXT, deviceType, normalizer);

		// Assert
		Assert.Equal(COMMENTS_KEPT, hash);
	}
}
