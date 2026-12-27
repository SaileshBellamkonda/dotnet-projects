// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;
using GoldBull.OpsRotaPlus.Workflow.Escalation;
using GoldBull.OpsRotaPlus.Workflow.Internal;
using GoldBull.Workflow;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Registers the OpsRotaPlus workflow steps with a workflow worker.
/// </summary>
public static class OpsRotaPlusWorkflowBuilderExtensions
{
	/// <summary>
	/// Adds the rota, notification and webhook steps of OpsRotaPlus.
	/// </summary>
	/// <param name="builder">The worker builder.</param>
	/// <param name="configure">Sets the options of the steps; wrong values stop the host at start.</param>
	/// <returns>The <paramref name="builder"/>.</returns>
	/// <remarks>
	/// <para>
	/// The host registers <see cref="IOpsRotaPlusDataOperations"/>, <see cref="IOpsRotaPlusAlertStore"/> and, for each
	/// channel it sends on, the notification service under the service key of the options. A contact resolver or message
	/// composer registered before this call replaces the default one.
	/// </para>
	/// <para>
	/// The webhook steps also need <see cref="IConnectionSource"/> and <see cref="IConnectionHttpClientProvider"/>, which
	/// <c>AddConnections</c> registers. A webhook connection has the type <c>opsrotaplus-webhook</c> and only admits the
	/// steps of this library, or those its <c>AllowedSteps</c> names.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	public static IWorkflowWorkerBuilder AddOpsRotaPlusSteps(this IWorkflowWorkerBuilder builder, Action<OpsRotaPlusStepsOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		IServiceCollection services = builder.Services;
		services.AddSharedServices(configure);

		services.TryAddTransient<IOpsRotaPlusCoreSteps, OpsRotaPlusCoreSteps>();
		services.TryAddTransient<IOpsRotaPlusEmailNotificationSteps, OpsRotaPlusNotificationSteps>();
		services.TryAddTransient<IOpsRotaPlusSmsNotificationSteps, OpsRotaPlusNotificationSteps>();
		services.TryAddTransient<IOpsRotaPlusSmsStatusSteps, OpsRotaPlusNotificationSteps>();
		services.TryAddTransient<IOpsRotaPlusPhoneCallNotificationSteps, OpsRotaPlusNotificationSteps>();
		services.TryAddTransient<IOpsRotaPlusPushNotificationSteps, OpsRotaPlusNotificationSteps>();
		services.TryAddTransient<IOpsRotaPlusSlackNotificationSteps, OpsRotaPlusChannelSteps>();
		services.TryAddTransient<IOpsRotaPlusTeamsNotificationSteps, OpsRotaPlusChannelSteps>();
		services.TryAddTransient<IOpsRotaPlusWebhookNotificationSteps, OpsRotaPlusChannelSteps>();

		return builder
			.AddAnnotatedStepsFromInterface<IOpsRotaPlusCoreSteps>()
			.AddAnnotatedStepsFromInterface<IOpsRotaPlusEmailNotificationSteps>()
			.AddAnnotatedStepsFromInterface<IOpsRotaPlusSmsNotificationSteps>()
			.AddAnnotatedStepsFromInterface<IOpsRotaPlusSmsStatusSteps>()
			.AddAnnotatedStepsFromInterface<IOpsRotaPlusPhoneCallNotificationSteps>()
			.AddAnnotatedStepsFromInterface<IOpsRotaPlusPushNotificationSteps>()
			.AddAnnotatedStepsFromInterface<IOpsRotaPlusSlackNotificationSteps>()
			.AddAnnotatedStepsFromInterface<IOpsRotaPlusTeamsNotificationSteps>()
			.AddAnnotatedStepsFromInterface<IOpsRotaPlusWebhookNotificationSteps>();
	}

	/// <summary>
	/// Adds the escalation workflow and its steps.
	/// </summary>
	/// <param name="builder">The worker builder.</param>
	/// <returns>The <paramref name="builder"/>.</returns>
	/// <remarks>
	/// <para>
	/// The options are those of <see cref="AddOpsRotaPlusSteps"/>, or what the host configures. The host registers
	/// <see cref="IOpsRotaPlusDataOperations"/>, <see cref="IOpsRotaPlusAlertStore"/>, <see cref="IOpsRotaPlusSlaStore"/> and
	/// the notification services as for that method. An <see cref="IOpsRotaPlusAlertDeadlineSource"/> is optional.
	/// </para>
	/// <para>
	/// The host fails to start without a fallback group and fallback channel, unless
	/// <see cref="OpsRotaPlusStepsOptions.AllowNoFallbackGroup"/> is set, and when a fallback channel has no service.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	public static IWorkflowWorkerBuilder AddOpsRotaPlusEscalationWorkflow(this IWorkflowWorkerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		IServiceCollection services = builder.Services;
		services.AddSharedServices(configure: null);
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<OpsRotaPlusStepsOptions>, OpsRotaPlusEscalationOptionsValidator>());
		services.TryAddSingleton<EscalationSender>();
		services.TryAddTransient<IOpsRotaPlusEscalationSteps, OpsRotaPlusEscalationSteps>();

		return builder
			.AddAnnotatedStepsFromInterface<IOpsRotaPlusEscalationSteps>()
			.AddAnnotatedWorkflowsFrom(typeof(EscalationWorkflow));
	}

	/// <summary>
	/// Adds <see cref="IOpsRotaPlusAlertService"/>, which opens alerts and starts their escalation.
	/// </summary>
	/// <param name="services">The services of the host.</param>
	/// <param name="configure">Sets the options, for a host that does not call <see cref="AddOpsRotaPlusSteps"/>.</param>
	/// <returns>The <paramref name="services"/>.</returns>
	/// <remarks>
	/// The host registers <see cref="IOpsRotaPlusAlertStore"/>, <see cref="IOpsRotaPlusSlaStore"/> and a workflow client. The options of the runs it starts,
	/// such as <see cref="OpsRotaPlusStepsOptions.MaxRepeats"/>, are read here and not by the worker.
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddOpsRotaPlusAlertService(this IServiceCollection services, Action<OpsRotaPlusStepsOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.AddSharedServices(configure);
		services.TryAddTransient<IOpsRotaPlusAlertService, OpsRotaPlusAlertService>();
		return services;
	}

	private static void AddSharedServices(this IServiceCollection services, Action<OpsRotaPlusStepsOptions>? configure)
	{
		services.AddLogging();
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<OpsRotaPlusStepsOptions>, OpsRotaPlusStepsOptionsValidator>());
		OptionsBuilder<OpsRotaPlusStepsOptions> options = services.AddOptions<OpsRotaPlusStepsOptions>().ValidateOnStart();

		if (configure is not null)
		{
			options.Configure(configure);
		}

		// Not TryAdd: another library may guard a type of its own, and a repeated guard changes nothing.
		services.AddSingleton(new GuardedConnectionType(WebhookConnectionSender.CONNECTION_TYPE, ["OpsRotaPlus/"]));

		services.TryAddSingleton<IOpsRotaPlusContactResolver, OpsRotaPlusContactResolver>();
		services.TryAddSingleton<IOpsRotaPlusMessageComposer, OpsRotaPlusMessageComposer>();
		services.TryAddSingleton<WebhookConnectionSender>();
	}
}
