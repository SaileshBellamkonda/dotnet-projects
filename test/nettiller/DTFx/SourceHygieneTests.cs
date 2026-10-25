// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Source gates for the orchestration project: the code an orchestration body runs must stay deterministic and must not
/// emit telemetry, because bodies are re-executed on every replay.
/// </summary>
/// <remarks>
/// The scan strips comments before matching, so the documentation may name the forbidden APIs. It covers every
/// <c>.cs</c> file under a <c>DTFx</c> folder of <c>src/nettiller</c>, the built-in one and the one of each pack (the orchestrations, the planners, and the contracts), except the <c>Activities</c> project that sits in
/// each of them, whose code runs once per activity execution and is free to use the clock, the logger and the network. The rule that names are spelled only in the constants reads the built-in folder alone. Beyond the forbidden APIs it checks the
/// rules that keep a replay on the same path: every await of an orchestration is <c>ConfigureAwait(true)</c>, every timer fires at a time computed from the orchestration clock, and every regular
/// expression is linear-time with an explicit infinite match timeout (a finite timeout is a wall-clock decision).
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

	// An await (the declaration forms that await a disposal or an enumeration are judged too: they must name ConfigureAwait(true) like any other).
	private static readonly Regex _await = Pattern(@"\bawait\b");

	// A timer: its first argument is the time to fire at.
	private static readonly Regex _createTimer = Pattern(@"\bCreateTimer\s*\(");

	private static readonly Regex _timerFromTheOrchestrationClock = Pattern(@"\bCreateTimer\s*\(\s*[^,;]*\bCurrentUtcDateTime\b[^,;]*,");

	// Where a regular expression is built or run, and a run of its options.
	private static readonly Regex _regexUse = Pattern(@"\bnew\s+Regex\s*\(|\bRegex\s*\.\s*(?:IsMatch|Match|Matches|Replace|Split|EnumerateMatches|Count)\s*\(|\bRegex\??\s+\w+\s*=\s*new\s*\(");

	private static readonly Regex _regexOptions = Pattern(@"RegexOptions\s*\.\s*\w+(?:\s*\|\s*RegexOptions\s*\.\s*\w+)*");

	private static Regex Pattern(string pattern) => new(pattern, RegexOptions.CultureInvariant | RegexOptions.Singleline, TimeSpan.FromSeconds(5));

	// The sources that the gates judge: every file of a DTFx folder of src/nettiller (see IsJudged), the built-in one and the ones of the packs.
	private static IEnumerable<(string Path, string Code)> Sources()
	{
		string root = Path.Combine(SourceTree.RepositoryRoot, "src", "nettiller");
		return SourceTree.ProductFiles(root)
			.Where(path => IsJudged(Path.GetRelativePath(root, path).Replace('\\', '/')))
			.Select(static path => (path, CodeText.StripComments(File.ReadAllText(path))));
	}

	// The judged sources of the built-in layers alone: the names rule reads the constants of the built-in layers, which a pack replaces with its own.
	private static IEnumerable<(string Path, string Code)> BuiltInSources()
	{
		string builtIn = Path.Combine(SourceTree.RepositoryRoot, "src", "nettiller", "DTFx") + Path.DirectorySeparatorChar;
		return Sources().Where(source => source.Path.StartsWith(builtIn, StringComparison.Ordinal));
	}

	private static IEnumerable<string> ForbiddenApiViolations(IEnumerable<(string Path, string Code)> sources)
	{
		foreach ((string path, string code) in sources)
		{
			foreach ((string name, Regex pattern) in _forbidden)
			{
				if (pattern.IsMatch(code))
				{
					yield return $"{Path.GetFileName(path)}: {name}";
				}
			}
		}
	}

	// Whether a source is judged by the gates, by its path below src/nettiller: it lies below a DTFx folder, the built-in one or the one of a pack at any depth, and not below the Activities folder that sits directly in it.
	private static bool IsJudged(string relativePath)
	{
		string[] segments = relativePath.Split('/');
		int engine = Array.IndexOf(segments, "DTFx", 0, segments.Length - 1);

		return engine >= 0 && !(segments.Length > engine + 2 && string.Equals(segments[engine + 1], "Activities", StringComparison.Ordinal));
	}

	// The text of each await expression: from the await to the first ConfigureAwait call that is not nested in brackets, else to the end of the statement, or to the bracket that closes the expression it sits
	// in (a lambda body, an argument). A conditional that continues after the awaited call is not part of it.
	private static IEnumerable<string> AwaitExpressions(string code)
	{
		const string CONFIGURE = ".ConfigureAwait(";
		foreach (Match match in _await.Matches(code))
		{
			int depth = 0;
			int end = match.Index + match.Length;
			for (; end < code.Length; end++)
			{
				char c = code[end];
				if (depth == 0 && string.CompareOrdinal(code, end, CONFIGURE, 0, CONFIGURE.Length) == 0)
				{
					int close = code.IndexOf(')', end);
					end = close < 0 ? code.Length : close + 1;
					break;
				}

				if (c is '(' or '{' or '[')
				{
					depth++;
				}
				else if (c is ')' or '}' or ']')
				{
					if (depth == 0)
					{
						break;
					}

					depth--;
				}
				else if (depth == 0 && c is ';' or ',')
				{
					break;
				}
			}

			yield return code[match.Index..end].TrimEnd();
		}
	}

	private static IEnumerable<string> AwaitsWithoutConfigureAwaitTrue(string code)
		=> AwaitExpressions(code).Where(static expression => !expression.EndsWith(".ConfigureAwait(true)", StringComparison.Ordinal));

	private static IEnumerable<string> RegexProblems(string code)
	{
		foreach (string statement in code.Split(';').Where(static statement => _regexUse.IsMatch(statement)))
		{
			if (!statement.Contains("Regex.InfiniteMatchTimeout", StringComparison.Ordinal))
			{
				yield return "a regular expression without an explicit infinite match timeout";
			}
		}

		foreach (Match options in _regexOptions.Matches(code))
		{
			if (!options.Value.Contains("NonBacktracking", StringComparison.Ordinal))
			{
				yield return "regular expression options without NonBacktracking";
			}
		}

		if (code.Contains("GeneratedRegex", StringComparison.Ordinal))
		{
			yield return "a generated regular expression (it backtracks and takes a finite timeout)";
		}
	}

	#region Forbidden APIs

	/// <summary>
	/// Verifies that no source file uses an API that is non-deterministic, blocks, does I/O, or emits telemetry.
	/// </summary>
	[Fact]
	public void Sources_UseNoForbiddenApis()
	{
		// Arrange

		// Act
		List<string> violations = [.. ForbiddenApiViolations(Sources())];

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

		// Assert
		Assert.Contains("ConfigPushOrchestration.cs", files);
		Assert.Contains("BackoffSchedule.cs", files);
		Assert.Contains("NetTillerFailure.cs", files);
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

	#endregion

	#region Scope

	/// <summary>
	/// Verifies which files the gates judge: every source below a <c>DTFx</c> folder of <c>src/nettiller</c>, the built-in one and the one of each pack at any depth, except the files below the <c>Activities</c> folder of that engine folder (the activity layer of the built-in
	/// layers and of each pack runs once per activity execution and may use the clock, the logger and the network). A folder that only starts like the engine or like the layer, a folder that spells either in another case, another engine's folder and a
	/// source outside any engine folder are not judged.
	/// </summary>
	/// <param name="relativePath">The path below <c>src/nettiller</c>, with forward slashes.</param>
	/// <param name="judged">Whether the gates judge the file.</param>
	[Theory]
	[InlineData("DTFx/Orchestrations/SampleOrchestration.cs", true)]
	[InlineData("DTFx/Abstractions/Contracts.cs", true)]
	[InlineData("DTFx/NetTillerDTFxConstants.cs", true)]
	[InlineData("DTFx/Activities/Registration.cs", false)]
	[InlineData("DTFx/Activities/Internal/Deep/X.cs", false)]
	[InlineData("DTFx/ActivitiesLike/X.cs", true)]
	[InlineData("DTFx/activities/X.cs", true)]
	[InlineData("DTFx/Activities", true)]
	[InlineData("Governance/DTFx/Orchestrations/PushOrchestration.cs", true)]
	[InlineData("Governance/DTFx/Abstractions/Dto.cs", true)]
	[InlineData("Governance/DTFx/Activities/PushActivities.cs", false)]
	[InlineData("Management/State/DTFx/X.cs", true)]
	[InlineData("Management/State/DTFx/Activities/Internal/Deep.cs", false)]
	[InlineData("Management/State/DTFx/Sub/Activities/X.cs", true)]
	[InlineData("Protocol/NetConf/DTFx/Body.cs", true)]
	[InlineData("Governance/Workflow/Steps/X.cs", false)]
	[InlineData("Governance/X.cs", false)]
	[InlineData("Governance/DTFxs/X.cs", false)]
	[InlineData("Governance/DTFxLike/X.cs", false)]
	[InlineData("Governance/dtfx/X.cs", false)]
	[InlineData("DTFx", false)]
	[InlineData("Core/Sample.cs", false)]
	public void IsJudged_ShouldCoverTheEngineFolderOfEveryPackAndExemptItsLayer(string relativePath, bool judged)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(relativePath);

		// Act
		bool result = IsJudged(relativePath);

		// Assert
		Assert.Equal(judged, result);
	}

	/// <summary>
	/// Verifies the scan on sources of a pack: a forbidden API in the orchestrations or the contracts of a pack is a finding, the same code in the activity layer of a pack, in its other folders or outside any engine folder is not judged, and
	/// what the scan finds comes in file order and then in pattern order.
	/// </summary>
	[Fact]
	public void Scan_ShouldJudgeThePackBodiesAndSkipTheLayerOfAPack()
	{
		// Arrange
		(string Path, string Code)[] files =
		[
			("Governance/DTFx/Orchestrations/PushOrchestration.cs", "var x = DateTime.UtcNow; var y = Guid.NewGuid();"),
			("Governance/DTFx/Abstractions/Dto.cs", "await Task.Delay(1);"),
			("Governance/DTFx/Activities/PushActivities.cs", "var x = DateTime.UtcNow;"),
			("Management/State/DTFx/Activities/Internal/Deep.cs", "Thread.Sleep(1);"),
			("Governance/X.cs", "var x = DateTime.UtcNow;"),
			("Governance/Workflow/Steps/X.cs", "var x = DateTime.UtcNow;"),
		];

		// Act
		List<string> violations = [.. ForbiddenApiViolations(files.Where(static file => IsJudged(file.Path)))];

		// Assert
		Assert.Equal(["PushOrchestration.cs: system clock", "PushOrchestration.cs: new random identifier", "Dto.cs: thread-based delay"], violations);
	}

	#endregion

	#region Names

	/// <summary>
	/// Verifies that every orchestration names itself, and every orchestration or activity that is called, through the constants: the attribute of an orchestration is written with its <c>ORCH_*</c> name and version
	/// constants, and no string literal of the sources spells a <c>NetTiller/</c> name outside the constants file, so a rename is one edit and a typo cannot split a name in two.
	/// </summary>
	[Fact]
	public void Sources_SpellTheNamesOnlyInTheConstants()
	{
		// Arrange
		List<string> violations = [];
		Regex attribute = Pattern(@"\[\s*Orchestration\s*\(\s*Name\s*=\s*NetTillerDTFxConstants\s*\.\s*ORCH_\w+_NAME\s*,\s*Version\s*=\s*NetTillerDTFxConstants\s*\.\s*ORCH_\w+_VERSION\s*\)\s*\]");
		Regex anyAttribute = Pattern(@"\[\s*Orchestration\s*\(");
		Regex literal = Pattern(@"""NetTiller/");

		// Act
		foreach ((string path, string code) in BuiltInSources())
		{
			string file = Path.GetFileName(path);
			if (anyAttribute.Count(code) != attribute.Count(code))
			{
				violations.Add($"{file}: an [Orchestration] attribute that is not written with the ORCH_ constants");
			}

			if (file != "NetTillerDTFxConstants.cs" && literal.IsMatch(code))
			{
				violations.Add($"{file}: a string literal that spells a NetTiller/ name");
			}
		}

		// Assert
		Assert.Empty(violations);
		Assert.Equal(1, attribute.Count("[Orchestration(Name = NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME, Version = NetTillerDTFxConstants.ORCH_CONFIG_PUSH_VERSION)]"));
		Assert.Equal(0, attribute.Count("[Orchestration(Name = \"NetTiller/Config/Push\", Version = \"V2\")]"));
		Assert.Equal(1, anyAttribute.Count("[Orchestration(Name = \"NetTiller/Config/Push\", Version = \"V2\")]"));
		Assert.Equal(9, BuiltInSources().Sum(source => anyAttribute.Count(source.Code)));
	}

	#endregion

	#region Replay safety of the bodies

	/// <summary>
	/// Verifies that every await of an orchestration continues on the durable-task context: each one ends in <c>ConfigureAwait(true)</c>, the whole expression of a multi-line call included.
	/// </summary>
	[Fact]
	public void Orchestrations_AwaitOnlyWithConfigureAwaitTrue()
	{
		// Arrange
		List<string> violations = [];
		string separator = $"{Path.DirectorySeparatorChar}Orchestrations{Path.DirectorySeparatorChar}";

		// Act
		foreach ((string path, string code) in Sources().Where(source => source.Path.Contains(separator, StringComparison.Ordinal)))
		{
			violations.AddRange(AwaitsWithoutConfigureAwaitTrue(code).Select(expression => $"{Path.GetFileName(path)}: {expression.ReplaceLineEndings(" ")}"));
		}

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that every timer of the sources fires at a time computed from the orchestration's own clock (<c>CurrentUtcDateTime</c>), which is the same on every replay.
	/// </summary>
	[Fact]
	public void Sources_CreateTimersOnlyFromTheOrchestrationClock()
	{
		// Arrange
		List<string> violations = [];

		// Act
		foreach ((string path, string code) in Sources())
		{
			int timers = _createTimer.Count(code);
			int fromTheClock = _timerFromTheOrchestrationClock.Count(code);
			if (timers != fromTheClock)
			{
				violations.Add($"{Path.GetFileName(path)}: {timers - fromTheClock} of {timers} timers do not start from CurrentUtcDateTime");
			}
		}

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that no regular expression of the sources can make a replay take a different decision: each is linear-time (<c>NonBacktracking</c>) and has an explicit infinite match timeout, because a finite timeout
	/// is a wall-clock decision that two replays of the same history could take differently.
	/// </summary>
	[Fact]
	public void Sources_UseOnlyLinearTimeRegularExpressionsWithoutAMatchTimeout()
	{
		// Arrange
		List<string> violations = [];

		// Act
		foreach ((string path, string code) in Sources())
		{
			violations.AddRange(RegexProblems(code).Select(problem => $"{Path.GetFileName(path)}: {problem}"));
		}

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that the three scans above are alive: each reports the sample it is meant to catch and accepts the sample it is meant to let through, so an empty result cannot come from a broken scan; and that the
	/// orchestration sources are among those scanned and hold awaits, timers and regular expressions to judge.
	/// </summary>
	[Fact]
	public void Gate_ReplaySafetyScansRecognizeTheirSamples()
	{
		// Arrange
		string[] awaitViolations =
		[
			"await x;",
			"await x.ConfigureAwait(false);",
			"await context.CreateTimer(context.CurrentUtcDateTime + delay, true);",
			"var all = await Task.WhenAll(items.Select(async item => { await Run(item); return 1; })).ConfigureAwait(true);",
			"var y = await Run(\n\titem,\n\tinput);",
		];
		string[] awaitConforming =
		[
			"await x.ConfigureAwait(true);",
			"var y = await context.CreateSubOrchestrationInstance<T>(\n\tname,\n\tinput).ConfigureAwait(true);",
			"var all = await Task.WhenAll(items.Select(async item => { await Run(item).ConfigureAwait(true); return 1; })).ConfigureAwait(true);",
			"await Task.WhenAll(items.Select(async item => await Run(item).ConfigureAwait(true))).ConfigureAwait(true);",
		];
		string[] regexViolations =
		[
			"var r = new Regex(p, RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);",
			"var r = new Regex(p, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));",
			"var m = Regex.IsMatch(text, p, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));",
			"private static readonly Regex _name = new(p, RegexOptions.Multiline | RegexOptions.CultureInvariant, Regex.InfiniteMatchTimeout);",
			"private const RegexOptions OPTIONS = RegexOptions.Multiline | RegexOptions.CultureInvariant;",
			"[GeneratedRegex(\"^a$\")] private static partial Regex Name();",
		];
		string[] regexConforming =
		[
			"var r = new Regex(p, RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, Regex.InfiniteMatchTimeout);",
			"var m = Regex.IsMatch(text, p, OPTIONS, Regex.InfiniteMatchTimeout);",
			"private const RegexOptions OPTIONS = RegexOptions.Multiline | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;",
			"var escaped = Regex.Escape(name);",
		];
		string orchestrations = $"{Path.DirectorySeparatorChar}Orchestrations{Path.DirectorySeparatorChar}";
		(string Path, string Code)[] scanned = [.. Sources()];
		string[] orchestrationCode = [.. scanned.Where(source => source.Path.Contains(orchestrations, StringComparison.Ordinal)).Select(static source => source.Code)];

		// Assert
		Assert.All(awaitViolations, sample => Assert.NotEmpty(AwaitsWithoutConfigureAwaitTrue(sample)));
		Assert.All(awaitConforming, sample => Assert.Empty(AwaitsWithoutConfigureAwaitTrue(sample)));
		Assert.All(regexViolations, sample => Assert.NotEmpty(RegexProblems(sample)));
		Assert.All(regexConforming, sample => Assert.Empty(RegexProblems(sample)));
		Assert.Equal(1, _createTimer.Count("await context.CreateTimer(context.CurrentUtcDateTime + delay, true)"));
		Assert.Matches(_timerFromTheOrchestrationClock, "await context.CreateTimer(context.CurrentUtcDateTime + delay, true)");
		Assert.DoesNotMatch(_timerFromTheOrchestrationClock, "await context.CreateTimer(DateTime.UtcNow + delay, true)");
		Assert.DoesNotMatch(_timerFromTheOrchestrationClock, "await context.CreateTimer(fireAt, true)");
		Assert.True(orchestrationCode.Length >= 9, "The orchestration sources were not found.");
		Assert.True(orchestrationCode.Sum(static code => AwaitExpressions(code).Count()) >= 30, "The scan found too few awaits in the orchestrations.");
		Assert.True(scanned.Sum(static source => _createTimer.Count(source.Code)) >= 6, "The scan found too few timers.");
		Assert.True(scanned.Sum(static source => _regexUse.Count(source.Code)) >= 3, "The scan found too few regular expressions.");
	}

	#endregion
}
