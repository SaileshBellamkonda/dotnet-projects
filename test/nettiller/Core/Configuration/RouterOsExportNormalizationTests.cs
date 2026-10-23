// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of the volatile-line rules of RouterOS against the exports captured from a RouterOS 7.23.8 router: the date header is dropped, the system id line that follows it is kept, and two exports
/// of one router that differ only in the time compare equal.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class RouterOsExportNormalizationTests
{
	private const string DEVICE_TYPE = "mikrotik_routeros";

	private const string SYSTEM_ID_LINE = "# system id = XXXXXXXXXXX";

	/// <summary>Gets every captured export of the router, in each form the export command was run in.</summary>
	/// <value>The raw replies, including the echo of the command and the prompt after the export.</value>
	public static TheoryData<string> Exports => new()
	{
		MikroTikCaptures.Export,
		MikroTikCaptures.ExportTerse,
		MikroTikCaptures.ExportShowSensitive,
		MikroTikCaptures.ExportHideSensitive,
		MikroTikCaptures.ExportCompact,
		MikroTikCaptures.SizedExport,
	};

	/// <summary>
	/// Verifies that the date header of a captured export is dropped and the system id line below it is kept.
	/// </summary>
	/// <param name="capture">A captured reply to the export command.</param>
	[Theory]
	[MemberData(nameof(Exports))]
	public void Normalize_ACapturedExport_DropsTheDateHeaderAndKeepsTheSystemIdLine(string capture)
	{
		// Arrange
		Assert.Matches(HeaderLine(), capture);

		// Act
		string normalized = HostNormalizer.Instance.Normalize(capture, DEVICE_TYPE);

		// Assert
		Assert.DoesNotMatch(HeaderLine(), normalized);
		Assert.Contains(SYSTEM_ID_LINE, normalized, StringComparison.Ordinal);
		Assert.Contains("/interface ethernet", normalized, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that two exports of one router taken at different times compare equal once normalized, and differ before.
	/// </summary>
	/// <param name="capture">A captured reply to the export command.</param>
	[Theory]
	[MemberData(nameof(Exports))]
	public void Normalize_TwoExportsThatDifferOnlyInTheTime_AreEqual(string capture)
	{
		// Arrange
		string later = HeaderDate().Replace(capture, "2027-02-03 04:05:06");
		Assert.NotEqual(capture, later);

		// Act
		string first = HostNormalizer.Instance.Normalize(capture, DEVICE_TYPE);
		string second = HostNormalizer.Instance.Normalize(later, DEVICE_TYPE);

		// Assert
		Assert.Equal(first, second);
	}

	/// <summary>
	/// Verifies that the change of a configured value shows after normalization, so the rules hide the time and nothing else.
	/// </summary>
	[Fact]
	public void Normalize_AnExportWithAChangedLine_StaysDifferent()
	{
		// Arrange
		string changed = MikroTikCaptures.Export.Replace("name=client1", "name=client2", StringComparison.Ordinal);
		Assert.NotEqual(MikroTikCaptures.Export, changed);

		// Act
		string original = HostNormalizer.Instance.Normalize(MikroTikCaptures.Export, DEVICE_TYPE);
		string edited = HostNormalizer.Instance.Normalize(changed, DEVICE_TYPE);

		// Assert
		Assert.NotEqual(original, edited);
	}

	[GeneratedRegex(@"^\r*# \d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} by RouterOS 7\.\d+\.\d+[ \t]*\r?$", RegexOptions.Multiline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
	private static partial Regex HeaderLine();

	[GeneratedRegex(@"\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}(?= by RouterOS)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
	private static partial Regex HeaderDate();
}
