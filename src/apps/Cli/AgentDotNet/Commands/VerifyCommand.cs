// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Spectre.Console.Cli;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// Runs the property and concurrency tests and reports every failure with its replay.
/// </summary>
internal sealed class VerifyCommand(VerifyService service, CommandOutput output) : AsyncCommand<VerifySettings>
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
			},
		};
		VerifyReport report = await service.RunAsync(request, cancellationToken).ConfigureAwait(false);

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
