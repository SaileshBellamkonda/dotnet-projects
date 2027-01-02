// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.Workflow.Steps.S3.Internal;

namespace GoldBull.Workflow.Steps.S3;

/// <summary>Extension methods that register the S3 steps in Workflow.</summary>
public static class WorkflowStepsS3WorkerBuilderExtensions
{
	/// <summary>Registers <see cref="IS3Steps"/>, its steps and the tester of the connection type <c>s3</c>.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to configure.</param>
	/// <param name="serviceKey">
	/// The service key, which also names the <see cref="S3StepOptions"/> and prefixes the step names; <see langword="null"/> or blank for the
	/// unkeyed registration.
	/// </param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">
	/// Thrown when the host starts without the connection services, or with options that cannot be used.
	/// </exception>
	/// <remarks>The host registers the connection services, before or after this call, with <c>AddConnections</c>.</remarks>
	public static IWorkflowWorkerBuilder AddS3Steps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		string optionsName = key ?? Options.DefaultName;

		_ = builder.Services.AddOptions<S3StepOptions>(optionsName)
			.Validate(static options => options.MaxInlineBytes > 0, "S3StepOptions.MaxInlineBytes must be greater than zero.")
			.Validate(static options => options.MaxFileBytes > 0, "S3StepOptions.MaxFileBytes must be greater than zero.")
			.Validate(static options => options.MaxListEntries is > 0 and <= 1_000, "S3StepOptions.MaxListEntries must be from 1 to 1000.")
			.Validate(
				static options => options.DefaultLinkLifetime > TimeSpan.Zero && options.DefaultLinkLifetime <= options.MaxLinkLifetime,
				"S3StepOptions.DefaultLinkLifetime must be greater than zero and at most MaxLinkLifetime.")
			.Validate(static options => options.MaxLinkLifetime <= TimeSpan.FromDays(7), "S3StepOptions.MaxLinkLifetime must be at most 7 days.")
			.Validate(static options => options.AllowedRoots.All(static root => Path.IsPathFullyQualified(root)), "S3StepOptions.AllowedRoots must hold absolute paths.")
			.ValidateOnStart();

		_ = builder.Services.AddOptions<S3StartCheck>(optionsName)
			.Validate<IServiceProviderIsService>(
				static (_, registered) => registered.IsService(typeof(IConnectionSource))
					&& registered.IsService(typeof(IConnectionSecrets))
					&& registered.IsService(typeof(IConnectionRedactor)),
				"The S3 steps need the connection services: call AddConnections.")
			.ValidateOnStart();

		// Not TryAdd: each registration adds its own prefix, and the connections join them.
		_ = builder.Services.AddSingleton(new GuardedConnectionType(S3Connector.TYPE, [key is null ? "S3/" : $"{key}/S3/"]));

		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IConnectionTester, S3ConnectionTester>(static provider => new S3ConnectionTester(
			provider.GetRequiredService<IConnectionSecrets>(),
			provider.GetRequiredService<IOptionsMonitor<S3StepOptions>>(),
			provider.GetService<TimeProvider>() ?? TimeProvider.System)));
		builder.Services.TryAddKeyedTransient<IS3Steps>(key, (provider, _) => new S3Steps(
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<IConnectionSecrets>(),
			provider.GetRequiredService<IConnectionRedactor>(),
			provider.GetRequiredService<IOptionsMonitor<S3StepOptions>>().Get(optionsName),
			provider.GetService<ILogger<S3Steps>>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<IS3Steps>(serviceKey);
	}
}
