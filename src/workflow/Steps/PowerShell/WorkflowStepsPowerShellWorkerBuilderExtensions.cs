// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using System.Text.RegularExpressions;

using GoldBull.Workflow.Steps.PowerShell.Internal;

namespace GoldBull.Workflow.Steps.PowerShell;

/// <summary>Registers the PowerShell step with a Workflow worker.</summary>
public static partial class WorkflowStepsPowerShellWorkerBuilderExtensions
{
	// The longest time a process can be waited for
	private static readonly TimeSpan _longestTimeout = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

	// The result is built in memory twice over
	private const int MAX_OUTPUT_LENGTH = 4_000_000;

	/// <summary>Registers <see cref="IPowerShellSteps"/>, the testers of its connection types and the guard of those types.</summary>
	/// <param name="builder">The worker to register with.</param>
	/// <param name="serviceKey">A key for a second registration with its own <see cref="PowerShellStepOptions"/>; the step name starts with it.</param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">
	/// Thrown when the host starts without the connection services, or with a limit, a path, a script or a secret reference that cannot be used.
	/// </exception>
	/// <remarks>
	/// The host registers the connection services, before or after this call, with <c>AddConnections</c>. The connection types <c>pssh</c> and
	/// <c>winrm</c> are guarded: another step reaches such a connection only when its allowed steps name it. The testers read the unkeyed options.
	/// </remarks>
	public static IWorkflowWorkerBuilder AddPowerShellSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		string optionsName = key ?? Options.DefaultName;

		_ = builder.Services.AddOptions<PowerShellStepOptions>(optionsName)
			.Validate(static options => options.DefaultTimeout > TimeSpan.Zero, "PowerShellStepOptions.DefaultTimeout must be greater than zero.")
			.Validate(static options => options.MaxTimeout >= options.DefaultTimeout, "PowerShellStepOptions.MaxTimeout must not be less than DefaultTimeout.")
			.Validate(static options => options.MaxTimeout <= _longestTimeout, "PowerShellStepOptions.MaxTimeout is longer than a program can be waited for.")
			.Validate(static options => options.MaxOutputLength is > 0 and <= MAX_OUTPUT_LENGTH, "PowerShellStepOptions.MaxOutputLength must be between 1 and 4,000,000.")
			.Validate(static options => IsEmptyOrAbsolute(options.PwshPath), "PowerShellStepOptions.PwshPath must be an absolute path.")
			.Validate(static options => IsEmptyOrAbsolute(options.ScriptRoot), "PowerShellStepOptions.ScriptRoot must be an absolute path.")
			.Validate(static options => options.Scripts.Values.All(static script => !string.IsNullOrWhiteSpace(script.File)), "PowerShellScriptOptions.File is required.")
			.Validate(static options => options.Scripts.Values.All(static script => script.Parameters.Concat(script.SecretParameters.Keys).All(static name => ParameterName().IsMatch(name))),
				"A parameter name of PowerShellScriptOptions holds ASCII letters, digits and '_' and starts with no digit.")
			.Validate(static options => !options.Scripts.Values.Any(static script => script.Parameters.Any(script.SecretParameters.ContainsKey)),
				"A secret parameter must not be listed in PowerShellScriptOptions.Parameters.")
			.Validate(static options => options.Scripts.Values.All(static script => script.SecretParameters.Values.All(static value => value.StartsWith(PowerShellSteps.SECRET_MARKER, StringComparison.Ordinal))),
				"PowerShellScriptOptions.SecretParameters must be secret: references.")
			.ValidateOnStart();

		_ = builder.Services.AddOptions<PowerShellStartCheck>(optionsName)
			.Validate<IServiceProviderIsService>(
				static (_, registered) => registered.IsService(typeof(IConnectionSource))
					&& registered.IsService(typeof(IConnectionSecrets))
					&& registered.IsService(typeof(IConnectionRedactor)),
				"The PowerShell step needs the connection services: call AddConnections.")
			.ValidateOnStart();

		string[] owners = [key is null ? PowerShellSteps.STEP_PREFIX : $"{key}/{PowerShellSteps.STEP_PREFIX}"];

		// Not TryAdd: each registration adds its own prefix, and the connections join them
		_ = builder.Services.AddSingleton(new GuardedConnectionType(PowerShellTarget.SSH_TYPE, owners));
		_ = builder.Services.AddSingleton(new GuardedConnectionType(PowerShellTarget.WINRM_TYPE, owners));

		builder.Services.TryAddSingleton<PowerShellLauncher>();
		builder.Services.TryAddSingleton(static provider => new PowerShellTargetReader(
			provider.GetRequiredService<IConnectionSecrets>(), provider.GetRequiredService<PowerShellLauncher>()));
		foreach (string type in (string[])[PowerShellTarget.SSH_TYPE, PowerShellTarget.WINRM_TYPE])
		{
			// Two testers of one implementation type, so the type to tell them apart is the connection type
			if (!builder.Services.Any(service => service.ServiceType == typeof(PowerShellTesterRegistration) && service.ImplementationInstance is PowerShellTesterRegistration added && added.Type == type))
			{
				_ = builder.Services.AddSingleton(new PowerShellTesterRegistration(type));
				_ = builder.Services.AddSingleton<IConnectionTester>(provider => new PowerShellConnectionTester(
					type,
					provider.GetRequiredService<PowerShellTargetReader>(),
					provider.GetRequiredService<PowerShellLauncher>(),
					provider.GetRequiredService<IOptionsMonitor<PowerShellStepOptions>>(),
					provider.GetService<TimeProvider>() ?? TimeProvider.System));
			}
		}

		builder.Services.TryAddKeyedTransient<IPowerShellSteps>(key, (provider, _) => new PowerShellSteps(
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<IConnectionSecrets>(),
			provider.GetRequiredService<IConnectionRedactor>(),
			provider.GetRequiredService<PowerShellTargetReader>(),
			provider.GetRequiredService<PowerShellLauncher>(),
			provider.GetRequiredService<IOptionsMonitor<PowerShellStepOptions>>().Get(optionsName),
			provider.GetService<ILogger<PowerShellSteps>>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<IPowerShellSteps>(serviceKey);
	}

	private static bool IsEmptyOrAbsolute(string path) => path.Length == 0 || Path.IsPathFullyQualified(path);

	[GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*\z", RegexOptions.CultureInvariant)]
	private static partial Regex ParameterName();
}
