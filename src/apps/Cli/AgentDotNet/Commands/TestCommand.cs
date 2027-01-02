// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Spectre.Console.Cli;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// Selects the test projects that the change reaches, runs them and says why each was selected, or records the coverage
/// map that narrows later runs.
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
			UseCoverageMap = !settings.NoMap,
			ProjectName = settings.Project,
			TestClass = settings.TestClass,
			StopAtFirstFailure = settings.StopAtFirstFailure,
			DeferredProjects = settings.DeferredProjects ?? [],
			DeferSlowerThan = settings.DeferSlowerThan is int seconds ? TimeSpan.FromSeconds(seconds) : null,

			// Standard error, so that the result on standard output stays whole.
			Progress = result => output.WriteError(TestFormatter.Progress(result)),
			Limits = new AggregationLimits { MaxGroups = settings.MaxDiagnostics },
			Settings = new ExecutionSettings
			{
				CommandPrefix = settings.Prefix ?? [],
				MaxParallelism = settings.MaxParallelism,
				MaxParallelProjects = settings.ParallelProjects,
				Configuration = settings.Configuration,
				ExcludedTraits = settings.ExcludedTraits ?? [],
				Notice = output.WriteError,
			},
		};
		AffectedTestReport report = settings.BuildMap
			? await service.BuildCoverageMapAsync(request, settings.MapProjects ?? [], cancellationToken).ConfigureAwait(false)
			: await service.RunAsync(request, cancellationToken).ConfigureAwait(false);

		if (settings.Json)
		{
			output.WriteJson(report, ToolJsonContext.Default.AffectedTestReport);
		}
		else if (settings.BuildMap)
		{
			output.WriteLine(report.Outcome == CheckOutcome.Clean ? "mapped" : CheckFormatter.Name(report.Outcome));
			output.WriteLine(report.Detail ?? string.Empty);
		}
		else
		{
			TestFormatter.Write(report, settings.List, output);
		}

		// The list was asked for and given, so the command succeeded.
		return report.SelectionOnly ? ToolExitCodes.CLEAN : ToolExitCodes.FromOutcome(report.Outcome);
	}
}
