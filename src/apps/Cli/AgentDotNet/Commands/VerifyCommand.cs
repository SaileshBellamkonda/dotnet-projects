// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Spectre.Console.Cli;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// Runs the property and concurrency tests and reports every failure with its replay, and the optional checks asked for.
/// </summary>
internal sealed class VerifyCommand(VerifyService service, ApiCheck api, MutantCheck mutants, CommandOutput output) : AsyncCommand<VerifySettings>
{
	/// <inheritdoc/>
	public override async Task<int> ExecuteAsync(CommandContext context, VerifySettings settings, CancellationToken cancellationToken)
	{
		VerifyRequest request = new()
		{
			Directory = Path.GetFullPath(settings.Directory ?? Environment.CurrentDirectory),
			SolutionPath = settings.Solution,
			BaseRef = settings.BaseRef,
			StateFolder = settings.StateFolder,
			ProjectPath = settings.Project,
			Test = settings.Test,
			Seed = settings.Seed,
			TracePath = settings.Trace,
			Settings = new ExecutionSettings
			{
				CommandPrefix = settings.Prefix ?? [],
				MaxParallelism = settings.MaxParallelism,
				Configuration = settings.Configuration,
				Notice = output.WriteError,
			},
		};
		VerifyReport report = await service.RunAsync(request, cancellationToken).ConfigureAwait(false);
		if (settings.Api is not null)
		{
			ApiCheckReport compared = await api.RunAsync(
				new ApiCheckRequest
				{
					Directory = request.Directory,
					SolutionPath = settings.Solution,
					BaselineRef = settings.Api,
					Settings = request.Settings,
					StateFolder = settings.StateFolder,
				},
				cancellationToken).ConfigureAwait(false);
			report = report with { Api = compared, Outcome = CheckOutcomeRules.Combine(report.Outcome, compared.Outcome) };
		}

		if (settings.Mutants)
		{
			MutantReport mutated = await mutants.RunAsync(
				new MutantCheckRequest
				{
					Directory = request.Directory,
					SolutionPath = settings.Solution,
					BaseRef = settings.BaseRef,
					Settings = request.Settings,
					StateFolder = settings.StateFolder,
				},
				cancellationToken).ConfigureAwait(false);
			report = report with { Mutants = mutated, Outcome = CheckOutcomeRules.Combine(report.Outcome, mutated.Outcome) };
		}

		if (settings.Json)
		{
			output.WriteJson(report, ToolJsonContext.Default.VerifyReport);
		}
		else
		{
			VerifyFormatter.Write(report, output);
		}

		return ToolExitCodes.FromOutcome(report.Outcome);
	}
}
