// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Suggestion;

/// <summary>
/// Scans the source of the suggester for what a pure function must not use: files, directories, streams, the network, processes, the environment, the clock, randomness, threads and mutable static state.
/// </summary>
/// <remarks>
/// <para>
/// The scan reads the files of the suggester only (the other files of the package read directories and files on purpose) and ignores comments. It finds them by name pattern, so that a file added later is scanned too,
/// and the files that exist today are named as a minimum, so that a renamed file cannot make it pass on nothing.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class TemplateSuggesterSourceScanTests
{
	private const string SOLUTION_FILE = "dotnet-projects.slnx";

	private static readonly string[] _minimumSuggesterFiles =
	[
		"SuggestionKeyValue.cs",
		"SuggestionLine.cs",
		"SuggestionLines.cs",
		"SuggestionNames.cs",
		"SuggestionPatterns.cs",
		"SuggestionPlan.cs",
		"SuggestionTable.cs",
		"SuggestionTypes.cs",
		"SuggestionWriter.cs",
		"TemplateSuggester.cs",
		"TemplateSuggestion.cs",
		"TemplateSuggestionOptions.cs",
	];

	/// <summary>No file of the suggester names a type or namespace that reads a file, a directory, a stream or the network, starts a process, reads the environment, the clock or a random number, or uses a thread.</summary>
	[Fact]
	public void SuggesterSources_NameNoInputOutputClockRandomnessOrThread()
	{
		// Arrange
		List<string> findings = [];

		// Act
		foreach ((string name, string code) in ReadSuggesterCode())
		{
			foreach (Match match in ForbiddenNames().Matches(code))
			{
				findings.Add($"{name}: {match.Value}");
			}

			foreach (Match match in ForbiddenNamespaces().Matches(code))
			{
				findings.Add($"{name}: {match.Value}");
			}
		}

		// Assert
		Assert.Empty(findings);
	}

	/// <summary>No file of the suggester declares a static field or property that can be changed.</summary>
	[Fact]
	public void SuggesterSources_DeclareNoMutableStaticState()
	{
		// Arrange
		List<string> findings = [];

		// Act
		foreach ((string name, string code) in ReadSuggesterCode())
		{
			foreach (Match match in MutableStatic().Matches(code))
			{
				findings.Add($"{name}: {match.Value.Trim()}");
			}
		}

		// Assert
		Assert.Empty(findings);
	}

	/// <summary>The scan sees every file that the suggester has had, so that it cannot pass on an empty set, and sees a file that is added later by its name.</summary>
	[Fact]
	public void SuggesterSources_AreAllFound()
	{
		// Arrange
		// Act
		List<(string Name, string Code)> files = [.. ReadSuggesterCode()];

		// Assert
		Assert.True(files.Count >= _minimumSuggesterFiles.Length, $"Found {files.Count} suggester files, expected at least {_minimumSuggesterFiles.Length}.");
		Assert.All(_minimumSuggesterFiles, name => Assert.Contains(files, file => file.Name == name));
		Assert.All(files, static file => Assert.Contains("namespace GoldBull.NetTiller.Templates.TextExtract;", file.Code, StringComparison.Ordinal));
	}

	/// <summary>Control: the patterns find the constructs that they are meant to find.</summary>
	/// <param name="code">A line of code.</param>
	/// <param name="forbiddenName">Whether the line names a forbidden type.</param>
	/// <param name="mutableStatic">Whether the line declares mutable static state.</param>
	[Theory]
	[InlineData("string text = File.ReadAllText(path);", true, false)]
	[InlineData("using System.IO;", false, false)]
	[InlineData("DateTime now = DateTime.UtcNow;", true, false)]
	[InlineData("private static int _counter = 0;", false, true)]
	[InlineData("internal static List<string> Cache { get; } = [];", false, true)]
	[InlineData("private static readonly string[] _names = [];", false, false)]
	[InlineData("internal static string Normalize(string text, int length = 0)", false, false)]
	[InlineData("FieldType type = FieldType.Int;", false, false)]
	public void Patterns_FindTheConstructsTheyAreMeantTo(string code, bool forbiddenName, bool mutableStatic)
	{
		// Arrange
		// Act
		bool names = ForbiddenNames().IsMatch(code);
		bool statics = MutableStatic().IsMatch(code);

		// Assert
		Assert.Equal(forbiddenName, names);
		Assert.Equal(mutableStatic, statics);
	}

	/// <summary>Control: the namespace pattern finds the namespaces of input and output, of the network and of processes.</summary>
	/// <param name="code">A line of code.</param>
	[Theory]
	[InlineData("using System.IO;")]
	[InlineData("using System.Net.Http;")]
	[InlineData("using System.Diagnostics;")]
	[InlineData("using System.Threading;")]
	public void NamespacePattern_FindsInputOutputNetworkProcessAndThreadNamespaces(string code)
	{
		// Arrange
		// Act
		bool found = ForbiddenNamespaces().IsMatch(code);

		// Assert
		Assert.True(found);
	}

	[GeneratedRegex(@"\b(File|FileInfo|Directory|DirectoryInfo|Path|FileStream|Stream|StreamReader|StreamWriter|TextReader|TextWriter|StringReader|StringWriter|HttpClient|WebClient|Socket|TcpClient|UdpClient|Dns|Process|Environment|AppContext|Console|DateTime|DateTimeOffset|TimeProvider|Stopwatch|Random|RandomNumberGenerator|Guid|Thread|ThreadPool|Task|Interlocked|Timer)\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex ForbiddenNames();

	[GeneratedRegex(@"\bSystem\.(IO|Net|Diagnostics|Threading|Security)\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex ForbiddenNamespaces();

	[GeneratedRegex(@"\bstatic\s+(?!readonly\b|class\b|partial\b|extern\b)[\w<>\[\],.?\s]+?\s+\w+\s*(?:=(?!>)|;|\{\s*get)", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex MutableStatic();

	private static IEnumerable<(string Name, string Code)> ReadSuggesterCode()
	{
		string directory = Path.Combine(FindRepositoryRoot(), "src", "nettiller", "Templates", "TextExtract");
		IEnumerable<string> paths = Directory.EnumerateFiles(directory, "Suggestion*.cs").Concat(Directory.EnumerateFiles(directory, "TemplateSuggest*.cs")).Order(StringComparer.Ordinal);
		foreach (string path in paths)
		{
			yield return (Path.GetFileName(path), StripComments(File.ReadAllText(path)));
		}
	}

	private static string StripComments(string text)
	{
		StringBuilder code = new();
		foreach (string line in text.Split('\n'))
		{
			int comment = line.IndexOf("//", StringComparison.Ordinal);
			code.Append(comment < 0 ? line : line[..comment]).Append('\n');
		}

		return code.ToString();
	}

	private static string FindRepositoryRoot()
	{
		for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, SOLUTION_FILE)))
			{
				return directory.FullName;
			}
		}

		throw new InvalidOperationException("The solution file '" + SOLUTION_FILE + "' was not found above the test binaries.");
	}
}
