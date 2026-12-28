// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using System.Text.RegularExpressions;

using GoldBull.Workflow.Steps.Script.Internal;

namespace GoldBull.Workflow.Steps.Script;

/// <summary>Extension methods that register the Script step in Workflow.</summary>
public static class WorkflowStepsScriptWorkerBuilderExtensions
{
	// The longest time a process can be waited for.
	private static readonly TimeSpan _longestTimeout = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

	// Windows takes names that differ in case for one variable
	private static readonly StringComparison _variableNames =
		OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

	// Each makes a shell, an interpreter or a runtime load or run something that the value names
	private static readonly string[] _riskyVariables =
	[
		"PATH", "PATHEXT", "COMSPEC", "HOME", "IFS", "ENV", "SHELLOPTS", "BASHOPTS", "PSModulePath", "GCONV_PATH",
		"NODE_OPTIONS", "NODE_PATH", "PYTHONPATH", "PYTHONHOME", "PYTHONSTARTUP", "PERL5LIB", "PERL5OPT", "PERLLIB",
		"RUBYLIB", "RUBYOPT", "CLASSPATH", "JAVA_TOOL_OPTIONS", "JDK_JAVA_OPTIONS", "_JAVA_OPTIONS",
		"DOTNET_STARTUP_HOOKS", "DOTNET_ADDITIONAL_DEPS", "DOTNET_ROOT", "CORECLR_ENABLE_PROFILING",
		"CORECLR_PROFILER_PATH", "GIT_SSH", "GIT_SSH_COMMAND", "GIT_EXEC_PATH",
	];

	/// <summary>Registers <see cref="IScriptSteps"/> and its step with the Workflow worker builder.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to configure.</param>
	/// <param name="serviceKey">
	/// The service key, which also names the <see cref="ScriptStepOptions"/> and prefixes the step name; <see langword="null"/> or blank for the
	/// unkeyed registration.
	/// </param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">
	/// Thrown when the host starts and a time or limit is not usable, a path is not absolute, a command names a batch file, an argument
	/// pattern is not a regular expression or a command lets a request set <c>LD_*</c>, <c>DYLD_*</c> or <c>BASH_ENV</c>.
	/// </exception>
	/// <remarks>
	/// A command that lets a request set another variable that decides what a program loads or runs, such as <c>PATH</c> or
	/// <c>NODE_OPTIONS</c>, is logged as a warning.
	/// </remarks>
	public static IWorkflowWorkerBuilder AddScriptSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		string optionsName = key ?? Options.DefaultName;

		_ = builder.Services.AddOptions<ScriptStepOptions>(optionsName)
			.Validate(static options => options.DefaultTimeout > TimeSpan.Zero, "ScriptStepOptions.DefaultTimeout must be greater than zero.")
			.Validate(static options => options.MaxTimeout >= options.DefaultTimeout, "ScriptStepOptions.MaxTimeout must not be less than DefaultTimeout.")
			.Validate(static options => options.MaxTimeout <= _longestTimeout, "ScriptStepOptions.MaxTimeout is longer than a program can be waited for.")
			.Validate(static options => options.MaxOutputLength > 0, "ScriptStepOptions.MaxOutputLength must be greater than zero.")
			.Validate(static options => options.AllowedWorkingRoots.All(static root => Path.IsPathFullyQualified(root)), "ScriptStepOptions.AllowedWorkingRoots must hold absolute paths.")
			.Validate(static options => options.Commands.Values.All(static command => Path.IsPathFullyQualified(command.FileName)), "ScriptCommandOptions.FileName must be an absolute path.")
			.Validate(static options => !options.Commands.Values.Any(static command => IsBatchFile(command.FileName)), "ScriptCommandOptions.FileName must not be a batch file (.bat or .cmd).")
			.Validate(static options => options.Commands.Values.All(static command => IsPattern(command.ArgumentPattern)), "ScriptCommandOptions.ArgumentPattern must be a regular expression.")
			.Validate(static options => !options.Commands.Values.Any(static command => command.AllowedEnvironment.Any(IsLoaderVariable)), "ScriptCommandOptions.AllowedEnvironment must not hold LD_*, DYLD_* or BASH_ENV: a request could make the program run other code.")
			// Refuses nothing: the options are checked once, when the host starts, which is when to warn
			.Validate<IServiceProvider>(static (options, provider) =>
			{
				WarnAboutVariables(options, provider.GetService<ILogger<ScriptSteps>>());
				return true;
			})
			.ValidateOnStart();

		builder.Services.TryAddKeyedTransient<IScriptSteps>(key, (provider, _) => new ScriptSteps(
			provider.GetRequiredService<IOptionsMonitor<ScriptStepOptions>>().Get(optionsName),
			provider.GetService<ILogger<ScriptSteps>>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<IScriptSteps>(serviceKey);
	}

	private static bool IsLoaderVariable(string name)
		=> name.StartsWith("LD_", _variableNames)
			|| name.StartsWith("DYLD_", _variableNames)
			|| name.Equals("BASH_ENV", _variableNames);

	private static void WarnAboutVariables(ScriptStepOptions options, ILogger<ScriptSteps>? logger)
	{
		if (logger is null)
		{
			return;
		}

		foreach ((string command, ScriptCommandOptions configured) in options.Commands)
		{
			// BASH_FUNC_name%% defines a function in bash
			foreach (string variable in configured.AllowedEnvironment.Where(static name =>
				name.StartsWith("BASH_FUNC_", _variableNames) || _riskyVariables.Any(risky => name.Equals(risky, _variableNames))))
			{
				ScriptSteps.LogRiskyVariable(logger, command, variable);
			}
		}
	}

	// Windows drops trailing dots and spaces from a file name, so "x.cmd." runs x.cmd.
	private static bool IsBatchFile(string fileName)
	{
		string extension = Path.GetExtension(Path.GetFileName(fileName.TrimEnd('.', ' ', Path.DirectorySeparatorChar)));
		return extension.Equals(".bat", StringComparison.OrdinalIgnoreCase)
			|| extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase);
	}

	// The pattern alone has to be valid too: "a)|(?:.*" would otherwise close the group that anchors it.
	private static bool IsPattern(string? pattern)
	{
		if (pattern is null)
		{
			return true;
		}

		try
		{
			_ = new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
			_ = ScriptSteps.Anchored(pattern);
			return true;
		}
		catch (ArgumentException)
		{
			return false;
		}
	}
}
