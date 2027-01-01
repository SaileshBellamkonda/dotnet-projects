// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Spectre.Console.Cli;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// Selects the test projects that the change reaches, runs them and says why each was selected.
/// </summary>
internal sealed class TestCommand(AffectedTestService service, CommandOutput output) : AsyncCommand<TestSettings>
{
	/// <inheritdoc/>
	public override async Task<int> ExecuteAsync(CommandContext context, TestSettings settings, CancellationToken cancellationToken)
	{
		AffectedTestRequest request = new()
		{
			Directory = Path.GetFullPath(settings.Directory ?? Environment.CurrentDirectory),
			SolutionPath = settings.Solution,
			BaseRef = settings.BaseRef,
			StateFolder = settings.StateFolder,
			ListOnly = settings.List,
			Limits = new AggregationLimits { MaxGroups = settings.MaxDiagnostics },
			Settings = new ExecutionSettings
			{
				CommandPrefix = settings.Prefix ?? [],
				MaxParallelism = settings.MaxParallelism,
				Configuration = settings.Configuration,
				ExcludedTraits = settings.ExcludedTraits ?? [],
			},
		};
		AffectedTestReport report = await service.RunAsync(request, cancellationToken).ConfigureAwait(false);

		if (settings.Json)
		{
			output.WriteJson(report, ToolJsonContext.Default.AffectedTestReport);
		}
		else
		{
			TestFormatter.Write(report, settings.List, output);
		}

		// The list was asked for and given, so the command succeeded.
		return report.SelectionOnly ? ToolExitCodes.CLEAN : ToolExitCodes.FromOutcome(report.Outcome);
	}
}
