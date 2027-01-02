// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// Finds the solution, runs a refactoring and writes its report.
/// </summary>
internal static class RefactoringRun
{
	public static async Task<int> ExecuteAsync(
		RefactoringSettings settings,
		CommandOutput output,
		Func<string, string, CancellationToken, Task<RefactoringReport>> run,
		CancellationToken cancellationToken)
	{
		string directory = Path.GetFullPath(settings.Directory ?? Environment.CurrentDirectory);
		WorkspaceSolution found = await WorkspaceSolution.FindAsync(directory, settings.Solution, cancellationToken).ConfigureAwait(false);
		RefactoringReport report = found is { Root: { } root, Solution: { } solution }
			? await run(root, solution, cancellationToken).ConfigureAwait(false)
			: new RefactoringReport { Status = RefactoringStatus.NotRun, Detail = found.Problem, WorkspaceRoot = found.Root };
		report = Redact(report);

		if (settings.Json)
		{
			output.WriteJson(report, ToolJsonContext.Default.RefactoringReport);
		}
		else
		{
			RefactoringFormatter.Write(report, output);
		}

		return ExitCode(report);
	}

	// A refused change did not run. A partial answer is unknown. An ambiguous name asks for another command line.
	private static int ExitCode(RefactoringReport report) => report.Status switch
	{
		RefactoringStatus.NotRun or RefactoringStatus.Refused => ToolExitCodes.NOT_RUN,
		RefactoringStatus.Ambiguous => ToolExitCodes.USAGE_ERROR,
		_ when !report.IsComplete => ToolExitCodes.UNKNOWN,
		RefactoringStatus.NotFound => ToolExitCodes.USAGE_ERROR,
		_ => ToolExitCodes.CLEAN,
	};

	private static RefactoringReport Redact(RefactoringReport report) => report with
	{
		Detail = report.Detail is null ? null : SecretRedactor.Redact(report.Detail),
		Files =
		[
			.. report.Files.Select(static file => file with
			{
				Edits = [.. file.Edits.Select(static edit => edit with { Before = SecretRedactor.Redact(edit.Before), After = SecretRedactor.Redact(edit.After) })],
			}),
		],
		Warnings = [.. report.Warnings.Select(static warning => SecretRedactor.Redact(warning))],
		Notes = [.. report.Notes.Select(static note => SecretRedactor.Redact(note))],
		UnknownProjects = [.. report.UnknownProjects.Select(static project => project with { Reason = SecretRedactor.Redact(project.Reason) })],
		Failures = [.. report.Failures.Select(static failure => SecretRedactor.Redact(failure))],
	};
}
