// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.ServiceNow.DTFx.Orchestrations;

/// <summary>
/// Source gates for the ticket-dedup orchestrations: the code an orchestration body runs must stay deterministic and must not
/// emit telemetry, because bodies are re-executed on every replay.
/// </summary>
/// <remarks>
/// The scan strips comments before matching, so the documentation may name the forbidden APIs. It covers every
/// <c>.cs</c> file under <c>src/servicenow/DTFx/Orchestrations</c>, which holds the bases, the default orchestration, and their helpers (including the
/// protected virtual methods a consumer overrides). The pure code of <c>Abstractions</c> runs in activities and is not scanned.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SourceHygieneTests
{
	private static readonly (string Name, Regex Pattern)[] _forbidden =
	[
		("system clock", Pattern(@"\bDateTime(Offset)?\s*\.\s*(Now|UtcNow|Today)\b")),
		("time provider or stopwatch", Pattern(@"\b(TimeProvider|Stopwatch)\b")),
		("new random identifier", Pattern(@"\bGuid\s*\.\s*NewGuid\b")),
		("thread-based delay", Pattern(@"\bTask\s*\.\s*Delay\b|\bThread\s*\.\s*Sleep\b")),
		("random numbers", Pattern(@"\bRandom\b|\bRandomNumberGenerator\b")),
		("environment access", Pattern(@"\bEnvironment\s*\.")),
		("file or directory I/O", Pattern(@"\b(File|Directory|Path)\s*\.|\bStreamReader\b|\bStreamWriter\b")),
		("network I/O", Pattern(@"\bHttpClient\b|\bSocket\b|\bTcpClient\b")),
		("thread-pool continuation", Pattern(@"RunContinuationsAsynchronously|\bTask\s*\.\s*Run\b|\bTask\s*\.\s*Factory\b|\bThreadPool\b")),
		("blocking wait", Pattern(@"\.\s*Wait\s*\(|\.\s*Result\b|\.\s*GetAwaiter\s*\(\s*\)\s*\.\s*GetResult")),
		("ConfigureAwait(false)", Pattern(@"ConfigureAwait\s*\(\s*false\s*\)")),
		("unbounded telemetry tags", Pattern(@"""execution\.id""|""instance\.id""")),
		("telemetry or logging in an orchestration", Pattern(@"\bILogger\b|\bMeter\b|\bIMeterFactory\b|\bCounter<|\bHistogram<|\bActivitySource\b|\bLoggerMessage\b")),
	];

	private static readonly Regex _mutableStaticField = Pattern(@"\b(?:public|private|internal|protected)\s+(?:new\s+)?static\s+(?!readonly\b)(?!class\b|async\b|partial\b|extern\b|unsafe\b|implicit\b|explicit\b|void\b)[^;(){}=]*(=(?!>)[^;]*)?;");

	private static readonly Regex _mutableStaticProperty = Pattern(@"\b(?:public|private|internal|protected)\s+(?:new\s+)?static\b[^;(){}=]*\{\s*get\s*;\s*(set|init)\s*;");

	private static Regex Pattern(string pattern) => new(pattern, RegexOptions.CultureInvariant | RegexOptions.Singleline, TimeSpan.FromSeconds(5));

	private static string FindRepositoryRoot()
	{
		for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, "dotnet-projects.slnx")))
			{
				return directory.FullName;
			}
		}

		throw new InvalidOperationException("The repository root (dotnet-projects.slnx) was not found above the test binaries.");
	}

	/// <summary>Removes the comments from C# source and leaves everything else, string and character literals included, as it is.</summary>
	/// <param name="source">The source text.</param>
	/// <returns>The source without its comments; a block comment leaves one space, and a <c>//</c> inside a literal is not a comment.</returns>
	private static string StripComments(string source)
	{
		StringBuilder code = new(source.Length);
		_ = CopyCode(source, 0, code, isHole: false);
		return code.ToString();
	}

	// Copies code from the index, without its comments, and returns the index after it. The code of an interpolation hole ends after the brace that closes the hole.
	private static int CopyCode(string source, int index, StringBuilder code, bool isHole)
	{
		int depth = 0;
		while (index < source.Length)
		{
			char current = source[index];
			char next = index + 1 < source.Length ? source[index + 1] : '\0';
			if (current == '/' && next == '/')
			{
				int end = source.AsSpan(index).IndexOfAny('\r', '\n');
				index = end < 0 ? source.Length : index + end;
			}
			else if (current == '/' && next == '*')
			{
				int end = source.IndexOf("*/", index + 2, StringComparison.Ordinal);
				index = end < 0 ? source.Length : end + 2;
				_ = code.Append(' ');
			}
			else if (current is '"' or '@' or '$')
			{
				index = CopyString(source, index, code);
			}
			else if (current == '\'')
			{
				index = CopyCharacter(source, index, code);
			}
			else if (isHole && depth == 0 && current == '}')
			{
				_ = code.Append(current);
				return index + 1;
			}
			else if (isHole && depth == 0 && current == ':' && next != ':')
			{
				// The format of a hole is text up to the closing brace, not code.
				int end = source.IndexOf('}', index);
				end = end < 0 ? source.Length : end + 1;
				_ = code.Append(source, index, end - index);
				return end;
			}
			else
			{
				depth += current is '(' or '[' or '{' ? 1 : current is ')' or ']' or '}' ? -1 : 0;
				int length = current == ':' && next == ':' ? 2 : 1;
				_ = code.Append(source, index, length);
				index += length;
			}
		}

		return index;
	}

	// Copies the string literal that starts at the index, with its '$' and '@' prefix, and returns the index after it. A prefix that no quote follows (as in '@class') is copied alone.
	private static int CopyString(string source, int start, StringBuilder code)
	{
		int open = start;
		while (open < source.Length && source[open] is '$' or '@')
		{
			open++;
		}

		int quotes = 0;
		while (open + quotes < source.Length && source[open + quotes] == '"')
		{
			quotes++;
		}

		if (quotes == 0)
		{
			_ = code.Append(source, start, open - start);
			return open;
		}

		ReadOnlySpan<char> prefix = source.AsSpan(start, open - start);
		bool verbatim = prefix.Contains('@');
		if (!verbatim && quotes >= 3)
		{
			// A raw string ends at a run of as many quotes as it started with.
			int close = source.IndexOf(new string('"', quotes), open + quotes, StringComparison.Ordinal);
			int end = close < 0 ? source.Length : close + quotes;
			_ = code.Append(source, start, end - start);
			return end;
		}

		bool interpolated = prefix.Contains('$');
		int index = open + 1;
		_ = code.Append(source, start, index - start);
		while (index < source.Length)
		{
			char current = source[index];
			char next = index + 1 < source.Length ? source[index + 1] : '\0';
			if ((!verbatim && current == '\\') || (verbatim && current == '"' && next == '"') || (interpolated && current == '{' && next == '{'))
			{
				_ = code.Append(current).Append(next);
				index += 2;
				continue;
			}

			_ = code.Append(current);
			index++;
			if (current == '"')
			{
				return index;
			}

			if (interpolated && current == '{')
			{
				index = CopyCode(source, index, code, isHole: true);
			}
		}

		return index;
	}

	// Copies the character literal that starts at the index and returns the index after it.
	private static int CopyCharacter(string source, int start, StringBuilder code)
	{
		int index = start + 1;
		while (index < source.Length && source[index] != '\'')
		{
			index += source[index] == '\\' ? 2 : 1;
		}

		int end = Math.Min(index + 1, source.Length);
		_ = code.Append(source, start, end - start);
		return end;
	}

	private static IEnumerable<(string Path, string Code)> Sources()
	{
		string root = Path.Combine(FindRepositoryRoot(), "src", "servicenow", "DTFx", "Orchestrations");
		return Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
			.Where(static path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
			.Select(static path => (path, StripComments(File.ReadAllText(path))));
	}

	#region Forbidden APIs

	/// <summary>
	/// Verifies that no source file uses an API that is non-deterministic, blocks, does I/O, or emits telemetry.
	/// </summary>
	[Fact]
	public void Sources_UseNoForbiddenApis()
	{
		// Arrange
		List<string> violations = [];

		// Act
		foreach ((string path, string code) in Sources())
		{
			foreach ((string name, Regex pattern) in _forbidden)
			{
				if (pattern.IsMatch(code))
				{
					violations.Add($"{Path.GetFileName(path)}: {name}");
				}
			}
		}

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that no source file declares mutable static state, which would survive between body executions.
	/// </summary>
	[Fact]
	public void Sources_DeclareNoMutableStaticState()
	{
		// Arrange
		List<string> violations = [];

		// Act
		foreach ((string path, string code) in Sources())
		{
			if (_mutableStaticField.IsMatch(code) || _mutableStaticProperty.IsMatch(code))
			{
				violations.Add(Path.GetFileName(path));
			}
		}

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that the gate itself is alive: it finds the orchestration sources, and each forbidden pattern matches a sample it is meant to catch, so an empty result cannot come from a broken scan.
	/// </summary>
	[Fact]
	public void Gate_FindsTheSourcesAndItsPatternsMatchTheirTargets()
	{
		// Arrange
		string[] files = [.. Sources().Select(static source => Path.GetFileName(source.Path))];
		Dictionary<string, string> samples = new()
		{
			["system clock"] = "var x = DateTime.UtcNow;",
			["time provider or stopwatch"] = "Stopwatch.GetTimestamp();",
			["new random identifier"] = "Guid.NewGuid()",
			["thread-based delay"] = "await Task.Delay(1);",
			["random numbers"] = "new Random()",
			["environment access"] = "Environment.GetEnvironmentVariable(\"a\")",
			["file or directory I/O"] = "File.ReadAllText(p)",
			["network I/O"] = "new HttpClient()",
			["thread-pool continuation"] = "new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously)",
			["blocking wait"] = "task.Result",
			["ConfigureAwait(false)"] = "await x.ConfigureAwait(false);",
			["unbounded telemetry tags"] = "new(\"instance.id\", id)",
			["telemetry or logging in an orchestration"] = "IMeterFactory? meterFactory",
		};

		// Act and Assert
		Assert.Contains("TicketDedupOrchestrationBase.cs", files);
		Assert.Contains("TicketDedupOrchestration.cs", files);
		Assert.Contains("TicketDedupOrchestrationSupport.cs", files);
		Assert.Equal(_forbidden.Select(static forbidden => forbidden.Name).Order(StringComparer.Ordinal), samples.Keys.Order(StringComparer.Ordinal));
		foreach ((string name, Regex pattern) in _forbidden)
		{
			Assert.True(pattern.IsMatch(samples[name]), $"The '{name}' pattern does not match its sample.");
		}

		Assert.Matches(_mutableStaticField, "private static int _counter;");
		Assert.Matches(_mutableStaticField, "internal static List<string> _seen = [];");
		Assert.DoesNotMatch(_mutableStaticField, "private static readonly int _counter = 1;");
		Assert.DoesNotMatch(_mutableStaticField, "internal static bool IsValid(int x) => x > 0;");
		Assert.DoesNotMatch(_mutableStaticField, "public static bool IsEmpty => true;");
		Assert.DoesNotMatch(_mutableStaticField, "var all = items.All(static item => item.Ok);");
		Assert.Matches(_mutableStaticProperty, "public static int Counter { get; set; }");
		Assert.DoesNotMatch(_mutableStaticProperty, "public static int Counter { get; }");
	}

	/// <summary>
	/// Verifies that a <c>//</c> inside a literal does not start a comment, so a forbidden API after it on the same line is still found, and that the literal itself is kept.
	/// </summary>
	/// <param name="line">A source line with a literal that holds <c>//</c> and a forbidden API after it.</param>
	[Theory]
	[InlineData("""string url = "http://x"; var now = DateTime.UtcNow;""")]
	[InlineData("""string url = @"c:\""//x"; var now = DateTime.UtcNow;""")]
	[InlineData("""string url = $"http://{host}/{{//}}"; var now = DateTime.UtcNow;""")]
	[InlineData("""string url = $"{(secure ? "https://x" : "http://x")}"; var now = DateTime.UtcNow;""")]
	[InlineData("""string url = $@"{host}""//{port:0//0}"; var now = DateTime.UtcNow;""")]
	[InlineData("""string url = @$"//{items["}//"]}"; var now = DateTime.UtcNow;""")]
	[InlineData("""char quote = '"'; string url = "//"; var now = DateTime.UtcNow;""")]
	[InlineData("""char quote = '\''; string url = "\"//"; var now = DateTime.UtcNow;""")]
	[InlineData(""""
		string url = """http://x " //"""; var now = DateTime.UtcNow;
		"""")]
	public void StripComments_WithTwoSlashesInALiteral_KeepsTheLine(string line)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);

		// Act
		string code = StripComments(line);

		// Assert
		Assert.Equal(line, code);
		Assert.Matches(_forbidden[0].Pattern, code);
	}

	/// <summary>
	/// Verifies that line comments and block comments are removed, in code and in the expression of an interpolated string.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <param name="expected">The source without its comments.</param>
	[Theory]
	[InlineData("a(); // DateTime.Now\r\nb();", "a(); \r\nb();")]
	[InlineData("a();/* DateTime.Now\n // */b();", "a(); b();")]
	[InlineData("""x = "/*"; // */""", """x = "/*"; """)]
	[InlineData("""x = $"{y /* } // */}"; // z""", """x = $"{y  }"; """)]
	public void StripComments_WithAComment_RemovesIt(string source, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(source);

		// Act
		string code = StripComments(source);

		// Assert
		Assert.Equal(expected, code);
	}

	#endregion
}
