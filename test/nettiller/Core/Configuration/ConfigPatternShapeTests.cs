// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of the exact line shapes each built-in volatile-line pattern drops or keeps: the words and punctuation that must be present, what may vary, and the look-alike lines that must survive.
/// </summary>
/// <remarks>
/// <para>
/// Every row is a device type, a line and whether the normalizer drops the line. All matching is case-insensitive over one whole line, leading white space is always allowed, and trailing white space is trimmed before
/// the patterns run. A row that looks like it should be dropped but is kept records how strict the pattern is today.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigPatternShapeTests
{
	private static readonly (string DeviceType, string Line, bool Dropped)[] _rows =
	[
		// common.uptime-comment: a comment mark, optional white space, an optional word, and the whole word uptime.
		("linux", "# uptime 12 days", true),
		("linux", "#System uptime is 5", true),
		("cisco_ios", "! System uptime is 3 weeks, 1 day", true),
		("cisco_ios", "!uptime 5", true),
		("linux", "# uptime-hours 5", true),
		("linux", "# uptimeout 5", false),
		("cisco_ios", "! The uptime is 5", false),
		("linux", "// uptime 5", false),
		("linux", "uptime is 5", false),
	];

	/// <summary>Gets one row per line of the table: the device type, the line, and whether it is dropped.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<string, string, bool> ShapeRows()
	{
		TheoryData<string, string, bool> rows = [];
		foreach ((string deviceType, string line, bool dropped) in _rows)
		{
			rows.Add(deviceType, line, dropped);
		}

		return rows;
	}

	/// <summary>
	/// Verifies, for each line of the table, that the normalizer drops it or keeps it as the row says, with one ordinary line on either side that is never touched.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	/// <param name="dropped">Whether the line is dropped.</param>
	[Theory]
	[MemberData(nameof(ShapeRows))]
	public void Normalize_BuiltInPatternShapes_DropsOrKeeps(string deviceType, string line, bool dropped)
	{
		// Arrange
		string input = $"hostname r1\n{line}\nend";

		// Act
		string normalized = HostNormalizer.Instance.Normalize(input, deviceType);

		// Assert
		Assert.Equal(dropped ? "hostname r1\nend" : input, normalized);
	}

	/// <summary>
	/// Verifies that the header comment of EOS is dropped and that what surrounds it is not disturbed, with the spelling without the space that the Cisco NX-OS header shares (the line that two patterns match, one of them in the Cisco package, is pinned there).
	/// </summary>
	[Fact]
	public void Normalize_EosCommandHeaderWithoutTheSpace_IsDroppedAndTheSurroundingLinesAreNot()
	{
		// Arrange
		const string INPUT = "hostname r1\n!Command: show running-config\nend";

		// Act
		string normalized = HostNormalizer.Instance.Normalize(INPUT, "arista_eos");

		// Assert
		Assert.Equal("hostname r1\nend", normalized);
		Assert.True(HostNormalizer.Instance.IsVolatileLine("!Command: show running-config", "arista_eos"));
	}

	/// <summary>
	/// Verifies that the order in which patterns are listed does not change the result: two normalizers whose additional patterns are the same patterns in the other order give the same output, for lines that one
	/// pattern matches, the other matches, both match and neither matches.
	/// </summary>
	[Fact]
	public void Normalize_PatternOrder_DoesNotMatter()
	{
		// Arrange
		ConfigNormalizerOptions forward = new();
		forward.AdditionalPatterns.Add("^alpha");
		forward.AdditionalPatterns.Add("omega$");
		ConfigNormalizerOptions backward = new();
		backward.AdditionalPatterns.Add("omega$");
		backward.AdditionalPatterns.Add("^alpha");
		const string INPUT = "keep one\nalpha only\nonly omega\nalpha and omega\nkeep two";

		// Act
		string first = new ConfigNormalizer(forward).Normalize(INPUT, "cisco_ios");
		string second = new ConfigNormalizer(backward).Normalize(INPUT, "cisco_ios");

		// Assert
		Assert.Equal("keep one\nkeep two", first);
		Assert.Equal(first, second);
	}
}
