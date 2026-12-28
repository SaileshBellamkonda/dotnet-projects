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

	/// <summary>Registers <see cref="IScriptSteps"/> and its step with the Workflow worker builder.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to configure.</param>
	/// <param name="serviceKey">
	/// The service key, which also names the <see cref="ScriptStepOptions"/> and prefixes the step name; <see langword="null"/> or blank for the
	/// unkeyed registration.
	/// </param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">
	/// Thrown when the host starts and a time or limit is not usable, a path is not absolute, a command names a batch file or an argument
	/// pattern is not a regular expression.
	/// </exception>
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
			.ValidateOnStart();

		builder.Services.TryAddKeyedTransient<IScriptSteps>(key, (provider, _) => new ScriptSteps(
			provider.GetRequiredService<IOptionsMonitor<ScriptStepOptions>>().Get(optionsName),
			provider.GetService<ILogger<ScriptSteps>>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<IScriptSteps>(serviceKey);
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
