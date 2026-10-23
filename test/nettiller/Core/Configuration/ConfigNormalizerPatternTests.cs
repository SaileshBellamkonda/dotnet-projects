// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Table-driven tests of every built-in volatile-line pattern: each pattern drops the real output line it was derived from,
/// keeps a look-alike line, and applies to every device type (the core holds the shared patterns only; the patterns of a platform family belong to the package that supplies the platform).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigNormalizerPatternTests
{
	/// <summary>One row of the table: a pattern, a device type it applies to, a line it must drop, and a line it must keep.</summary>
	/// <param name="PatternId">The identifier of the built-in pattern.</param>
	/// <param name="DeviceType">A device type the pattern applies to.</param>
	/// <param name="Dropped">A line taken from real device output that the pattern must drop.</param>
	/// <param name="Kept">A look-alike line that must survive.</param>
	private sealed record PatternCase(string PatternId, string DeviceType, string Dropped, string Kept);

	private static readonly PatternCase[] _table =
	[
		new("common.uptime-comment", "linux", "# uptime 12 days", "# uptimeout 5"),
		new("common.uptime-comment", "cisco_ios", "! System uptime is 3 weeks, 1 day", "! Uptimeout"),
	];

	/// <summary>Gets rows of pattern identifier, device type, and the line the pattern must drop.</summary>
	public static TheoryData<string, string, string> DropCases { get; } = Build(static row => (row.PatternId, row.DeviceType, row.Dropped));

	/// <summary>Gets rows of pattern identifier, device type, and the look-alike line the pattern must keep.</summary>
	public static TheoryData<string, string, string> KeepCases { get; } = Build(static row => (row.PatternId, row.DeviceType, row.Kept));

	private static TheoryData<string, string, string> Build(Func<PatternCase, (string, string, string)> select)
	{
		TheoryData<string, string, string> data = [];
		foreach (PatternCase row in _table)
		{
			(string first, string second, string third) = select(row);
			data.Add(first, second, third);
		}

		return data;
	}

	#region Table

	/// <summary>
	/// Verifies that the pattern drops the real output line it was derived from when the device type belongs to its family.
	/// </summary>
	[Theory]
	[MemberData(nameof(DropCases))]
	public void Normalize_BuiltInPattern_DropsTheDocumentedLine(string patternId, string deviceType, string dropped)
	{
		// Arrange
		Assert.False(string.IsNullOrEmpty(patternId));
		string input = $"hostname r1\n{dropped}\nend";

		// Act
		string normalized = HostNormalizer.Instance.Normalize(input, deviceType);

		// Assert
		Assert.Equal("hostname r1\nend", normalized);
	}

	/// <summary>
	/// Verifies that a look-alike line is not dropped.
	/// </summary>
	[Theory]
	[MemberData(nameof(KeepCases))]
	public void Normalize_BuiltInPattern_KeepsTheLookAlikeLine(string patternId, string deviceType, string kept)
	{
		// Arrange
		Assert.False(string.IsNullOrEmpty(patternId));
		string input = $"hostname r1\n{kept}\nend";

		// Act
		string normalized = HostNormalizer.Instance.Normalize(input, deviceType);

		// Assert
		Assert.Equal(input, normalized);
	}

	/// <summary>
	/// Verifies that a shared pattern is not scoped to a platform family: it drops its line for the device type of its row, for a device type of another platform, and for an unknown (null) device type.
	/// </summary>
	[Theory]
	[MemberData(nameof(DropCases))]
	public void Normalize_SharedPattern_AppliesToEveryDeviceType(string patternId, string deviceType, string dropped)
	{
		// Arrange
		Assert.False(string.IsNullOrEmpty(patternId));
		string input = $"hostname r1\n{dropped}\nend";

		// Act
		string ofTheRow = HostNormalizer.Instance.Normalize(input, deviceType);
		string otherPlatform = HostNormalizer.Instance.Normalize(input, "juniper_junos");
		string unknown = HostNormalizer.Instance.Normalize(input, null);

		// Assert
		Assert.Equal("hostname r1\nend", ofTheRow);
		Assert.Equal("hostname r1\nend", otherPlatform);
		Assert.Equal("hostname r1\nend", unknown);
	}

	#endregion

	#region Coverage

	/// <summary>
	/// Verifies that every built-in pattern has at least one row in the table, so a new pattern cannot ship untested.
	/// </summary>
	[Fact]
	public void BuiltInPatterns_EveryPatternHasATableRow()
	{
		// Arrange
		HashSet<string> covered = [.. _table.Select(static row => row.PatternId)];

		// Act
		string[] missing = [.. BuiltInConfigPatterns.All.Select(static pattern => pattern.Id).Where(id => !covered.Contains(id))];

		// Assert
		Assert.Empty(missing);
	}

	/// <summary>
	/// Verifies that pattern identifiers are unique and every pattern documents its evidence.
	/// </summary>
	[Fact]
	public void BuiltInPatterns_HaveUniqueIdsAndEvidence()
	{
		// Arrange
		IReadOnlyList<VolatileLinePattern> patterns = BuiltInConfigPatterns.All;

		// Act
		int distinct = patterns.Select(static pattern => pattern.Id).Distinct(StringComparer.Ordinal).Count();

		// Assert
		Assert.Equal(patterns.Count, distinct);
		Assert.All(patterns, static pattern => Assert.False(string.IsNullOrWhiteSpace(pattern.Evidence)));
	}

	/// <summary>
	/// Verifies that every built-in expression has a match timeout and is culture invariant.
	/// </summary>
	[Fact]
	public void BuiltInPatterns_AreCultureInvariantAndTimeBounded()
	{
		// Arrange
		IReadOnlyList<VolatileLinePattern> patterns = BuiltInConfigPatterns.All;

		// Act
		VolatileLinePattern[] unbounded = [.. patterns.Where(static pattern => pattern.Regex.MatchTimeout == Regex.InfiniteMatchTimeout || !pattern.Regex.Options.HasFlag(RegexOptions.CultureInvariant))];

		// Assert
		Assert.Empty(unbounded);
	}

	#endregion
}
