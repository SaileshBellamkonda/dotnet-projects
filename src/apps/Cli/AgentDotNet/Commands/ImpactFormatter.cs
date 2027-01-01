// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// Writes an impact report in its compact form, with paths relative to the workspace.
/// </summary>
internal static class ImpactFormatter
{
	public static void Write(ImpactReport report, CommandOutput output)
	{
		output.WriteLine(Headline(report));
		if (report.Detail is not null)
		{
			output.WriteLine(report.Detail.ReplaceLineEndings(" "));
		}

		foreach (FoundSymbol candidate in report.Candidates)
		{
			string place = Place(report, candidate.Declarations[0]);
			output.WriteLine($"{candidate.Kind} {candidate.Name} ({place})");
			output.WriteLine("  id: " + candidate.Id);
		}

		CheckFormatter.Omitted(output, "candidates", report.OmittedCandidates);
		if (report.Status == ImpactStatus.Listed)
		{
			WriteImpact(report, output);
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
	}

	private static void WriteImpact(ImpactReport report, CommandOutput output)
	{
		string partial = report.IsComplete ? string.Empty : " (partial)";
		output.WriteLine($"members{partial}:{(report.Members.Count == 0 ? " none" : string.Empty)}");
		foreach (ReferencingMember member in report.Members)
		{
			output.WriteLine($"  {member.Name}");
			foreach (SymbolLocation location in member.References)
			{
				output.WriteLine("    " + Place(report, location));
			}
		}

		CheckFormatter.Omitted(output, "  members", report.OmittedMembers);
		output.WriteLine($"projects{partial}:{(report.Projects.Count == 0 ? " none" : string.Empty)}");
		foreach (string project in report.Projects)
		{
			output.WriteLine("  " + Relative(report, project));
		}

		CheckFormatter.Omitted(output, "  projects", report.OmittedProjects);
		output.WriteLine($"test projects{partial}:{(report.TestProjects.Count == 0 ? " none" : string.Empty)}");
		foreach (ReachingTestProject test in report.TestProjects)
		{
			output.WriteLine($"  {Relative(report, test.Project)}: {test.Reason}");
		}

		CheckFormatter.Omitted(output, "  test projects", report.OmittedTestProjects);
	}

	private static string Headline(ImpactReport report) => report.Status switch
	{
		ImpactStatus.NotRun => "not run",
		ImpactStatus.Ambiguous => "ambiguous",
		_ when !report.IsComplete => "unknown",
		ImpactStatus.NotFound => "not found",
		_ => "impact of " + report.Symbol,
	};

	private static string Place(ImpactReport report, SymbolLocation location)
		=> string.Create(CultureInfo.InvariantCulture, $"{Relative(report, location.File)}:{location.Line}:{location.Column}");

	private static string Relative(ImpactReport report, string path)
		=> report.WorkspaceRoot is null || !Path.IsPathFullyQualified(path) ? path : Path.GetRelativePath(report.WorkspaceRoot, path);
}
