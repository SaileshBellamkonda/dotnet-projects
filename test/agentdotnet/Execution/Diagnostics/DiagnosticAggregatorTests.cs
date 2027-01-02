// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.AgentDotNet.Execution.Diagnostics;

/// <summary>
/// Tests for <see cref="DiagnosticAggregator"/> and <see cref="FixHintCatalog"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DiagnosticAggregatorTests
{
	[Fact]
	public void Aggregate_SameDiagnosticFromFrameworksAndLog_IsListedOnce()
	{
		BuildDiagnostic sarif = Diagnostic("CA1822", file: "/src/A.cs", line: 3, framework: "net10.0");
		BuildDiagnostic other = sarif with { TargetFramework = "netstandard2.0" };
		BuildDiagnostic log = sarif with { Message = sarif.Message + " (https://host.example/ca1822)" };
		CheckResult result = Result([sarif, other], [log]);

		DiagnosticGroup group = Assert.Single(DiagnosticAggregator.Aggregate(result).Groups);

		DiagnosticLocation location = Assert.Single(group.Locations);
		Assert.Equal(["net10.0", "netstandard2.0"], location.TargetFrameworks);
		Assert.Equal(sarif.Message, group.Message);
		Assert.Equal(new Uri("https://host.example/ca1822"), group.HelpLink);
	}

	[Theory]
	[InlineData("/src/B.cs", 3, 1)]
	[InlineData("/src/A.cs", 4, 1)]
	[InlineData("/src/A.cs", 3, 2)]
	public void Aggregate_OtherPlace_IsASecondLocation(string file, int line, int column)
	{
		BuildDiagnostic first = Diagnostic("CS0168", file: "/src/A.cs", line: 3);
		BuildDiagnostic second = first with { File = file, Line = line, Column = column };

		DiagnosticGroup group = Assert.Single(DiagnosticAggregator.Aggregate(Result([first, second])).Groups);

		Assert.Equal(2, group.Locations.Count);
	}

	[Fact]
	public void Aggregate_WithoutFile_KeepsEachProject()
	{
		BuildDiagnostic first = Diagnostic("CS2001") with { Project = "/src/A.csproj" };
		BuildDiagnostic second = first with { Project = "/src/B.csproj" };

		DiagnosticGroup group = Assert.Single(DiagnosticAggregator.Aggregate(Result([], [first, second])).Groups);

		Assert.Equal(["/src/A.csproj", "/src/B.csproj"], group.Locations.Select(l => l.Project));
	}

	[Fact]
	public void Aggregate_DifferentMessages_AreDifferentGroups()
	{
		BuildDiagnostic first = Diagnostic("CS0103", message: "a is unknown");
		BuildDiagnostic second = Diagnostic("CS0103", message: "b is unknown");

		Assert.Equal(2, DiagnosticAggregator.Aggregate(Result([first, second])).Groups.Count);
	}

	[Fact]
	public void Aggregate_Order_IsErrorsThenIdThenPath()
	{
		BuildDiagnostic[] diagnostics =
		[
			Diagnostic("CS0168", file: "/src/A.cs"),
			Diagnostic("CS0103", BuildSeverity.Error, "z", "/src/B.cs"),
			Diagnostic("CS0103", BuildSeverity.Error, "y", "/src/A.cs"),
			Diagnostic("CS0029", BuildSeverity.Error, file: "/src/C.cs"),
		];

		DiagnosticReport forward = DiagnosticAggregator.Aggregate(Result(diagnostics));
		DiagnosticReport backward = DiagnosticAggregator.Aggregate(Result([.. diagnostics.Reverse()]));

		Assert.Equal(["CS0029 /src/C.cs", "CS0103 /src/A.cs", "CS0103 /src/B.cs", "CS0168 /src/A.cs"], Keys(forward));
		Assert.Equal(Keys(forward), Keys(backward));
	}

	[Fact]
	public void Aggregate_OverTheCaps_CountsWhatIsLeftOut()
	{
		List<BuildDiagnostic> diagnostics = [];
		for (int group = 0; group < 23; group++)
		{
			diagnostics.Add(Diagnostic("CS0103", message: "name " + group.ToString("00", CultureInfo.InvariantCulture), file: "/src/A.cs"));
		}

		for (int line = 2; line <= 8; line++)
		{
			diagnostics.Add(Diagnostic("CS0001", file: "/src/A.cs", line: line));
		}

		DiagnosticReport report = DiagnosticAggregator.Aggregate(Result(diagnostics));

		Assert.Equal(20, report.Groups.Count);
		Assert.Equal(4, report.OmittedGroups);
		Assert.Equal(5, report.Groups[0].Locations.Count);
		Assert.Equal(2, report.Groups[0].OmittedLocations);
	}

	[Fact]
	public void Aggregate_LongMessage_IsCutWithoutSplittingACharacter()
	{
		BuildDiagnostic diagnostic = Diagnostic("CS0103", message: new string('a', 296) + "\U0001F600" + new string('b', 100));

		string message = DiagnosticAggregator.Aggregate(Result([diagnostic])).Groups[0].Message;

		Assert.Equal(new string('a', 296) + "...", message);
	}

	[Fact]
	public void Aggregate_Information_IsCountedNotListed()
	{
		CheckResult result = Result([Diagnostic("IDE0001", BuildSeverity.Info)]);

		DiagnosticReport report = DiagnosticAggregator.Aggregate(result);

		Assert.Empty(report.Groups);
		Assert.Equal(1, report.OmittedInformation);
		Assert.Equal(CheckOutcome.Clean, report.Outcome);
	}

	[Fact]
	public void Aggregate_SecretsAndControlCharacters_NeverReachTheReport()
	{
		const string SECRET = "Zx9-invented.value";
		CheckResult result = new()
		{
			Status = CheckOutcome.Unknown,
			Detail = "The command failed.\nPassword=" + SECRET,
			Diagnostics = [Diagnostic("NU1301", message: "Feed https://u:" + SECRET + "@host.example\r\n\u001b[31mfailed") with { FixHint = "use token=" + SECRET, HelpLink = new Uri("https://host.example/?sig=" + SECRET) }],
			Projects = [new ProjectDiagnostics { Project = "/src/A.csproj", Status = CheckOutcome.Unknown, Detail = "api_key=" + SECRET }],
		};

		DiagnosticReport report = DiagnosticAggregator.Aggregate(result);

		DiagnosticGroup group = Assert.Single(report.Groups);
		Assert.DoesNotContain(SECRET, group.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, group.FixHint, StringComparison.Ordinal);
		Assert.Null(group.HelpLink);
		Assert.DoesNotContain('\n', group.Message);
		Assert.DoesNotContain('\u001b', group.Message);
		Assert.DoesNotContain(SECRET, report.Detail, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, Assert.Single(report.Problems).Detail, StringComparison.Ordinal);
	}

	[Fact]
	public void Aggregate_ProjectsWithoutResult_AreListedAndCapped()
	{
		CheckResult result = new()
		{
			Status = CheckOutcome.Clean,
			Projects = [.. Enumerable.Range(10, 25).Select(i => new ProjectDiagnostics { Project = $"/src/P{i}.csproj", Status = CheckOutcome.Unknown, Detail = $"Reason {i}." })],
		};

		DiagnosticReport report = DiagnosticAggregator.Aggregate(result);

		Assert.Equal(CheckOutcome.Unknown, report.Outcome);
		Assert.Equal(20, report.Problems.Count);
		Assert.Equal(5, report.OmittedProblems);
		Assert.Equal("/src/P10.csproj", report.Problems[0].Project);
	}

	[Fact]
	public void Aggregate_ManyProjectsWithOneReason_AreOneGroupWithACount()
	{
		CheckResult result = new()
		{
			Status = CheckOutcome.Clean,
			Projects =
			[
				.. Enumerable.Range(10, 25).Select(i => new ProjectDiagnostics { Project = $"/src/P{i}.csproj", Status = CheckOutcome.Unknown, Detail = "The project has no SARIF log." }),
				new ProjectDiagnostics { Project = "/src/P99.csproj", Status = CheckOutcome.NotRun, Detail = "The project has no SARIF log." },
			],
		};

		DiagnosticReport report = DiagnosticAggregator.Aggregate(result);

		Assert.Equal(2, report.Problems.Count);
		ProjectProblem group = Assert.Single(report.Problems, static problem => problem.Status == CheckOutcome.Unknown);
		Assert.Equal(25, group.Count);
		Assert.Equal("/src/P10.csproj", group.Project);
		Assert.Equal(["/src/P11.csproj", "/src/P12.csproj", "/src/P13.csproj", "/src/P14.csproj"], group.OtherProjects);
		Assert.Equal(0, report.OmittedProblems);
		Assert.Equal(1, Assert.Single(report.Problems, static problem => problem.Status == CheckOutcome.NotRun).Count);
	}

	[Fact]
	public void Aggregate_FrameworksOfOneProjectWithOneReason_CountTheProjectOnce()
	{
		CheckResult result = new()
		{
			Status = CheckOutcome.Clean,
			Projects =
			[
				new ProjectDiagnostics { Project = "/src/A.csproj", TargetFramework = "net8.0", Status = CheckOutcome.Unknown },
				new ProjectDiagnostics { Project = "/src/A.csproj", TargetFramework = "net10.0", Status = CheckOutcome.Unknown },
			],
		};

		ProjectProblem problem = Assert.Single(DiagnosticAggregator.Aggregate(result).Problems);

		Assert.Equal(1, problem.Count);
		Assert.Null(problem.TargetFramework);
		Assert.Empty(problem.OtherProjects);
	}

	[Theory]
	[InlineData(0, 5, 300)]
	[InlineData(20, 0, 300)]
	[InlineData(20, 5, 3)]
	public void AggregationLimits_TooSmall_Throw(int groups, int locations, int length) => Assert.Throws<ArgumentOutOfRangeException>(() => new AggregationLimits { MaxGroups = groups, MaxLocations = locations, MaxMessageLength = length });

	[Fact]
	public void Aggregate_KnownId_HasAHintAndAnUnknownOneNone()
	{
		CheckResult result = Result([Diagnostic("CS0103"), Diagnostic("ZZ9999")]);

		DiagnosticReport report = DiagnosticAggregator.Aggregate(result);

		Assert.Equal(FixHintCatalog.Find("CS0103"), report.Groups[0].FixHint);
		Assert.NotNull(report.Groups[0].FixHint);
		Assert.Null(report.Groups[1].FixHint);
	}

	[Theory]
	[InlineData("CS0246")]
	[InlineData("NU1101")]
	[InlineData("MSB4019")]
	[InlineData("NETSDK1045")]
	public void Find_CommonCode_ReturnsOneLine(string id)
	{
		string? hint = FixHintCatalog.Find(id);

		Assert.NotNull(hint);
		Assert.DoesNotContain('\n', hint);
	}

	private static IEnumerable<string> Keys(DiagnosticReport report) => report.Groups.Select(g => g.Id + " " + g.Locations[0].File);

	private static CheckResult Result(IReadOnlyList<BuildDiagnostic> ofProject, IReadOnlyList<BuildDiagnostic>? ofLog = null) => new()
	{
		Status = CheckOutcome.Clean,
		Projects = [new ProjectDiagnostics { Project = "/src/A.csproj", Status = CheckOutcome.Clean, Diagnostics = ofProject }],
		Diagnostics = ofLog ?? [],
	};

	private static BuildDiagnostic Diagnostic(
		string id,
		BuildSeverity severity = BuildSeverity.Warning,
		string message = "Something is wrong.",
		string? file = null,
		int line = 1,
		string? framework = null) =>
		new()
		{
			Id = id,
			Severity = severity,
			Message = message,
			File = file,
			Line = file is null ? null : line,
			Column = file is null ? null : 1,
			TargetFramework = framework,
		};
}
