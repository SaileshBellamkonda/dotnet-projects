// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Spectre.Console.Cli;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// Lists what references a symbol and which tests reach it.
/// </summary>
internal sealed class ImpactCommand(CommandOutput output) : AsyncCommand<ImpactSettings>
{
	/// <inheritdoc/>
	public override async Task<int> ExecuteAsync(CommandContext context, ImpactSettings settings, CancellationToken cancellationToken)
	{
		string directory = Path.GetFullPath(settings.Directory ?? Environment.CurrentDirectory);
		WorkspaceSolution found = await WorkspaceSolution.FindAsync(directory, settings.Solution, cancellationToken).ConfigureAwait(false);
		ImpactReport report = found is { Root: { } root, Solution: { } solution }
			? await ImpactService.AnalyzeAsync(
				new ImpactRequest
				{
					Root = root,
					Solution = solution,
					Name = settings.Symbol,
					Id = settings.Id,
					Configuration = settings.Configuration,
					MaxResults = settings.MaxResults,
				},
				cancellationToken).ConfigureAwait(false)
			: new ImpactReport { Status = ImpactStatus.NotRun, Detail = found.Problem, WorkspaceRoot = found.Root };
		report = Redact(report);

		if (settings.Json)
		{
			output.WriteJson(report, ToolJsonContext.Default.ImpactReport);
		}
		else
		{
			ImpactFormatter.Write(report, output);
		}

		return ExitCode(report);
	}

	// A partial answer is unknown, also when the name was not found. An ambiguous name asks for another command line.
	private static int ExitCode(ImpactReport report) => report.Status switch
	{
		ImpactStatus.NotRun => ToolExitCodes.NOT_RUN,
		ImpactStatus.Ambiguous => ToolExitCodes.USAGE_ERROR,
		_ when !report.IsComplete => ToolExitCodes.UNKNOWN,
		ImpactStatus.NotFound => ToolExitCodes.USAGE_ERROR,
		_ => ToolExitCodes.CLEAN,
	};

	private static ImpactReport Redact(ImpactReport report) => report with
	{
		Detail = report.Detail is null ? null : SecretRedactor.Redact(report.Detail),
		UnknownProjects = [.. report.UnknownProjects.Select(static project => project with { Reason = SecretRedactor.Redact(project.Reason) })],
		Failures = [.. report.Failures.Select(static failure => SecretRedactor.Redact(failure))],
	};
}
