// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Diagnostics;

/// <summary>
/// Tests for the outcome of <see cref="ProjectDiagnostics"/> and <see cref="CheckResult"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ResultOutcomeTests
{
	[Theory]
	[InlineData(CheckOutcome.Clean, null, CheckOutcome.Clean)]
	[InlineData(CheckOutcome.Clean, BuildSeverity.Info, CheckOutcome.Clean)]
	[InlineData(CheckOutcome.Clean, BuildSeverity.Warning, CheckOutcome.Findings)]
	[InlineData(CheckOutcome.Clean, BuildSeverity.Error, CheckOutcome.Findings)]
	[InlineData(CheckOutcome.Unknown, null, CheckOutcome.Unknown)]
	[InlineData(CheckOutcome.Unknown, BuildSeverity.Info, CheckOutcome.Unknown)]
	[InlineData(CheckOutcome.Unknown, BuildSeverity.Error, CheckOutcome.Findings)]
	[InlineData(CheckOutcome.NotRun, null, CheckOutcome.NotRun)]
	[InlineData(CheckOutcome.NotRun, BuildSeverity.Warning, CheckOutcome.Findings)]
	[InlineData(CheckOutcome.Findings, null, CheckOutcome.Findings)]
	public void ProjectOutcome_StatusAndDiagnostic_IsCombined(CheckOutcome status, BuildSeverity? severity, CheckOutcome expected)
	{
		ProjectDiagnostics project = new()
		{
			Project = "src/A/A.csproj",
			Status = status,
			Diagnostics = severity is BuildSeverity value ? [CreateDiagnostic(value)] : [],
		};

		Assert.Equal(expected, project.Outcome);
	}

	[Fact]
	public void CheckOutcome_NoProjectAndCleanStatus_IsClean()
	{
		CheckResult result = new() { Status = CheckOutcome.Clean };

		Assert.Equal(CheckOutcome.Clean, result.Outcome);
	}

	[Fact]
	public void CheckOutcome_UnknownStatusWithoutProjects_IsUnknown()
	{
		CheckResult result = new() { Status = CheckOutcome.Unknown };

		Assert.Equal(CheckOutcome.Unknown, result.Outcome);
	}

	[Fact]
	public void CheckOutcome_ProjectsWithDifferentOutcomes_ReturnsTheStrongest()
	{
		CheckResult result = new()
		{
			Status = CheckOutcome.Clean,
			Projects =
			[
				new ProjectDiagnostics { Project = "src/A/A.csproj", Status = CheckOutcome.Unknown },
				new ProjectDiagnostics { Project = "src/B/B.csproj", Status = CheckOutcome.NotRun },
				new ProjectDiagnostics { Project = "src/C/C.csproj", Status = CheckOutcome.Clean },
			],
		};

		Assert.Equal(CheckOutcome.NotRun, result.Outcome);
	}

	[Fact]
	public void CheckOutcome_ErrorWithoutProject_IsFindings()
	{
		CheckResult result = new()
		{
			Status = CheckOutcome.Clean,
			Diagnostics = [CreateDiagnostic(BuildSeverity.Error)],
		};

		Assert.Equal(CheckOutcome.Findings, result.Outcome);
	}

	[Fact]
	public void Detail_UnknownResults_IsKept()
	{
		ProjectDiagnostics project = new() { Project = "src/A/A.csproj", Status = CheckOutcome.Unknown, Detail = "No SARIF file." };
		CheckResult result = new() { Status = CheckOutcome.Unknown, Detail = "The build failed.", Projects = [project] };

		Assert.Equal("No SARIF file.", result.Projects[0].Detail);
		Assert.Equal("The build failed.", result.Detail);
	}

	private static BuildDiagnostic CreateDiagnostic(BuildSeverity severity) => new() { Id = "CS0168", Severity = severity, Message = "The variable is declared but never used." };
}
