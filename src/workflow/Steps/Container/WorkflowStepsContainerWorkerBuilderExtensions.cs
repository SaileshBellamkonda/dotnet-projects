// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.Workflow.Steps.Container.Internal;

namespace GoldBull.Workflow.Steps.Container;

/// <summary>Registers the container step with a Workflow worker.</summary>
public static class WorkflowStepsContainerWorkerBuilderExtensions
{
	/// <summary>Registers <see cref="IContainerSteps"/>.</summary>
	/// <param name="builder">The worker to register with.</param>
	/// <param name="serviceKey">A key for a second registration with its own <see cref="ContainerStepOptions"/>; the step name starts with it.</param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">Thrown when the host starts without the connection services, or with an option that cannot be used.</exception>
	/// <remarks>The host registers the connection services, which read the secret references, with <c>AddConnections</c>.</remarks>
	public static IWorkflowWorkerBuilder AddContainerSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		string optionsName = key ?? Options.DefaultName;

		_ = builder.Services.AddOptions<ContainerStepOptions>(optionsName)
			.Validate(static options => IsUsable(options.Endpoint), "ContainerStepOptions.Endpoint is a unix or npipe address, a loopback address or an https address.")
			.Validate(static options => options.AllowedImages.All(static image => ImageReference.IsPattern(image.Image)),
				"ContainerStepOptions.AllowedImages holds an image without a tag or digest, or with a '*' where none may be.")
			.Validate(static options => options.AllowedImages.All(static image => image.SecretEnvironment.All(static pair =>
					ContainerSteps.IsVariable(pair.Key) && pair.Value.StartsWith(ContainerSteps.SECRET_MARKER, StringComparison.Ordinal))),
				"ContainerImageOptions.SecretEnvironment maps variable names to secret: references.")
			.Validate(static options => options.MemoryLimitBytes > 0 && options.NanoCpus > 0 && options.PidsLimit > 0,
				"The limits of ContainerStepOptions must be greater than zero.")
			.Validate(static options => options.DefaultTimeout > TimeSpan.Zero && options.DefaultTimeout <= options.MaxTimeout
					&& options.MaxTimeout <= TimeSpan.FromDays(1),
				"ContainerStepOptions.DefaultTimeout and MaxTimeout cannot be used.")
			.Validate(static options => options.MaxLogLength is > 0 and <= 4_000_000, "ContainerStepOptions.MaxLogLength must be between 1 and 4,000,000.")
			.ValidateOnStart();

		_ = builder.Services.AddOptions<ContainerStartCheck>(optionsName)
			.Validate<IServiceProviderIsService>(
				static (_, registered) => registered.IsService(typeof(IConnectionSecrets)),
				"The container step needs the connection services: call AddConnections.")
			.ValidateOnStart();

		builder.Services.TryAddSingleton<ContainerEngines>();
		builder.Services.TryAddKeyedTransient<IContainerSteps>(key, (provider, _) => new ContainerSteps(
			provider.GetRequiredService<ContainerEngines>(),
			provider.GetRequiredService<IConnectionSecrets>(),
			provider.GetRequiredService<IOptionsMonitor<ContainerStepOptions>>().Get(optionsName),
			optionsName,
			provider.GetService<TimeProvider>() ?? TimeProvider.System,
			provider.GetService<ILogger<ContainerSteps>>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<IContainerSteps>(serviceKey);
	}

	private static bool IsUsable(Uri? endpoint)
		=> endpoint is null
			|| (endpoint.IsAbsoluteUri && (endpoint.Scheme is "unix" or "npipe" or "https" || (endpoint.Scheme is "tcp" or "http" && endpoint.IsLoopback)));
}
