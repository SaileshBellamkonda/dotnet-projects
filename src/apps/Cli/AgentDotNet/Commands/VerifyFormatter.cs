// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// Writes a verification report in its compact form, with project paths relative to the workspace.
/// </summary>
internal static class VerifyFormatter
{
	private const int MAX_PROJECTS = 50;

	public static void Write(VerifyReport report, CommandOutput output)
	{
		output.WriteLine(string.Create(
			CultureInfo.InvariantCulture,
			$"{Label(report.Outcome, report.Evidence)} (test projects: {report.Projects.Count})"));
		if (report.Detail is not null)
		{
			output.WriteLine(report.Detail);
		}

		// The projects that are not clean come first, so that the cap cuts the ones with nothing to tell.
		IOrderedEnumerable<VerifyProjectResult> projects = report.Projects
			.OrderByDescending(static project => project.Outcome == CheckOutcome.Findings)
			.ThenByDescending(static project => project.Outcome != CheckOutcome.Clean);
		foreach (VerifyProjectResult project in projects.Take(MAX_PROJECTS))
		{
			WriteProject(report, project, output);
		}

		CheckFormatter.Omitted(output, "projects", report.Projects.Count - MAX_PROJECTS);
		if (report.Api is not null)
		{
			WriteApi(report.Api, output);
		}

		if (report.Mutants is not null)
		{
			WriteMutants(report.Mutants, output);
		}
	}

	private static void WriteMutants(MutantReport report, CommandOutput output)
	{
		output.WriteLine("mutants " + CheckFormatter.Name(report.Outcome));
		if (report.Detail is not null)
		{
			output.WriteLine("  " + report.Detail);
		}

		IOrderedEnumerable<MutantProjectResult> projects = report.Projects
			.OrderByDescending(static project => project.Outcome == CheckOutcome.Findings)
			.ThenByDescending(static project => project.Outcome != CheckOutcome.Clean);
		foreach (MutantProjectResult project in projects.Take(MAX_PROJECTS))
		{
			string path = report.WorkspaceRoot is null
				? project.Project
				: Path.GetRelativePath(report.WorkspaceRoot, project.Project).Replace('\\', '/');
			string tested = project.Tested is int count ? string.Create(CultureInfo.InvariantCulture, $": {count} tested") : string.Empty;
			output.WriteLine($"  {CheckFormatter.Name(project.Outcome)} {path}{tested}");
			if (project.Detail is not null)
			{
				output.WriteLine("    " + project.Detail);
			}

			foreach (string survivor in project.Survivors)
			{
				output.WriteLine("    survived " + survivor);
			}

			CheckFormatter.Omitted(output, "    survivors", project.OmittedSurvivors);
			if (project.LogPath is not null && project.Outcome != CheckOutcome.Clean)
			{
				output.WriteLine("    log: " + project.LogPath);
			}
		}

		CheckFormatter.Omitted(output, "  projects", report.Projects.Count - MAX_PROJECTS);
	}

	private static void WriteApi(ApiCheckReport report, CommandOutput output)
	{
		output.WriteLine($"api {CheckFormatter.Name(report.Outcome)}, compared with {report.Baseline}");
		if (report.Detail is not null)
		{
			output.WriteLine("  " + report.Detail);
		}

		IOrderedEnumerable<ApiProjectResult> projects = report.Projects
			.OrderByDescending(static project => project.Outcome == CheckOutcome.Findings)
			.ThenByDescending(static project => project.Outcome != CheckOutcome.Clean);
		foreach (ApiProjectResult project in projects.Take(MAX_PROJECTS))
		{
			string path = report.WorkspaceRoot is null
				? project.Project
				: Path.GetRelativePath(report.WorkspaceRoot, project.Project).Replace('\\', '/');
			string framework = project.Framework is null ? string.Empty : " " + project.Framework;
			output.WriteLine($"  {CheckFormatter.Name(project.Outcome)} {path}{framework}");
			if (project.Detail is not null)
			{
				output.WriteLine("    " + project.Detail);
			}

			foreach (string change in project.Breaks)
			{
				output.WriteLine("    " + change);
			}

			CheckFormatter.Omitted(output, "    breaks", project.OmittedBreaks);
			if (project.LogPath is not null && project.Outcome != CheckOutcome.Clean)
			{
				output.WriteLine("    log: " + project.LogPath);
			}
		}

		CheckFormatter.Omitted(output, "  libraries", report.Projects.Count - MAX_PROJECTS);
	}

	private static void WriteProject(VerifyReport report, VerifyProjectResult project, CommandOutput output)
	{
		string path = report.WorkspaceRoot is null
			? project.Project
			: Path.GetRelativePath(report.WorkspaceRoot, project.Project).Replace('\\', '/');
		string counts = project.Passed is null
			? "counts unknown"
			: string.Create(CultureInfo.InvariantCulture, $"passed {project.Passed}, failed {project.Failed}, skipped {project.Skipped}");
		output.WriteLine($"{Label(project.Outcome, project.Evidence)} {path}: {counts}");
		if (project.Detail is not null)
		{
			output.WriteLine("  " + project.Detail);
		}

		foreach (TestFailure failure in project.Failures)
		{
			output.WriteLine($"  failed {failure.Name}: {failure.Message}");
		}

		CheckFormatter.Omitted(output, "  failures", project.OmittedFailures);
		foreach (CsCheckFailure property in project.Properties)
		{
			output.WriteLine($"  property {property.Test}, seed {property.Seed ?? "unknown"}: {property.Detail}");
			WriteReplay(property.Replay, output);
		}

		foreach (CoyoteResult result in project.Concurrency)
		{
			string verdict = result.Verdict switch
			{
				CoyoteVerdict.Passed => "passed",
				CoyoteVerdict.Failed => "failed",
				CoyoteVerdict.Incomplete => "incomplete",
				_ => "unknown",
			};
			output.WriteLine($"  concurrency {verdict}, {Evidence(result.Evidence)} {result.Test ?? result.ReportPath}: {result.Detail}");
			WriteReplay(result.Replay, output);
		}

		CheckFormatter.Omitted(output, "  concurrency reports", project.OmittedConcurrency);
		if (project.LogPath is not null && project.Outcome != CheckOutcome.Clean)
		{
			output.WriteLine("  log: " + project.LogPath);
		}
	}

	private static void WriteReplay(ReplayCommand? replay, CommandOutput output)
	{
		if (replay is not null)
		{
			output.WriteLine("    replay: " + replay.Verify);
			output.WriteLine("    raw: " + replay.Raw);
		}
	}

	private static string Label(CheckOutcome outcome, VerifyEvidence evidence)
		=> CheckFormatter.Name(outcome) + ", " + Evidence(evidence);

	private static string Evidence(VerifyEvidence evidence) => evidence == VerifyEvidence.Tested ? "tested" : "unverified";
}
