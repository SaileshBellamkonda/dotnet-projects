// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Registers the workflow REST API's services.
/// </summary>
/// <remarks>
/// <strong>Registers no storage provider.</strong> A library cannot select one without dragging its package into
/// every consumer, so a host must register an <c>IWorkflowStore</c> — and, for the control endpoints, an
/// <c>IWorkflowClient</c> — per configured <see cref="WorkflowApiOptions.TaskHubs"/> entry, keyed by the hub's
/// route segment, before calling <see cref="WorkflowApiEndpointRouteBuilderExtensions.MapWorkflowApi"/>. See
/// <c>samples/Web/WorkflowApi</c> for a host that does so against PostgreSQL.
/// </remarks>
public static partial class WorkflowApiServiceCollectionExtensions
{
	/// <summary>The name of the CORS policy the control and admin planes and the approval routes require when origins are configured.</summary>
	/// <remarks>
	/// Named rather than the default policy, so it reaches only the routes that ask for it -- never the store plane,
	/// and never a host's own endpoints.
	/// </remarks>
	internal const string CORS_POLICY_NAME = "GoldBull.Workflow.Api";

	/// <summary>The route segment of the hub list, which therefore cannot name a task hub.</summary>
	/// <remarks>A literal segment wins over <c>{taskHub}</c>, so a hub of this name would have its discovery document hidden.</remarks>
	internal const string HUBS_ROUTE_SEGMENT = "hubs";

	/// <summary>The longest <see cref="WorkflowApiOptions.EventHeartbeatInterval"/> the API accepts.</summary>
	/// <remarks>A heartbeat has to come well within the 100 seconds after which a forwarder cuts a connection that carries nothing.</remarks>
	internal static readonly TimeSpan MaxEventHeartbeatInterval = TimeSpan.FromSeconds(60);

	/// <summary>
	/// Adds the workflow REST API's services: JSON options, problem details, the OpenAPI document,
	/// authentication/authorization, and — when origins are configured — the CORS policy.
	/// </summary>
	/// <param name="services">The service collection to configure.</param>
	/// <param name="options">
	/// The API's bound options. A host must bind this itself — typically from the <c>WorkflowApi</c> configuration
	/// section, before <c>Build()</c> — because <see cref="WorkflowApiOptions.TaskHubs"/> also decides which
	/// storage providers the host registers, and that registration has to happen before <c>Build()</c> too.
	/// </param>
	/// <param name="environment">The host environment, used to confine the authorization bypass to Development.</param>
	/// <returns><paramref name="services"/>, for chaining.</returns>
	/// <remarks>
	/// With <see cref="WorkflowApiOptions.EnableStore"/>, the host also admits the waiting steps of every configured hub
	/// (<see cref="WorkflowServiceCollectionExtensions.AddWorkflowLimitBackstop"/>), since remote workers cannot. The host
	/// then has to register an <see cref="IWorkflowStore"/> keyed by each hub name.
	/// </remarks>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="services"/>, <paramref name="options"/>, or <paramref name="environment"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// A task hub is named <c>hubs</c>, <see cref="WorkflowApiCorsOptions.AllowedOrigins"/> contains <c>*</c>,
	/// <see cref="WorkflowApiOptions.EventHeartbeatInterval"/> is not above zero and at most 60 seconds, or the
	/// authentication settings are invalid, or a webhook of <see cref="WorkflowApiOptions.Webhooks"/> is invalid. A webhook whose
	/// scheme is unknown, or a host with webhooks and no connection services, fails at start instead.
	/// </exception>
	public static IServiceCollection AddWorkflowApi(
		this IServiceCollection services,
		WorkflowApiOptions options,
		IHostEnvironment environment)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(environment);

		if (options.TaskHubs.Keys.FirstOrDefault(static name => string.Equals(name, HUBS_ROUTE_SEGMENT, StringComparison.OrdinalIgnoreCase)) is { } reserved)
		{
			throw new InvalidOperationException(
				$"{WorkflowApiOptions.SECTION_NAME}:TaskHubs:{reserved} cannot be used: '{HUBS_ROUTE_SEGMENT}' is the route of the hub list. Rename the task hub.");
		}

		if (options.EventHeartbeatInterval <= TimeSpan.Zero || options.EventHeartbeatInterval > MaxEventHeartbeatInterval)
		{
			throw new InvalidOperationException(
				$"{WorkflowApiOptions.SECTION_NAME}:EventHeartbeatInterval must be above zero and at most {MaxEventHeartbeatInterval.TotalSeconds.ToString(CultureInfo.InvariantCulture)} seconds, "
				+ $"but is {options.EventHeartbeatInterval.ToString("c", CultureInfo.InvariantCulture)}: the events streams must carry something well within the time after which a forwarder cuts a quiet connection.");
		}

		WebhookOptionsValidator.Validate(options);

		services.AddSingleton(options);
		services.AddSingleton<WorkflowApiPlanes>();

