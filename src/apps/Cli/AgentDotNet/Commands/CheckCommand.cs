// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Spectre.Console.Cli;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// Builds the projects that the change reaches and reports their diagnostics.
/// </summary>
internal sealed class CheckCommand(CheckService service, CommandOutput output) : AsyncCommand<CheckSettings>
{
	/// <inheritdoc/>
	public override async Task<int> ExecuteAsync(CommandContext context, CheckSettings settings, CancellationToken cancellationToken)
	{
		CheckRequest request = new()
		{
			Directory = Path.GetFullPath(settings.Directory ?? Environment.CurrentDirectory),
			SolutionPath = settings.Solution,
			BaseRef = settings.BaseRef,
			StateFolder = settings.StateFolder,
			Limits = new AggregationLimits { MaxGroups = settings.MaxDiagnostics },
			Settings = new ExecutionSettings
			{
				CommandPrefix = settings.Prefix ?? [],
				MaxParallelism = settings.MaxParallelism,
				Configuration = settings.Configuration,
				Notice = output.WriteError,
			},
		};
		CheckReport report = await service.CheckAsync(request, cancellationToken).ConfigureAwait(false);

		if (settings.Json)
		{
			output.WriteJson(report, ToolJsonContext.Default.CheckReport);
		}
		else
		{
			CheckFormatter.Write(report, output);
		}

		return ToolExitCodes.FromOutcome(report.Diagnostics.Outcome);
	}
}
