// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Pins the configuration hash of one text whose RouterOS export header lines are written in other letter case than the corpus of the hash matrix uses (<see cref="ConfigHashMatrixTests"/>), for the device types that apply the header rules of the
/// RouterOS family and for the ones that do not.
/// </summary>
/// <remarks>
/// <para>
/// The corpus of the matrix holds the header lines in the case that the router prints them, so it cannot tell a rule that ignores letter case from one that does not. This class pins the hashes of a text with upper-case and mixed-case header lines
/// (<c>BY ROUTEROS</c>, <c>DEC/31/2029</c>, <c>Jan/01/2030 ... BY routeros</c>) as literals, and the literals come from the code as it stood before the RouterOS rules moved into the MikroTik package, where the patterns were compiled
/// ignoring letter case: the text was normalized by the container of a host with the default drivers at the base commit of that move, once, for each of the device types below. The matrix is not extended with the text because every row of it pins one hash
/// for each of its thirteen texts, and its counts are part of what it guards.
/// </para>
/// <para>
/// A device type that resolves to the RouterOS family, or to the family that applies every family, drops all three header lines and hashes like the stable lines alone; a device type of another family keeps them.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigHashRouterOsCaseTests
{
	private const string TEXT = "version 17.6\nhostname edge-r1\n# 2030-01-01 00:00:00 BY ROUTEROS 7.10.1\n# DEC/31/2029 23:59:59 by RouterOS 6.49.17\n# Jan/01/2030 00:00:00 BY routeros 6.49\ninterface GigabitEthernet0/1\n description uplink\n ip address 10.0.0.1 255.255.255.0\n!\nend";

	private const string HEADER_LINES_DROPPED = "CF7EB535959D9268E6B19DB67E5CAC8E9A8CE1D3D71BA33B01963FC048F32BE3";

	private const string HEADER_LINES_KEPT = "77F62B3445991A6686B58795EF2F40870A6912941DFCB383712061D8F5FEA1EA";

	/// <summary>
	/// Verifies the hash of the text under each device type against the literal that the code before the move produced: the device types of the RouterOS family and the ones that apply every family drop the three header lines, the others keep them.
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	/// <param name="expected">The pinned hash.</param>
	[Theory]
	[InlineData("mikrotik_routeros", HEADER_LINES_DROPPED)]
	[InlineData("MIKROTIK_ROUTEROS", HEADER_LINES_DROPPED)]
	[InlineData(null, HEADER_LINES_DROPPED)]
	[InlineData("something_new", HEADER_LINES_DROPPED)]
	[InlineData("cisco_ios", HEADER_LINES_KEPT)]
	[InlineData("cisco_xr", HEADER_LINES_KEPT)]
	[InlineData("juniper_junos", HEADER_LINES_KEPT)]
	[InlineData("linux", HEADER_LINES_KEPT)]
	public void ComputeNormalized_OfATextWithRouterOsHeaderLinesInOtherLetterCase_IsThePinnedHash(string? deviceType, string expected)
	{
		// Act
		string hash = ConfigHash.ComputeNormalized(TEXT, deviceType, HostNormalizer.Instance);

		// Assert
		Assert.Equal(expected, hash);
	}
}
