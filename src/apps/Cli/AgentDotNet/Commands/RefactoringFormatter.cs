// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// Writes a refactoring report in its compact form, with paths relative to the workspace.
/// </summary>
internal static class RefactoringFormatter
{
	public static void Write(RefactoringReport report, CommandOutput output)
	{
		output.WriteLine(Headline(report));
		if (report.Detail is not null)
		{
			output.WriteLine(report.Detail.ReplaceLineEndings(" "));
		}

		foreach (FoundSymbol candidate in report.Candidates)
		{
			output.WriteLine(string.Create(
				CultureInfo.InvariantCulture,
				$"{candidate.Kind} {candidate.Name} ({Relative(report, candidate.Declarations[0].File)}:{candidate.Declarations[0].Line})"));
			output.WriteLine("  id: " + candidate.Id);
		}

		CheckFormatter.Omitted(output, "candidates", report.OmittedCandidates);
		foreach (ChangedSource file in report.Files)
		{
			output.WriteLine(Relative(report, file.File));
			foreach (LineEdit edit in file.Edits)
			{
				output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  line {edit.Line}"));
				WriteLines(output, "  - ", edit.Before);
				WriteLines(output, "  + ", edit.After);
			}
		}

		CheckFormatter.Omitted(output, "files", report.OmittedFiles);
		CheckFormatter.Omitted(output, "changes", report.OmittedEdits);
		foreach (string warning in report.Warnings)
		{
			output.WriteLine("warning: " + warning.ReplaceLineEndings(" "));
		}

		foreach (string note in report.Notes)
		{
			output.WriteLine("note: " + note.ReplaceLineEndings(" "));
		}

		foreach (UnknownProject project in report.UnknownProjects)
		{
			output.WriteLine($"unknown: {Relative(report, project.Path)}: {project.Reason.ReplaceLineEndings(" ")}");
		}

		CheckFormatter.Omitted(output, "unknown projects", report.OmittedUnknownProjects);
		foreach (string failure in report.Failures)
		{
			output.WriteLine("failure: " + failure.ReplaceLineEndings(" "));
		}

		CheckFormatter.Omitted(output, "failures", report.OmittedFailures);

		if (report.Status == RefactoringStatus.Previewed)
		{
			output.WriteLine("nothing was written; apply with --apply --preview-id " + report.PreviewId);
		}
	}

	private static void WriteLines(CommandOutput output, string prefix, string text)
	{
		foreach (string line in text.ReplaceLineEndings("\n").Split('\n'))
		{
			output.WriteLine(prefix + line);
		}
	}

	private static string Headline(RefactoringReport report)
	{
		string status = report.Status switch
		{
			RefactoringStatus.Previewed => "preview",
			RefactoringStatus.Applied => "applied",
			RefactoringStatus.Ambiguous => "ambiguous",
			RefactoringStatus.NotFound => "not found",
			RefactoringStatus.Refused => "refused",
			_ => "not run",
		};
		return report.IsComplete || report.Status is not (RefactoringStatus.Previewed or RefactoringStatus.Applied)
			? status
			: status + " (incomplete)";
	}

	private static string Relative(RefactoringReport report, string path)
		=> report.WorkspaceRoot is null || !Path.IsPathFullyQualified(path) ? path : Path.GetRelativePath(report.WorkspaceRoot, path);
}
