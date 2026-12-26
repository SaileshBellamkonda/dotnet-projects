// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;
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
		services.AddLogging();
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<OpsRotaPlusStepsOptions>, OpsRotaPlusStepsOptionsValidator>());
		services.AddOptions<OpsRotaPlusStepsOptions>().Configure(configure).ValidateOnStart();

		// Not TryAdd: another library may guard a type of its own, and a repeated guard changes nothing.
		services.AddSingleton(new GuardedConnectionType(WebhookConnectionSender.CONNECTION_TYPE, ["OpsRotaPlus/"]));

		services.TryAddSingleton<IOpsRotaPlusContactResolver, OpsRotaPlusContactResolver>();
		services.TryAddSingleton<IOpsRotaPlusMessageComposer, OpsRotaPlusMessageComposer>();
		services.TryAddSingleton<WebhookConnectionSender>();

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
}
