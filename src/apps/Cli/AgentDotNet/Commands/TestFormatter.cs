// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// Writes a test report in its compact form, with paths relative to the workspace.
/// </summary>
internal static class TestFormatter
{
	private const int MAX_PROJECTS = 50;

	public static void Write(AffectedTestReport report, bool listed, CommandOutput output)
	{
		string head = report.SelectionOnly || (listed && report.Outcome == CheckOutcome.Clean) ? "selected" : CheckFormatter.Name(report.Outcome);
		output.WriteLine(string.Create(
			CultureInfo.InvariantCulture,
			$"{head} (test projects: {report.Selected.Count}, files changed: {report.ChangedFiles})"));
		if (report.Detail is not null)
		{
			output.WriteLine(report.Detail);
		}

		if (report.SelectedAllReason is not null)
		{
			output.WriteLine("every test project is selected: " + report.SelectedAllReason);
		}

		if (report.Build is not null)
		{
			CheckFormatter.Write(report.Build, output);
		}
		else if (report.Results.Count > 0)
		{
			WriteResults(report, output);
		}
		else
		{
			foreach (SelectedProject project in report.Selected.Take(MAX_PROJECTS))
			{
				output.WriteLine(Relative(report, project.ProjectPath));
				WriteReason(report, project, output);
			}

			CheckFormatter.Omitted(output, "projects", report.Selected.Count - MAX_PROJECTS);
		}
	}

	public static string Progress(TestProjectResult result)
	{
		string name = Path.GetFileNameWithoutExtension(result.Project).ReplaceLineEndings(" ");
		string counts = result.Passed is null
			? "counts unknown"
			: string.Create(CultureInfo.InvariantCulture, $"passed {result.Passed}, failed {result.Failed}, skipped {result.Skipped}");
		string time = result.Seconds is double seconds ? string.Create(CultureInfo.InvariantCulture, $", {seconds:0.#} s") : string.Empty;
		return $"finished {name}: {CheckFormatter.Name(result.Outcome)}, {counts}{time}";
	}

	// The runs that are not clean come first, so that the cap cuts the ones with nothing to tell.
	private static void WriteResults(AffectedTestReport report, CommandOutput output)
	{
		IOrderedEnumerable<(TestProjectResult First, SelectedProject Second)> runs = report.Results
			.Zip(report.Selected)
			.OrderByDescending(static run => run.First.Outcome == CheckOutcome.Findings)
			.ThenByDescending(static run => run.First.Outcome != CheckOutcome.Clean);
		foreach ((TestProjectResult result, SelectedProject project) in runs.Take(MAX_PROJECTS))
		{
			string counts = result.Passed is null
				? "counts unknown"
				: string.Create(CultureInfo.InvariantCulture, $"passed {result.Passed}, failed {result.Failed}, skipped {result.Skipped}");
			output.WriteLine($"{CheckFormatter.Name(result.Outcome)} {Relative(report, result.Project)}: {counts}");
			WriteReason(report, project, output);
			if (result.Detail is not null)
			{
				output.WriteLine("  " + result.Detail);
			}

			foreach (TestFailure failure in result.Failures)
			{
				output.WriteLine($"  failed {failure.Name}: {failure.Message}");
				foreach (string line in failure.StackTrace?.Split('\n') ?? [])
				{
					output.WriteLine("    " + line.Trim());
				}
			}

			CheckFormatter.Omitted(output, "  failures", result.OmittedFailures);
			if (result.LogPath is not null && result.Outcome != CheckOutcome.Clean)
			{
				output.WriteLine("  log: " + result.LogPath);
			}
		}

		CheckFormatter.Omitted(output, "projects", report.Results.Count - MAX_PROJECTS);
	}

	// A widened selection has one reason for all, which is written once.
	private static void WriteReason(AffectedTestReport report, SelectedProject project, CommandOutput output)
	{
		if (report.SelectedAllReason is null)
		{
			output.WriteLine("  selected: " + project.Detail);
		}
	}

	private static string Relative(AffectedTestReport report, string path)
		=> report.WorkspaceRoot is null ? path : Path.GetRelativePath(report.WorkspaceRoot, path).Replace('\\', '/');
}
