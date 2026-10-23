// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Pins the configuration hash of one text whose Junos header comments are written in other letter case than the corpus of the hash matrix uses (<see cref="ConfigHashMatrixTests"/>), for the device types that apply the Junos
/// family and for the ones that do not.
/// </summary>
/// <remarks>
/// <para>
/// The corpus of the matrix holds the comment of the last commit in the case that the device prints it, so it cannot tell a rule that ignores letter case from one that does not for that rule. This class pins the hashes of a
/// text with upper-case and mixed-case comments (<c>## LAST COMMIT:</c>, <c>## Last Changed:</c>, <c>##   last CHANGED:</c>) as literals, and the literals come from the code as it stood before the Junos rules moved into the Juniper package, where
/// the patterns ignored letter case: the text was normalized by the container of a host with the default drivers at the base commit of that move, once, for each of the device types below. The matrix is not extended with the text because
/// its counts are part of what it guards.
/// </para>
/// <para>
/// A device type that resolves to the Junos family, or to the family that applies every family, drops all three comments and hashes like the stable lines alone; a device type of another family keeps them.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigHashJunosCaseTests
{
	private const string TEXT = "system {\n    host-name edge-r1;\n}\n## LAST COMMIT: 2030-01-01 00:00:00 UTC by backupsvc\n## Last Changed: 2030-01-01 00:00:00 UTC\n##   last CHANGED: 2031-02-03 04:05:06 UTC\ninterfaces {\n    ge-0/0/1 {\n        description uplink;\n    }\n}";

	private const string COMMENTS_DROPPED = "CD47F860EB578D60A25E0D31F8E0D84DFF8F53664BBC449C9B23F6A0253B4564";

	private const string COMMENTS_KEPT = "2966917D6401916B592E43B5234E8CB8B149095D5938EB2B398606B8D608B58C";

	/// <summary>
	/// Verifies the hash of the text under each device type against the literal that the code before the move produced: the device types of the Junos family and the ones that apply every family drop the three comments, and the
	/// other families keep them.
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	/// <param name="expected">The pinned hash.</param>
	[Theory]
	[InlineData("juniper_junos", COMMENTS_DROPPED)]
	[InlineData("JUNIPER_JUNOS", COMMENTS_DROPPED)]
	[InlineData("juniper", COMMENTS_DROPPED)]
	[InlineData(null, COMMENTS_DROPPED)]
	[InlineData("something_new", COMMENTS_DROPPED)]
	[InlineData("cisco_ios", COMMENTS_KEPT)]
	[InlineData("cisco_xr", COMMENTS_KEPT)]
	[InlineData("arista_eos", COMMENTS_KEPT)]
	[InlineData("linux", COMMENTS_KEPT)]
	public void ComputeNormalized_OfATextWithJunosCommentsInOtherLetterCase_IsThePinnedHash(string? deviceType, string expected)
	{
		// Act
		string hash = ConfigHash.ComputeNormalized(TEXT, deviceType, HostNormalizer.Instance);

		// Assert
		Assert.Equal(expected, hash);
	}
}
