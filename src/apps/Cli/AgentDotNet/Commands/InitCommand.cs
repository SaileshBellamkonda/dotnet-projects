// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;
using System.Globalization;

using Spectre.Console.Cli;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// The arguments and options of the <c>init</c> command.
/// </summary>
internal sealed class InitSettings : CommandSettings
{
	[CommandArgument(0, "[SOLUTION]")]
	[Description("A solution, solution filter or project. Without it, the only solution of the folder or above it.")]
	public string? Solution { get; init; }

	[CommandOption("--project <PATH>")]
	[Description("A C# project that gets the analyzer reference. Repeatable; without one the projects are listed.")]
	public string[]? Projects { get; init; }

	[CommandOption("--annotations")]
	[Description("Reference the annotations package too.")]
	public bool Annotations { get; init; }

	[CommandOption("--claude-hooks")]
	[Description("Write a Claude Code Stop hook that runs check.")]
	public bool ClaudeHooks { get; init; }

	[CommandOption("--claude-skill")]
	[Description("Write a Claude Code skill that names the commands.")]
	public bool ClaudeSkill { get; init; }

	[CommandOption("--force")]
	[Description("Replace an existing skill.")]
	public bool Force { get; init; }

	[CommandOption("--prefix <ARGUMENT>")]
	[Description("A program, then its arguments, that the hook and the skill run builds behind, as --prefix=<ARGUMENT>.")]
	public string[]? Prefix { get; init; }

	[CommandOption("--max-parallelism <COUNT>")]
	[Description("How many processors the builds of the hook and the skill may use.")]
	public int? MaxParallelism { get; init; }

	[CommandOption("-c|--configuration <NAME>")]
	[Description("The build configuration of the hook and the skill.")]
	[DefaultValue("Debug")]
	public string Configuration { get; init; } = "Debug";

	[CommandOption("--directory <PATH>")]
	[Description("The folder to start from. Without it, the current folder.")]
	public string? Directory { get; init; }

	[CommandOption("--json")]
	[Description("Write the result as JSON.")]
	public bool Json { get; init; }

	/// <inheritdoc/>
	public override Spectre.Console.ValidationResult Validate()
	{
		if (MaxParallelism < 1)
		{
			return Spectre.Console.ValidationResult.Error("A count must be at least 1.");
		}

		return string.IsNullOrWhiteSpace(Configuration)
			|| (Prefix?.FirstOrDefault() is { } program && string.IsNullOrWhiteSpace(program))
			|| Projects?.Any(string.IsNullOrWhiteSpace) == true
				? Spectre.Console.ValidationResult.Error("A project, the configuration and the program of the prefix must not be blank.")
				: Spectre.Console.ValidationResult.Success();
	}
}

/// <summary>
/// Adds the analyzer reference to chosen projects and, on request, the Claude Code files.
/// </summary>
internal sealed class InitCommand(CommandOutput output) : AsyncCommand<InitSettings>
{
	/// <inheritdoc/>
	public override async Task<int> ExecuteAsync(CommandContext context, InitSettings settings, CancellationToken cancellationToken)
	{
		InitRequest request = new()
		{
			Directory = Path.GetFullPath(settings.Directory ?? Environment.CurrentDirectory),
			Version = ToolApplication.Version.Split('+')[0],
			SolutionPath = settings.Solution,
			Projects = settings.Projects ?? [],
			Annotations = settings.Annotations,
			ClaudeHooks = settings.ClaudeHooks,
			ClaudeSkill = settings.ClaudeSkill,
			Force = settings.Force,
			Settings = new ExecutionSettings
			{
				CommandPrefix = settings.Prefix ?? [],
				MaxParallelism = settings.MaxParallelism,
				Configuration = settings.Configuration,
			},
		};
		InitReport report = await InitService.InitAsync(request, cancellationToken).ConfigureAwait(false);

		if (settings.Json)
		{
			output.WriteJson(report, ToolJsonContext.Default.InitReport);
		}
		else
		{
			Write(report);
		}

		return report.Outcome == InitOutcome.Completed ? ToolExitCodes.CLEAN : ToolExitCodes.NOT_RUN;
	}

	private void Write(InitReport report)
	{
		switch (report.Outcome)
		{
			case InitOutcome.Listed:
				output.WriteLine("not run: name the projects with --project; nothing was changed.");
				foreach (string project in report.Projects)
				{
					output.WriteLine("project: " + project);
				}

				if (report.OmittedProjects > 0)
				{
					output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"projects not shown: {report.OmittedProjects}"));
				}

				break;
			case InitOutcome.Completed:
				output.WriteLine(report.ChangedFiles.Count == 0 ? "done: nothing to change" : "done");
				foreach (string file in report.ChangedFiles)
				{
					output.WriteLine("changed: " + file);
				}

				break;
			default:
				output.WriteLine("not run: nothing was changed.");
				break;
		}

		foreach (string line in report.Notes.Concat(report.Problems))
		{
			output.WriteLine(line);
		}
	}
}
