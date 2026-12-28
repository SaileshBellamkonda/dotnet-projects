// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Compares the C# samples of the NETCONF chapter of the guide (<c>docs/guide/nettiller/22a-netconf.md</c> and <c>22b-netconf-governance-and-operations.md</c>) with the regions of <see cref="NetConfGuideSamplesTests"/> that run them.
/// </summary>
/// <remarks>
/// A region is the text between a <c>// sample:&lt;name&gt;</c> line and the matching <c>// end:&lt;name&gt;</c> line of the test file, with one level of indentation removed and each further tab written as four spaces. A block is the
/// <c>csharp</c> fence that follows the line <c>&lt;!-- sample:&lt;name&gt; --&gt;</c> of the chapter. Both files are read from the repository root, the first directory above the binaries that holds the solution file.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NetConfGuideChapterTests
{
	private const string SOLUTION_FILE_NAME = "dotnet-projects.slnx";

	private static readonly string _root = FindRepositoryRoot();

	private static readonly string _chapter = Read("docs", "guide", "nettiller", "22a-netconf.md") + Read("docs", "guide", "nettiller", "22b-netconf-governance-and-operations.md");

	private static readonly string _samples = Read("test", "nettiller", "Protocol", "NetConf", "NetConfGuideSamplesTests.cs");

	[GeneratedRegex(@"^\t// sample:(?<name>[\w-]+)\n(?<body>.*?)^\t// end:\k<name>$", RegexOptions.Multiline | RegexOptions.Singleline)]
	private static partial Regex Region { get; }

	[GeneratedRegex(@"^\t// sample:", RegexOptions.Multiline)]
	private static partial Regex RegionStart { get; }

	[GeneratedRegex(@"^<!-- sample:(?<name>[\w-]+) -->\n```csharp\n(?<body>.*?)\n```$", RegexOptions.Multiline | RegexOptions.Singleline)]
	private static partial Regex Block { get; }

	[GeneratedRegex(@"^```csharp$", RegexOptions.Multiline)]
	private static partial Regex Fence { get; }

	[Fact]
	public void EveryCSharpBlockAndEveryRegion_HasItsCounterpart()
	{
		Dictionary<string, string> regions = Regions();
		Dictionary<string, string> blocks = Blocks();

		// A start line without its end line, or a fence without its marker line, would otherwise drop out of the comparison unseen.
		Assert.Equal(RegionStart.Count(_samples), regions.Count);
		Assert.Equal(Fence.Count(_chapter), blocks.Count);
		Assert.Empty(regions.Keys.Except(blocks.Keys, StringComparer.Ordinal));
		Assert.Empty(blocks.Keys.Except(regions.Keys, StringComparer.Ordinal));
		Assert.NotEmpty(regions);
	}

	[Fact]
	public void EveryCSharpBlock_IsTheTextOfItsRegion()
	{
		Dictionary<string, string> blocks = Blocks();
		List<string> differences = [];

		foreach ((string name, string region) in Regions())
		{
			if (blocks.TryGetValue(name, out string? block) && !string.Equals(region, block, StringComparison.Ordinal))
			{
				differences.Add(Describe(name, region.Split('\n'), block.Split('\n')));
			}
		}

		Assert.Empty(differences);
	}

	// The first line that differs, so that a failure says which sample and where.
	private static string Describe(string name, string[] region, string[] block)
	{
		int line = 0;

		while (line < region.Length && line < block.Length && string.Equals(region[line], block[line], StringComparison.Ordinal))
		{
			line++;
		}

		return $"sample '{name}', line {line + 1}: test '{(line < region.Length ? region[line] : "<end>")}', chapter '{(line < block.Length ? block[line] : "<end>")}'";
	}

	private static Dictionary<string, string> Regions() => Region.Matches(_samples).ToDictionary(
		static match => match.Groups["name"].Value,
		static match => string.Join('\n', match.Groups["body"].Value.Split('\n').Select(static line => line.StartsWith('\t') ? line[1..] : line)).TrimEnd('\n').Replace("\t", "    ", StringComparison.Ordinal),
		StringComparer.Ordinal);

	private static Dictionary<string, string> Blocks() => Block.Matches(_chapter).ToDictionary(
		static match => match.Groups["name"].Value, static match => match.Groups["body"].Value, StringComparer.Ordinal);

	private static string Read(params string[] path) => File.ReadAllText(Path.Combine([_root, .. path])).ReplaceLineEndings("\n");

	private static string FindRepositoryRoot()
	{
		for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, SOLUTION_FILE_NAME)))
			{
				return directory.FullName;
			}
		}

		throw new InvalidOperationException($"Could not locate '{SOLUTION_FILE_NAME}' in any ancestor of '{AppContext.BaseDirectory}'.");
	}
}
