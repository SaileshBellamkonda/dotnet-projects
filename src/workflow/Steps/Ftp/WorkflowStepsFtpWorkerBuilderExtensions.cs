// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.Workflow.Steps.Ftp.Internal;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>Extension methods that register the Ftp steps in Workflow.</summary>
public static class WorkflowStepsFtpWorkerBuilderExtensions
{
	/// <summary>Registers <see cref="IFtpSteps"/>, its steps and the tester of the connection type <c>ftp</c>.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to configure.</param>
	/// <param name="serviceKey">
	/// The service key, which also names the <see cref="FtpStepOptions"/> and prefixes the step names; <see langword="null"/> or blank for the
	/// unkeyed registration.
	/// </param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">
	/// Thrown when the host starts without the connection services, or a limit is not positive or a root is not an absolute path.
	/// </exception>
	/// <remarks>The host registers the connection services, before or after this call, with <c>AddConnections</c>.</remarks>
	public static IWorkflowWorkerBuilder AddFtpSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		string optionsName = key ?? Options.DefaultName;

		_ = builder.Services.AddOptions<FtpStepOptions>(optionsName)
			.Validate(static options => options.MaxFileBytes > 0, "FtpStepOptions.MaxFileBytes must be greater than zero.")
			.Validate(static options => options.MaxInlineBytes > 0, "FtpStepOptions.MaxInlineBytes must be greater than zero.")
			.Validate(static options => options.MaxListEntries > 0, "FtpStepOptions.MaxListEntries must be greater than zero.")
			.Validate(static options => options.MaxListVisitedEntries > 0, "FtpStepOptions.MaxListVisitedEntries must be greater than zero.")
			.Validate(static options => options.MaxDeleteEntries > 0, "FtpStepOptions.MaxDeleteEntries must be greater than zero.")
			.Validate(static options => options.AllowedRoots.All(static root => Path.IsPathFullyQualified(root)), "FtpStepOptions.AllowedRoots must hold absolute paths.")
			.ValidateOnStart();

		_ = builder.Services.AddOptions<FtpStartCheck>(optionsName)
			.Validate<IServiceProviderIsService>(
				static (_, registered) => registered.IsService(typeof(IConnectionSource))
					&& registered.IsService(typeof(IConnectionSecrets))
					&& registered.IsService(typeof(IConnectionRedactor)),
				"The Ftp steps need the connection services: call AddConnections.")
			.ValidateOnStart();

		builder.Services.TryAddSingleton(static provider => new FtpConnector(provider.GetRequiredService<IConnectionSecrets>()));
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IConnectionTester, FtpConnectionTester>(static provider => new FtpConnectionTester(
			provider.GetRequiredService<FtpConnector>(),
			provider.GetRequiredService<IOptionsMonitor<FtpStepOptions>>(),
			provider.GetService<TimeProvider>() ?? TimeProvider.System)));
		builder.Services.TryAddKeyedTransient<IFtpSteps>(key, (provider, _) => new FtpSteps(
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<IConnectionRedactor>(),
			provider.GetRequiredService<FtpConnector>(),
			provider.GetRequiredService<IOptionsMonitor<FtpStepOptions>>().Get(optionsName),
			provider.GetService<ILogger<FtpSteps>>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<IFtpSteps>(serviceKey);
	}
}
