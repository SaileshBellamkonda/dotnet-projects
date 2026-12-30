// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using System.Text.RegularExpressions;

using GoldBull.Workflow.Steps.Terraform.Internal;

namespace GoldBull.Workflow.Steps.Terraform;

/// <summary>Registers the Terraform steps with a Workflow worker.</summary>
public static partial class WorkflowStepsTerraformWorkerBuilderExtensions
{
	// The longest time a process can be waited for
	private static readonly TimeSpan _longestTimeout = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

	/// <summary>Registers <see cref="ITerraformSteps"/> and removes expired plan files when the host starts.</summary>
	/// <param name="builder">The worker to register with.</param>
	/// <param name="serviceKey">A key for a second registration with its own <see cref="TerraformStepOptions"/>; the step names start with it.</param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">
	/// Thrown when the host starts without the connection services, or with a limit, a path, a workspace or a secret reference that cannot be used.
	/// </exception>
	/// <remarks>The host registers the connection services, which read the secret references, with <c>AddConnections</c>.</remarks>
	public static IWorkflowWorkerBuilder AddTerraformSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		string optionsName = key ?? Options.DefaultName;

		_ = builder.Services.AddOptions<TerraformStepOptions>(optionsName)
			.Validate(static options => options.Timeout > TimeSpan.Zero && options.Timeout <= _longestTimeout, "TerraformStepOptions.Timeout cannot be used.")
			.Validate(static options => options.ApplyStopGracePeriod > TimeSpan.Zero && options.ApplyStopGracePeriod <= _longestTimeout,
				"TerraformStepOptions.ApplyStopGracePeriod must be greater than zero.")
			.Validate(static options => options.PlanRetention > TimeSpan.Zero, "TerraformStepOptions.PlanRetention must be greater than zero.")
			.Validate(static options => options.MaxPlanJsonBytes is > 0 and < int.MaxValue / 2, "TerraformStepOptions.MaxPlanJsonBytes cannot be used.")
			.Validate(static options => options.MaxOutputLength is > 0 and <= 4_000_000, "TerraformStepOptions.MaxOutputLength must be between 1 and 4,000,000.")
			.Validate(static options => IsEmptyOrAbsolute(options.BinaryPath), "TerraformStepOptions.BinaryPath must be an absolute path.")
			.Validate(static options => IsEmptyOrAbsolute(options.WorkspaceRoot), "TerraformStepOptions.WorkspaceRoot must be an absolute path.")
			.Validate(static options => IsEmptyOrAbsolute(options.PlanDirectory), "TerraformStepOptions.PlanDirectory must be an absolute path.")
			.Validate(static options => options.Workspaces.Values.All(static workspace => !string.IsNullOrWhiteSpace(workspace.Directory)),
				"TerraformWorkspaceOptions.Directory is required.")
			.Validate(static options => options.Workspaces.Values.All(static workspace => workspace.SecretVariables.Keys.All(static name => VariableName().IsMatch(name))),
				"A variable name of TerraformWorkspaceOptions holds ASCII letters, digits, '_' and '-' and starts with a letter or '_'.")
			.Validate(static options => options.Workspaces.Values.All(static workspace => workspace.SecretVariables.Values.All(static value => value.StartsWith(TerraformSteps.SECRET_MARKER, StringComparison.Ordinal))),
				"TerraformWorkspaceOptions.SecretVariables must be secret: references.")
			.ValidateOnStart();

		_ = builder.Services.AddOptions<TerraformStartCheck>(optionsName)
			.Validate<IServiceProviderIsService>(
				static (_, registered) => registered.IsService(typeof(IConnectionSecrets)),
				"The Terraform steps need the connection services: call AddConnections.")
			// Refuses nothing: a plan that nobody applies has to go when the host starts, also when no plan runs
			.Validate<IServiceProvider>((_, provider) =>
			{
				TerraformPlanStore.RemoveExpiredQuietly(
					provider.GetRequiredService<IOptionsMonitor<TerraformStepOptions>>().Get(optionsName),
					provider.GetService<TimeProvider>() ?? TimeProvider.System);
				return true;
			})
			.ValidateOnStart();

		builder.Services.TryAddSingleton<TerraformProcess>();
		builder.Services.TryAddKeyedTransient<ITerraformSteps>(key, (provider, _) => new TerraformSteps(
			provider.GetRequiredService<IConnectionSecrets>(),
			provider.GetRequiredService<TerraformProcess>(),
			provider.GetRequiredService<IOptionsMonitor<TerraformStepOptions>>().Get(optionsName),
			optionsName,
			provider.GetService<TimeProvider>() ?? TimeProvider.System,
			provider.GetService<ILogger<TerraformSteps>>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<ITerraformSteps>(serviceKey);
	}

	private static bool IsEmptyOrAbsolute(string path) => path.Length == 0 || Path.IsPathFullyQualified(path);

	[GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_-]*\z", RegexOptions.CultureInvariant)]
	internal static partial Regex VariableName();
}
