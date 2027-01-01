// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Mcp;

/// <summary>
/// Bounds the lists that the test services leave open. The outcomes are those of the whole run.
/// </summary>
/// <remarks>
/// Projects that need attention come first, so that the cap cuts the clean ones. Failures, properties and concurrency
/// reports are capped over all projects together, not for each of them.
/// </remarks>
internal static class ResultCaps
{
	/// <summary>
	/// Caps the selected projects, their runs and the failures of the runs.
	/// </summary>
	public static (AffectedTestReport Report, int OmittedSelected, int OmittedResults) Cap(AffectedTestReport report, int max)
	{
		int failures = max;
		TestProjectResult[] results =
		[
			.. report.Results.OrderBy(static result => Rank(result.Outcome)).Take(max).Select(result =>
			{
				TestFailure[] kept = Take(result.Failures, ref failures);
				return result with { Failures = kept, OmittedFailures = result.OmittedFailures + result.Failures.Count - kept.Length };
			}),
		];

		return (
			report with { Selected = [.. report.Selected.Take(max)], Results = results },
			Math.Max(0, report.Selected.Count - max),
			report.Results.Count - results.Length);
	}

	/// <summary>
	/// Caps the verified projects and their failures, properties and concurrency reports.
	/// </summary>
	public static (VerifyReport Report, int OmittedProjects) Cap(VerifyReport report, int max)
	{
		int failures = max;
		int properties = max;
		int concurrency = max;
		VerifyProjectResult[] projects =
		[
			.. report.Projects.OrderBy(static project => Rank(project.Outcome)).Take(max).Select(project =>
			{
				TestFailure[] kept = Take(project.Failures, ref failures);
				CoyoteResult[] reports = Take(project.Concurrency, ref concurrency);
				return project with
				{
					Failures = kept,
					OmittedFailures = project.OmittedFailures + project.Failures.Count - kept.Length,
					Properties = Take(project.Properties, ref properties),
					Concurrency = reports,
					OmittedConcurrency = project.OmittedConcurrency + project.Concurrency.Count - reports.Length,
				};
			}),
		];

		return (report with { Projects = projects }, report.Projects.Count - projects.Length);
	}

	private static int Rank(CheckOutcome outcome) => outcome switch
	{
		CheckOutcome.Findings => 0,
		CheckOutcome.Clean => 2,
		_ => 1,
	};

	private static T[] Take<T>(IReadOnlyList<T> items, ref int left)
	{
		T[] taken = [.. items.Take(left)];
		left -= taken.Length;
		return taken;
	}
}
