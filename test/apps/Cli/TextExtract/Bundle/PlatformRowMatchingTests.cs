// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;
using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.Bundle;

/// <summary>
/// Tests of the rule that keeps a catalog entry (section 4 of docs/dev/textextract/converter-spec.md): the platform pattern of the entry, anchored at both ends
/// and case-sensitive like the catalog's own lookup, has to match the whole of at least one listed platform name. The sample collection
/// has entries whose patterns are an alternation, a prefix of a listed name, a name in another case and a pattern that matches inside
/// longer names.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class PlatformRowMatchingTests
{
	private const string CATALOG_FILE = "index.textextract-catalog";

	/// <summary>
	/// Gets the platform lists (names separated by a space) with the commands of the entries that stay, in catalog order. Each command is the
	/// command of one entry of the sample collection.
	/// </summary>
	public static TheoryData<string, string> KeptCommands => new()
	{
		{ "cisco_ios", "show a|show b" },
		{ "cisco_asa", "show asa" },
		{ "cisco_ftd", "show asa|show ftd" },
		{ "cisco_asa cisco_ftd", "show asa|show ftd" },
		{ "cisco_ftd cisco_asa", "show asa|show ftd" },
		{ "hp_procurve", "show hp" },
		{ "aruba_procurve", "show hp" },
		{ "cisco", "show pre" },
		{ "vyatta_vyos", "show vyos" },
		{ "vyos", "show vyos" },
		{ "brocade_vyos_ssh", "show vyos" },
		{ "linux", "show linux|show set|show shared" },
		{ "zz_other", "show shared other|show a other|show only" },
		{ "zz_other cisco_ios", "show a|show b|show shared other|show a other|show only" },
	};

	/// <summary>Gets the platform names that no entry of the sample collection matches as a whole.</summary>
	public static TheoryData<string> NamesThatMatchNoEntry => new()
	{
		"cisco_ios_xe",
		"cisco_as",
		"cisco_asaa",
		"cisco_a",
		"ios",
		"inux",
		"linuxx",
		"hp",
		"procurve",
		"hp_aruba_procurve",
		"junos",
		"juniper_junos_ssh",
		"zz",
		"zz_other_2",
	};

	/// <summary>
	/// A listed name keeps exactly the entries whose platform pattern matches all of it, as a regular expression: alternation and a pattern
	/// such as <c>.*vyos.*</c> match, a pattern that is the prefix of the name does not, an entry whose pattern differs in case does not, and
	/// an entry is kept once however many names match it.
	/// </summary>
	/// <param name="platforms">The listed names, separated by a space.</param>
	/// <param name="expectedCommands">The commands of the entries that stay, separated by <c>|</c>.</param>
	[Theory]
	[MemberData(nameof(KeptCommands))]
	public void Run_ListedNames_KeepTheEntriesWhoseWholePatternMatchesAName(string platforms, string expectedCommands)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(platforms);
		ArgumentNullException.ThrowIfNull(expectedCommands);
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		string[] names = platforms.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		string file = PlatformSamples.WritePlatforms(workspace, names);

		// Act
		ProbeResult result = workspace.Run("--platforms", file);

		// Assert
		result.AssertExitCode(0);
		string[] commands = [.. Texts.SplitLines(workspace.SnapshotOutput().TextOf(CATALOG_FILE)).Select(static line => EntryLine().Match(line)).Where(static match => match.Success).Select(static match => match.Groups["command"].Value)];
		Assert.Equal(expectedCommands.Split('|'), commands);
	}

	/// <summary>
	/// A name that only part of a pattern matches, or that is only part of what a pattern matches, matches nothing: the platform pattern is
	/// anchored at both ends, so the run ends with the report of a name without an entry and nothing is written.
	/// </summary>
	/// <param name="name">The listed name.</param>
	[Theory]
	[MemberData(nameof(NamesThatMatchNoEntry))]
	public void Run_ListedNameThatNoPatternMatchesAsAWhole_ExitsOneAndWritesNothing(string name)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		workspace.AddPreviousBundle();
		TreeSnapshot before = workspace.SnapshotOutput();
		string file = PlatformSamples.WritePlatforms(workspace, "linux", name);

		// Act
		ProbeResult result = workspace.Run("--platforms", file);

		// Assert
		result.AssertExitCode(1);
		Assert.Contains(
			PlatformSamples.FILE_NAME + ": line 2: no index entry matches the platform '" + name + "'",
			result.ReportLines.Single(static line => line.StartsWith(PlatformSamples.FILE_NAME, StringComparison.Ordinal)),
			StringComparison.Ordinal);
		before.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	[GeneratedRegex(@"^entry `.*` `(?<command>.*)` uses .+$")]
	private static partial Regex EntryLine();
}
