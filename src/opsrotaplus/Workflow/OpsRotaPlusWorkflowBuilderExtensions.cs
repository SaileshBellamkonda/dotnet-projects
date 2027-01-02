// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;
using GoldBull.OpsRotaPlus.Workflow.Escalation;
using GoldBull.OpsRotaPlus.Workflow.HandOver;
using GoldBull.OpsRotaPlus.Workflow.Intake;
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
	/// Adds the escalation workflow and the workflow that tells people about an override, with their steps.
	/// </summary>
	/// <param name="builder">The worker builder.</param>
	/// <returns>The <paramref name="builder"/>.</returns>
	/// <remarks>
	/// <para>
	/// The options are those of <see cref="AddOpsRotaPlusSteps"/>, or what the host configures. The host registers
	/// <see cref="IOpsRotaPlusDataOperations"/>, <see cref="IOpsRotaPlusAlertStore"/>, <see cref="IOpsRotaPlusSlaStore"/> and
	/// the notification services as for that method. An <see cref="IOpsRotaPlusAlertDeadlineSource"/> is optional.
	/// The notice of an override also needs <see cref="IOpsRotaPlusOverrideStore"/>.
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
		services.TryAddTransient<IOpsRotaPlusHandOverSteps, OpsRotaPlusHandOverSteps>();

		return builder
			.AddAnnotatedStepsFromInterface<IOpsRotaPlusEscalationSteps>()
			.AddAnnotatedStepsFromInterface<IOpsRotaPlusHandOverSteps>()
			.AddAnnotatedWorkflowsFrom(typeof(EscalationWorkflow))
			.AddAnnotatedWorkflowsFrom(typeof(HandOverWorkflow));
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
		services.TryAddTransient<IOpsRotaPlusHandOverNotifier, OpsRotaPlusHandOverNotifier>();
		return services;
	}

	/// <summary>
	/// Adds the intake workflow <c>OpsRotaPlus/IntakeAlert</c>, which turns a webhook delivery into alerts, and its steps.
	/// </summary>
	/// <param name="builder">The worker builder.</param>
	/// <param name="configure">Sets the sources by hook name; wrong values stop the host at start.</param>
	/// <returns>The <paramref name="builder"/>.</returns>
	/// <remarks>
	/// <para>
	/// The host also calls <see cref="AddOpsRotaPlusSteps"/> and <see cref="AddOpsRotaPlusEscalationWorkflow"/>, which run
	/// what the intake opens, and registers <see cref="IOpsRotaPlusDataOperations"/>, <see cref="IOpsRotaPlusAlertStore"/>,
	/// <see cref="IOpsRotaPlusAlertIntakeStore"/>, <see cref="IOpsRotaPlusSlaStore"/> and a workflow client.
	/// <see cref="IOpsRotaPlusAlertService"/> is added here.
	/// </para>
	/// <para>
	/// A delivery that cannot be applied opens an alert in <see cref="OpsRotaPlusIntakeOptions.FailureAssignmentGroupId"/>.
	/// Its dedup key is <c>intake:{hook}:{reason}:{yyyy-MM-dd}</c> with the UTC day of the failure, so there is at most one
	/// for a hook and reason on a day, and an earlier one that is still unresolved does not take in today's failures.
	/// Without one it is only logged, so the start fails when it is not set, unless
	/// <see cref="OpsRotaPlusStepsOptions.AllowNoFallbackGroup"/> is set.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	public static IWorkflowWorkerBuilder AddOpsRotaPlusAlertIntake(this IWorkflowWorkerBuilder builder, Action<OpsRotaPlusIntakeOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		IServiceCollection services = builder.Services;
		services.AddOpsRotaPlusAlertService();
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<OpsRotaPlusIntakeOptions>, OpsRotaPlusIntakeOptionsValidator>());
		services.AddOptions<OpsRotaPlusIntakeOptions>().Configure(configure).ValidateOnStart();
		services.TryAddTransient<IOpsRotaPlusIntakeSteps, OpsRotaPlusIntakeSteps>();

		return builder
			.AddAnnotatedStepsFromInterface<IOpsRotaPlusIntakeSteps>()
			.AddAnnotatedWorkflowsFrom(typeof(IntakeWorkflow));
	}

	/// <summary>
	/// Puts a single use acknowledge link into pages, in place of the default message composer.
	/// </summary>
	/// <param name="builder">The worker builder.</param>
	/// <param name="configure">Sets the public address and the channels; wrong values stop the host at start.</param>
	/// <returns>The <paramref name="builder"/>.</returns>
	/// <remarks>
	/// <para>
	/// The host registers <see cref="IOpsRotaPlusAcknowledgeTokenStore"/>. A link goes to one user by e-mail, SMS or push,
	/// and on the channels of <see cref="OpsRotaPlusAcknowledgeLinkOptions.AcknowledgeLinkChannels"/>, while the alert is not
	/// acknowledged. It works once, for 24 hours. The store holds only the hash of its token.
	/// </para>
	/// <para>
	/// The call replaces whatever message composer is registered at this point, so a host with a composer of its own does not
	/// call it. It may come before or after the other calls of this class.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	public static IWorkflowWorkerBuilder AddOpsRotaPlusAcknowledgeLinks(this IWorkflowWorkerBuilder builder, Action<OpsRotaPlusAcknowledgeLinkOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		IServiceCollection services = builder.Services;
		services.AddLogging();
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<OpsRotaPlusAcknowledgeLinkOptions>, OpsRotaPlusAcknowledgeLinkOptionsValidator>());
		services.AddOptions<OpsRotaPlusAcknowledgeLinkOptions>().Configure(configure).ValidateOnStart();
		services.Replace(ServiceDescriptor.Singleton<IOpsRotaPlusMessageComposer, AcknowledgeLinkComposer>());

		return builder;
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
