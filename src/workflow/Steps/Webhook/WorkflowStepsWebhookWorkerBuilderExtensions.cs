// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.Workflow.Steps.Webhook.Internal;

namespace GoldBull.Workflow.Steps.Webhook;

/// <summary>Extension methods that register the Webhook steps in Workflow.</summary>
public static class WorkflowStepsWebhookWorkerBuilderExtensions
{
	/// <summary>Registers <see cref="IWebhookSteps"/> and its steps with the Workflow worker builder.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to configure.</param>
	/// <param name="serviceKey">
	/// The service key, which prefixes the step names; <see langword="null"/> or blank for the unkeyed registration.
	/// </param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">Thrown when the host starts without the connection services.</exception>
	/// <remarks>The host registers the connection services, before or after this call, with <c>AddConnections</c>.</remarks>
	public static IWorkflowWorkerBuilder AddWebhookSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;

		_ = builder.Services.AddOptions<WebhookStartCheck>(key ?? Options.DefaultName)
			.Validate<IServiceProviderIsService>(
				static (_, registered) => registered.IsService(typeof(IConnectionSource))
					&& registered.IsService(typeof(IConnectionHttpClientProvider))
					&& registered.IsService(typeof(IConnectionRedactor))
					&& registered.IsService(typeof(IConnectionSecrets)),
				"The Webhook steps need the connection services: call AddConnections.")
			.ValidateOnStart();

		builder.Services.TryAddKeyedTransient<IWebhookSteps>(key, static (provider, _) => new WebhookSteps(
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<IConnectionHttpClientProvider>(),
			provider.GetRequiredService<IConnectionRedactor>(),
			provider.GetRequiredService<IConnectionSecrets>(),
			provider.GetService<ILogger<WebhookSteps>>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<IWebhookSteps>(serviceKey);
	}
}
