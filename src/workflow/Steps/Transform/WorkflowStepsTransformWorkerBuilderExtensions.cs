// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.Workflow.Steps.Transform.Internal;

namespace GoldBull.Workflow.Steps.Transform;

/// <summary>Extension methods that register the Transform steps in Workflow.</summary>
public static class WorkflowStepsTransformWorkerBuilderExtensions
{
	/// <summary>Registers <see cref="ITransformSteps"/> and its steps with the Workflow worker builder.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to configure.</param>
	/// <param name="serviceKey">
	/// The service key, which also names the <see cref="TransformStepOptions"/> and prefixes the step names; <see langword="null"/> or blank for the
	/// unkeyed registration.
	/// </param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">Thrown when the host starts and a limit is not positive or an allowed root is not an absolute path.</exception>
	public static IWorkflowWorkerBuilder AddTransformSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		string optionsName = key ?? Options.DefaultName;

		_ = builder.Services.AddOptions<TransformStepOptions>(optionsName)
			.Validate(static options => options.MaxInputBytes > 0, "TransformStepOptions.MaxInputBytes must be greater than zero.")
			.Validate(static options => options.MaxOutputBytes > 0, "TransformStepOptions.MaxOutputBytes must be greater than zero.")
			.Validate(static options => options.AllowedRoots.All(static root => Path.IsPathFullyQualified(root)), "TransformStepOptions.AllowedRoots must hold absolute paths.")
			.ValidateOnStart();

		// The host's own JmesPathOptions and functions apply to Map, Template and Select
		_ = builder.Services.AddJmesPath();

		builder.Services.TryAddKeyedTransient<ITransformSteps>(key, (provider, _) => new TransformSteps(
			provider.GetRequiredService<IOptionsMonitor<TransformStepOptions>>().Get(optionsName),
			provider.GetRequiredService<IJmesPathEngine>(),
			provider.GetService<ILogger<TransformSteps>>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<ITransformSteps>(serviceKey);
	}
}