		if (options.EnableStore)
		{
			foreach (string taskHub in options.TaskHubs.Keys)
			{
				services.AddWorkflowLimitBackstop(taskHub);
			}
		}

		services.TryAddSingleton<ConnectorStepNames>();

		// Around the whole pipeline, so that a connector request refused before its handler runs is logged too.
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IStartupFilter, ConnectorAuditStartupFilter>());
		services.TryAddSingleton(static provider => new WebhookHooks(
			provider.GetRequiredService<WorkflowApiOptions>(),
			provider.GetServices<IWorkflowWebhookSignatureScheme>(),
			provider.GetService<IConnectionSecrets>()));

		if (options.Webhooks.Count > 0)
		{
			services.TryAddSingleton<IValidateOptions<WebhookStartOptions>, WebhookStartCheck>();
			services.AddOptions<WebhookStartOptions>().ValidateOnStart();
		}

		// The routes below read their route values from the raw request target: the router leaves an encoded slash encoded,
		// which makes an id "a/b" and the literal id "a%2Fb" indistinguishable. See RawRouteValuesPolicy.
		services.TryAddEnumerable(ServiceDescriptor.Singleton<MatcherPolicy, RawRouteValuesPolicy>());

		// Enums serialize as strings so the OpenAPI document emits `enum: [...]` rather than bare integers. Every
		// client generator handles the string form well; the integer form produces unnamed constants in three
		// languages at once.
		services.ConfigureHttpJsonOptions(json =>
		{
			json.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
			json.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
			json.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
		});

		services.AddProblemDetails();
		services.AddOpenApi("v1");
		services.AddWorkflowApiSecurity(options, environment);

		if (options.Cors.AllowedOrigins.Count > 0)
		{
			// WithOrigins reads "*" as every origin, which would turn a list of who may call into no restriction at all.
			if (options.Cors.AllowedOrigins.Any(static origin => string.Equals(origin.Trim(), "*", StringComparison.Ordinal)))
			{
				throw new InvalidOperationException(
					$"{WorkflowApiOptions.SECTION_NAME}:Cors:AllowedOrigins must not contain '*': it would let a page on any origin call "
					+ "the control and admin planes. List each origin exactly.");
			}

			// Bearer tokens travel in a header the page sets itself, so no AllowCredentials: cookies never cross. Any
			// method is allowed because the method list is no boundary here -- the origin list and each endpoint's own
			// policy are -- and an unlisted one would have the browser refuse every DELETE.
			services.AddCors(cors => cors.AddPolicy(CORS_POLICY_NAME, policy => policy
				.WithOrigins([.. options.Cors.AllowedOrigins])
				.WithHeaders("Authorization", "Content-Type")
				.AllowAnyMethod()
				.WithExposedHeaders("X-Total-Count", "Location", "X-Next-Sequence")));
		}

		return services;
	}

	/// <summary>
	/// Takes approval groups from the caller's claims: registers an <see cref="IWorkflowApprovalAuthorizer"/> for which
	/// each claim of one type names one group the caller may read and decide.
	/// </summary>
	/// <param name="services">The service collection to configure.</param>
	/// <param name="claimType">The claim type that names a group, spelled as the issuer spells it.</param>
	/// <returns><paramref name="services"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="claimType"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <remarks>
	/// Optional, and never registered implicitly: with no authorizer every caller is in no approval group. The groups are
	/// the same in every task hub the caller may reach. A caller without the claim, an API key included, is in no group,
	/// so a service that reads approvals needs a token carrying it or an authorizer of the host's own.
	/// </remarks>
	public static IServiceCollection AddWorkflowApprovalClaimAuthorizer(this IServiceCollection services, string claimType)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentException.ThrowIfNullOrWhiteSpace(claimType);

		return services.AddSingleton<IWorkflowApprovalAuthorizer>(new ClaimWorkflowApprovalAuthorizer(claimType));
	}

	/// <summary>
	/// Takes the workflow names a caller may see from its claims: registers an <see cref="IWorkflowNameAuthorizer"/> for
	/// which each claim of one type is one name pattern.
	/// </summary>
	/// <param name="services">The service collection to configure.</param>
	/// <param name="claimType">The claim type that holds a pattern, spelled as the issuer spells it.</param>
	/// <returns><paramref name="services"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="claimType"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <remarks>
	/// Optional, and never registered implicitly: with no authorizer every caller sees every name. Once registered, a caller
	/// without the claim sees no name, and a value is one whole pattern, never split on spaces. A caller that authenticated
	/// with an API key gets the names of its key instead.
	/// </remarks>
	public static IServiceCollection AddWorkflowNameClaimAuthorizer(this IServiceCollection services, string claimType)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentException.ThrowIfNullOrWhiteSpace(claimType);

		return services.AddSingleton<IWorkflowNameAuthorizer>(new ClaimWorkflowNameAuthorizer(claimType));
	}
}
