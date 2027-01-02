// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// Writes a check report in its compact form, with paths relative to the workspace.
/// </summary>
internal static class CheckFormatter
{
	public static void Write(CheckReport report, CommandOutput output)
	{
		DiagnosticReport diagnostics = report.Diagnostics;
		output.WriteLine(string.Create(
			CultureInfo.InvariantCulture,
			$"{Name(diagnostics.Outcome)} (projects checked: {report.CheckedProjects}, files changed: {report.ChangedFiles})"));
		if (diagnostics.Detail is not null)
		{
			output.WriteLine(diagnostics.Detail);
		}

		foreach (DiagnosticGroup group in diagnostics.Groups)
		{
			string severity = group.Severity == BuildSeverity.Error ? "error" : "warning";
			output.WriteLine($"{severity} {group.Id}: {group.Message}");
			foreach (DiagnosticLocation location in group.Locations)
			{
				output.WriteLine("  " + Place(report, location));
			}

			Omitted(output, "  locations", group.OmittedLocations);
			if (group.FixHint is not null)
			{
				output.WriteLine("  hint: " + group.FixHint);
			}
		}

		Omitted(output, "diagnostic groups", diagnostics.OmittedGroups);
		foreach (ProjectProblem problem in diagnostics.Problems)
		{
			string framework = problem.TargetFramework is null ? string.Empty : $" [{problem.TargetFramework}]";
			if (problem.Count == 1)
			{
				output.WriteLine($"{Name(problem.Status)}: {Relative(report, problem.Project)}{framework}: {problem.Detail}");
				continue;
			}

			string names = string.Join(", ", problem.OtherProjects.Prepend(problem.Project).Select(project => Relative(report, project)));
			int more = problem.Count - problem.OtherProjects.Count - 1;
			string rest = more > 0 ? string.Create(CultureInfo.InvariantCulture, $" and {more} more") : string.Empty;
			output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{Name(problem.Status)}: {problem.Count} projects: {problem.Detail} ({names}{rest})"));
		}

		Omitted(output, "projects", diagnostics.OmittedProblems);
		foreach (string file in report.UnownedFiles)
		{
			output.WriteLine("in no project: " + Relative(report, file));
		}

		Omitted(output, "files in no project", report.OmittedUnownedFiles);
		if (report.LogPath is not null && diagnostics.Outcome != CheckOutcome.Clean)
		{
			output.WriteLine("log: " + report.LogPath);
		}
	}

	public static string Name(CheckOutcome outcome) => outcome switch
	{
		CheckOutcome.Clean => "clean",
		CheckOutcome.Findings => "findings",
		CheckOutcome.Unknown => "unknown",
		_ => "not run",
	};

	public static void Omitted(CommandOutput output, string what, int count)
	{
		if (count > 0)
		{
			output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{what} not shown: {count}"));
		}
	}

	private static string Place(CheckReport report, DiagnosticLocation location)
	{
		string place = Relative(report, location.File ?? location.Project ?? "(no file)");
		return location.Line is int line
			? string.Create(CultureInfo.InvariantCulture, $"{place}:{line}:{location.Column ?? 1}")
			: place;
	}

	private static string Relative(CheckReport report, string path)
	{
		if (report.WorkspaceRoot is null || !Path.IsPathFullyQualified(path))
		{
			return path;
		}

		string relative = Path.GetRelativePath(report.WorkspaceRoot, path);
		return relative.StartsWith("..", StringComparison.Ordinal) ? path : relative;
	}
}
