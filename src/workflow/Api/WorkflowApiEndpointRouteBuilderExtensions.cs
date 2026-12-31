// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Maps the workflow REST API's middleware and endpoints.
/// </summary>
public static partial class WorkflowApiEndpointRouteBuilderExtensions
{
	/// <summary>The problem type of a <c>404</c> for a write that found its hub deleted.</summary>
	private const string HUB_NOT_FOUND_PROBLEM_TYPE = "urn:goldbull:workflow:hub-not-found";

	/// <summary>
	/// Maps the workflow REST API: exception handling, opt-in CORS, authentication/authorization, the OpenAPI
	/// document, the hub list, and every workflow and entity endpoint.
	/// </summary>
	/// <param name="app">The built application to map onto.</param>
	/// <returns><paramref name="app"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="app"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <strong>Call after <c>Build()</c> and after every task hub's store (and client) is registered.</strong> A
	/// storage provider must be registered before <see cref="Microsoft.Extensions.Hosting.IHost.StartAsync"/>, not
	/// before this call specifically — but the <see cref="WorkflowApiOptions"/> this method resolves from DI is the
	/// same instance <c>AddWorkflowApi</c> registered, so the host's own provider-selection loop and this method
	/// necessarily agree on which task hubs exist. See <c>samples/Web/WorkflowApi</c> for the full sequence.
	/// <para>
	/// Middleware order is load-bearing: exception handling and status code pages, then CORS (only when
	/// <see cref="WorkflowApiCorsOptions.AllowedOrigins"/> names an origin), then authentication (skipped only when the
	/// development bypass is active), then authorization, then the OpenAPI document, then the routes. CORS comes ahead
	/// of authentication because a browser's preflight carries no credential, and because a refused request still has
	/// to carry the CORS headers for the page to be able to read the refusal.
	/// </para>
	/// <para>
	/// <strong>It adds middleware to the whole application, not only to its own routes</strong>: <c>UseExceptionHandler</c>,
	/// <c>UseStatusCodePages</c>, <c>UseCors</c> (with an allowed origin), <c>UseAuthentication</c> (unless authorization is
	/// disabled) and <c>UseAuthorization</c>. A host with endpoints of its own gets them too.
	/// </para>
	/// <para>
	/// <strong>The OpenAPI document is served without a credential by default</strong>: it describes the operations and their
	/// shapes and carries no data, and generated clients and tools fetch it anonymously.
	/// <see cref="WorkflowApiAuthenticationOptions.RequireAuthorizationForOpenApi"/> serves it only to a caller who passes the
	/// hub list's policy.
	/// </para>
	/// </remarks>
	public static WebApplication MapWorkflowApi(this WebApplication app)
	{
		ArgumentNullException.ThrowIfNull(app);

		WorkflowApiOptions apiOptions = app.Services.GetRequiredService<WorkflowApiOptions>();

		// The default status code (500) is overridden for BadHttpRequestException: minimal-API model binding
		// throws it — with its own accurate StatusCode, usually 400 — for a malformed or incomplete request body,
		// e.g. JSON missing a `required` property. Without this selector, UseExceptionHandler() ignores that
		// StatusCode and reports every unhandled exception, including the caller's own bad input, as a 500.
		app.UseExceptionHandler(new ExceptionHandlerOptions
		{
			StatusCodeSelector = static exception => exception is BadHttpRequestException badRequest
				? badRequest.StatusCode
				: StatusCodes.Status500InternalServerError,
		});
		app.UseStatusCodePages();

		if (apiOptions.Cors.AllowedOrigins.Count > 0)
		{
			// No policy argument and no default policy: only an endpoint that names the policy gets CORS headers.
			app.UseCors();
		}

		if (!apiOptions.Authentication.DisableAuthorization)
		{
			app.UseAuthentication();
		}

		app.UseAuthorization();

		IEndpointConventionBuilder openApi = app.MapOpenApi();
		if (apiOptions.Authentication.RequireAuthorizationForOpenApi)
		{
			openApi.RequireAuthorization(WorkflowApiPolicies.HUBS_LIST);
		}

		// Outside every route group, and the document holds no instance data.
		openApi.WithNameTreatment(WorkflowNameTreatment.NoInstanceData);

		app.MapHubList(apiOptions);

		// Every group below carries the marker that makes RawRouteValuesPolicy read its route values from the raw request target;
		// a route added to a group is covered without anyone remembering to ask.
		RouteGroupBuilder api = app
			.MapGroup($"{apiOptions.RoutePrefix.TrimEnd('/')}/{{taskHub}}")
			.WithTags("Workflow")
			.WithMetadata(RawRouteValuesMarker.Instance)
			// Declared once on the group rather than per endpoint: every operation here is secured, so both codes are
			// reachable everywhere, and a per-endpoint declaration is one more thing a new endpoint can forget.
			.ProducesProblem(StatusCodes.Status401Unauthorized)
			.ProducesProblem(StatusCodes.Status403Forbidden)
			.WithNameGate();

		api.AllowConfiguredOrigins(apiOptions);
		api.AnswerDeletedHubAsNotFound();

		api.MapGet("/", async Task<Results<Ok<EntrypointResponse>, NotFound>> (HttpContext http, string taskHub, IAuthorizationPolicyProvider policyProvider, IPolicyEvaluator policyEvaluator, WorkflowApiPlanes planes) =>
				{
					if (http.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) is not { } store)
					{
						return TypedResults.NotFound();
					}

					// One evaluation per policy, against the real caller, so this reports what the caller may actually
					// do rather than what the deployment supports in general - see EntrypointResponse.Authorized.
					Dictionary<string, bool> authorized = new(StringComparer.Ordinal);
					foreach (string policy in WorkflowApiPolicies.All)
					{
						authorized[policy] = await IsAuthorizedAsync(http, policy, policyProvider, policyEvaluator).ConfigureAwait(false);
					}

					// Publishing that the deployment has not enabled is refused to everyone, so the screens are not told otherwise.
					authorized[WorkflowApiPolicies.CONNECTORS_PUBLISH] &= !planes.ConnectorsMapped
						|| http.RequestServices.GetRequiredService<WorkflowApiOptions>() is { EnableConnectors: true, EnableConnectorPublishing: true };

					// The store, admin and limit planes and the entity call are refused to a caller restricted to some names, so the
					// screens are told they are not available rather than offering what answers 403. The entity call needs
					// entities.signal and workflows.create, which stay reported: other routes use them.
					bool restricted = await http.GetRestrictedPatternsAsync(taskHub, http.RequestAborted).ConfigureAwait(false) is not null;
					if (restricted)
					{
						authorized[WorkflowApiPolicies.STORE] = false;
						authorized[WorkflowApiPolicies.ADMIN] = false;
						authorized[WorkflowApiPolicies.LIMITS_READ] = false;
						authorized[WorkflowApiPolicies.LIMITS_MANAGE] = false;
					}

					return TypedResults.Ok(new EntrypointResponse
					{
						TaskHub = taskHub,
						// Probed against the store this hub actually resolved, not asserted from configuration. A deployment
						// whose provider lacks a facet reports it as absent rather than failing the first request that needs it.
						Features = new Dictionary<string, bool>(StringComparer.Ordinal)
						{
							[WorkflowApiFeatures.WORKFLOW_QUERY] = store is IWorkflowStateStore,
							[WorkflowApiFeatures.WORKFLOW_PURGE] = store is IWorkflowStateStore,
							[WorkflowApiFeatures.ENTITY_QUERY] = store is IWorkflowEntityStore,
							[WorkflowApiFeatures.WORKFLOW_TREND] = store is IWorkflowInsightsStore,
							[WorkflowApiFeatures.WORKFLOW_RUNS] = store is IWorkflowInsightsStore,
							[WorkflowApiFeatures.WORKFLOW_CHILDREN] = store is IWorkflowInsightsStore,
							[WorkflowApiFeatures.ENTITY_COUNT] = store is IWorkflowEntityStore and IWorkflowInsightsStore,
							// A server that predates it would ignore the ids and delete every entity that qualifies.
							[WorkflowApiFeatures.ENTITY_CLEANUP_BY_ID] = store is IWorkflowEntityStore,
							// Listing, counting and reading by id are the state facet's. Trend and runs additionally need the insights
							// facet, which their own features report. A server that predates it reports no such key.
							[WorkflowApiFeatures.WORKFLOW_HIDDEN] = store is IWorkflowStateStore,
							[WorkflowApiFeatures.WORKFLOW_FAIRNESS_KEY] = http.RequestServices.GetRequiredService<WorkflowApiOptions>().AllowCallerFairnessKey,
							// Paging falls back to slicing here and the summary is cut here, so reading state is all it takes.
							[WorkflowApiFeatures.WORKFLOW_HISTORY_SUMMARY] = store is IWorkflowStateStore,
							// Computed here from the instance's state and history.
							[WorkflowApiFeatures.WORKFLOW_PENDING] = store is IWorkflowStateStore,
							// The route answers either way, with the states unknown where this is false. The HTTP store learns
							// whether its server can read the queue only on reading, so it reports that it can.
							[WorkflowApiFeatures.WORKFLOW_STEP_STATES] = store is IWorkflowStepQueueStore,
							// The HTTP store learns whether its server keeps logs only on reading, so it reports that it does.
							[WorkflowApiFeatures.WORKFLOW_LOGS] = store is IWorkflowLogStore,
							// Unlike the facets above, suspend/resume/raiseEvent route through MapControl, which only
							// needs the always-registered IWorkflowClient - never an optional store facet - so this
							// is unconditionally supported once the hub itself resolves, not runtime-probed.
							[WorkflowApiFeatures.WORKFLOW_SUSPEND_RESUME] = true,
							// Both read the instance's state before they send or start anything.
							[WorkflowApiFeatures.WORKFLOW_BULK_CONTROL] = store is IWorkflowStateStore,
							[WorkflowApiFeatures.WORKFLOW_RESTART] = store is IWorkflowStateStore,
							// The store has to revive a finished instance for the request. The HTTP store learns whether its
							// server can only on sending, so it reports that it does.
							[WorkflowApiFeatures.WORKFLOW_RERUN] = store.CanReviveForRerun,
							// Client-only, like suspend/resume: the signal carries what the store needs to create the entity.
							[WorkflowApiFeatures.ENTITY_SIGNAL] = true,
							// Read from the configuration, so it is there whatever this hub's store can do.
							[WorkflowApiFeatures.HUB_LIST] = true,
							[WorkflowApiFeatures.ADMIN] = planes.AdminMapped,
							[WorkflowApiFeatures.ADMIN_API_KEYS] = planes.AdminMapped && http.RequestServices.GetService<IWorkflowApiKeyStore>() is not null,
							[WorkflowApiFeatures.ADMIN_MAINTENANCE] = planes.AdminMapped && store is IWorkflowStoreMaintenance,
							[WorkflowApiFeatures.APPROVALS] = planes.ApprovalsMapped && store is IWorkflowApprovalStore,
							[WorkflowApiFeatures.SCHEDULES] = planes.SchedulesMapped && store is IWorkflowScheduleStore,
							[WorkflowApiFeatures.LIMITS] = planes.LimitsMapped && store is IWorkflowLimitStore,
							[WorkflowApiFeatures.CONNECTORS] = planes.ConnectorsMapped && store is IWorkflowConnectorStore,
							// The HTTP store learns whether its server keeps a registry only on reading, so it reports that it does.
							[WorkflowApiFeatures.WORKER_LIST] = store is IWorkflowWorkerRegistry,
							[WorkflowApiFeatures.DEFINITION_LIST] = store is IWorkflowWorkerRegistry,
							// A call asks the registry for a worker that runs it, so the registry is what makes it possible.
							[WorkflowApiFeatures.ENTITY_CALL] = !restricted && store is IWorkflowWorkerRegistry,
							// The HTTP store learns whether its server can follow changes only on watching, so it reports that it can.
							[WorkflowApiFeatures.WORKFLOW_EVENTS] = store is IWorkflowChangeFeed,
						},
						Authorized = authorized,
					});
				})
			.WithName("Entrypoint")
			.WithSummary("Describes the endpoints, features, and per-caller permissions available for a task hub.")
			.WithNameTreatment(WorkflowNameTreatment.NoInstanceData)
			.RequireAuthorization(WorkflowApiPolicies.DISCOVERY_READ);

		api.MapWorkflowEndpoints();

		return app;
	}

	/// <summary>
	/// Maps the store-plane endpoints: the complete engine-facing <c>IWorkflowStore</c> wire protocol a remote
	/// store client (an <c>HttpWorkflowStore</c>) implements against. Mapped independently of
	/// <see cref="MapWorkflowApi"/> — a host that only wants the control plane never calls this.
	/// </summary>
	/// <param name="app">The built application to map onto.</param>
	/// <returns><paramref name="app"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="app"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <strong>Call after <see cref="MapWorkflowApi"/>, or otherwise after authentication/authorization middleware
	/// is already registered.</strong> This method only maps routes onto the <c>{taskHub}</c>-scoped group — it
	/// does not call <c>UseAuthentication</c>/<c>UseAuthorization</c> itself, the same way <see cref="MapWorkflowApi"/>
	/// assumes the store for each task hub is already registered rather than registering it here. See
	/// <c>samples/Web/WorkflowApi/Program.cs</c> for where this is called from, config-gated, alongside
	/// <see cref="MapWorkflowApi"/>.
	/// <para>
	/// It relies on <see cref="MapWorkflowApi"/> having run first for the exception handling and status code pages as well:
	/// without it, a failed request is answered the way the host's own pipeline answers one.
	/// </para>
	/// </remarks>
	public static WebApplication MapWorkflowStoreApi(this WebApplication app)
	{
		ArgumentNullException.ThrowIfNull(app);

		WorkflowApiOptions apiOptions = app.Services.GetRequiredService<WorkflowApiOptions>();

		RouteGroupBuilder store = app
			.MapGroup($"{apiOptions.RoutePrefix.TrimEnd('/')}/{{taskHub}}")
			.WithTags("WorkflowStore")
			.WithMetadata(RawRouteValuesMarker.Instance)
			.ProducesProblem(StatusCodes.Status401Unauthorized)
			.ProducesProblem(StatusCodes.Status403Forbidden)
			.WithNameGate();

		store.AnswerDeletedHubAsNotFound();
		store.MapWorkflowStoreEndpoints();

		return app;
	}

	/// <summary>
	/// Maps the admin-plane endpoints: hub creation and deletion for a caller — typically a remote
	/// <c>IWorkflowStore</c> client — with no local access to the backing system. Mapped independently of
	/// <see cref="MapWorkflowApi"/> and <see cref="MapWorkflowStoreApi"/> — a host that only wants one or two
	/// of the three planes never calls the others.
	/// </summary>
	/// <param name="app">The built application to map onto.</param>
	/// <returns><paramref name="app"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="app"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <strong>Call after <see cref="MapWorkflowApi"/>, or otherwise after authentication/authorization middleware
	/// is already registered.</strong> Same ordering requirement as <see cref="MapWorkflowStoreApi"/>, for the
	/// same reason. When <see cref="WorkflowApiCorsOptions.AllowedOrigins"/> names an origin these routes require the
	/// CORS policy, so a host that does not call <see cref="MapWorkflowApi"/> must add <c>UseCors()</c> itself, ahead
	/// of authentication.
	/// <para>
	/// It relies on <see cref="MapWorkflowApi"/> having run first for the exception handling and status code pages as well.
	/// </para>
	/// </remarks>
	public static WebApplication MapWorkflowAdminApi(this WebApplication app)
	{
		ArgumentNullException.ThrowIfNull(app);

		WorkflowApiOptions apiOptions = app.Services.GetRequiredService<WorkflowApiOptions>();

		RouteGroupBuilder admin = app
			.MapGroup($"{apiOptions.RoutePrefix.TrimEnd('/')}/{{taskHub}}")
			.WithTags("WorkflowAdmin")
			.WithMetadata(RawRouteValuesMarker.Instance)
			.ProducesProblem(StatusCodes.Status401Unauthorized)
			.ProducesProblem(StatusCodes.Status403Forbidden)
			.WithNameGate();

		admin.AllowConfiguredOrigins(apiOptions);
		admin.AnswerDeletedHubAsNotFound();
		admin.MapWorkflowAdminEndpoints();
		app.Services.GetRequiredService<WorkflowApiPlanes>().AdminMapped = true;

		return app;
	}

	/// <summary>
	/// Maps the approval endpoints: listing, reading and deciding the approvals workflows wait for. Opt-in:
	/// without this call the API serves nothing about approvals.
	/// </summary>
	/// <param name="app">The built application to map onto.</param>
	/// <returns><paramref name="app"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="app"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <strong>Call after <see cref="MapWorkflowApi"/>, or otherwise after authentication/authorization middleware
	/// is already registered.</strong> Same ordering requirement as <see cref="MapWorkflowStoreApi"/>, and the same CORS
	/// one as <see cref="MapWorkflowAdminApi"/>. Discovery reports the <c>approvals</c> feature once this has run, for a
	/// hub whose store keeps approvals.
	/// <para>
	/// <strong>Register an <see cref="IWorkflowApprovalAuthorizer"/>.</strong> Each route is limited to the caller's
	/// approval groups, and with no authorizer every caller is in none. Deciding also needs a signed-in user, as
	/// <see cref="IWorkflowApprovalUserResolver"/> judges it. Each task hub needs an <c>IWorkflowApprovalClient</c> keyed
	/// by its route segment, which <c>AddWorkflowClient</c> registers.
	/// </para>
	/// <para>
	/// It relies on <see cref="MapWorkflowApi"/> having run first for the exception handling and status code pages as well.
	/// </para>
	/// </remarks>
	public static WebApplication MapWorkflowApprovalApi(this WebApplication app)
	{
		ArgumentNullException.ThrowIfNull(app);

		WorkflowApiOptions apiOptions = app.Services.GetRequiredService<WorkflowApiOptions>();

		RouteGroupBuilder approvals = app
			.MapGroup($"{apiOptions.RoutePrefix.TrimEnd('/')}/{{taskHub}}")
			.WithTags("WorkflowApprovals")
			.WithMetadata(RawRouteValuesMarker.Instance)
			.ProducesProblem(StatusCodes.Status401Unauthorized)
			.ProducesProblem(StatusCodes.Status403Forbidden)
			.WithNameGate();

		approvals.AllowConfiguredOrigins(apiOptions);
		approvals.MapWorkflowApprovalEndpoints();
		app.Services.GetRequiredService<WorkflowApiPlanes>().ApprovalsMapped = true;

		return app;
	}

	/// <summary>
	/// Maps the schedule endpoints, through which schedules that start workflows are managed. Opt-in: without this call
	/// the API serves nothing about schedules.
	/// </summary>
	/// <param name="app">The built application to map onto.</param>
	/// <returns><paramref name="app"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="app"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <strong>Call after <see cref="MapWorkflowApi"/>, or otherwise after authentication/authorization middleware
	/// is already registered.</strong> Same ordering requirement as <see cref="MapWorkflowStoreApi"/>, and the same CORS
	/// one as <see cref="MapWorkflowAdminApi"/>. Discovery reports the <c>workflow.schedules</c> feature once this has run,
	/// for a hub whose store keeps schedules. Each task hub needs an <c>IWorkflowScheduleClient</c> keyed by its route
	/// segment, which <c>AddWorkflowClient</c> registers.
	/// </remarks>
	public static WebApplication MapWorkflowScheduleApi(this WebApplication app)
	{
		ArgumentNullException.ThrowIfNull(app);

		WorkflowApiOptions apiOptions = app.Services.GetRequiredService<WorkflowApiOptions>();

		RouteGroupBuilder schedules = app
			.MapGroup($"{apiOptions.RoutePrefix.TrimEnd('/')}/{{taskHub}}")
			.WithTags("WorkflowSchedules")
			.WithMetadata(RawRouteValuesMarker.Instance)
			.ProducesProblem(StatusCodes.Status401Unauthorized)
			.ProducesProblem(StatusCodes.Status403Forbidden)
			.WithNameGate();

		schedules.AllowConfiguredOrigins(apiOptions);
		schedules.AnswerDeletedHubAsNotFound();
		schedules.MapWorkflowScheduleEndpoints();
		app.Services.GetRequiredService<WorkflowApiPlanes>().SchedulesMapped = true;

		return app;
	}

	/// <summary>
	/// Maps the limit and fairness endpoints, through which an operator manages the step limits of a task hub and reads
	/// their usage. Opt-in: without this call the API serves nothing about limits.
	/// </summary>
	/// <param name="app">The built application to map onto.</param>
	/// <returns><paramref name="app"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="app"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <strong>Call after <see cref="MapWorkflowApi"/>, or otherwise after authentication/authorization middleware
	/// is already registered.</strong> Same ordering requirement as <see cref="MapWorkflowStoreApi"/>, and the same CORS
	/// one as <see cref="MapWorkflowAdminApi"/>. Discovery reports the <c>workflow.limits</c> feature once this has run,
	/// for a hub whose store enforces limits.
	/// </remarks>
	public static WebApplication MapWorkflowLimitApi(this WebApplication app)
	{
		ArgumentNullException.ThrowIfNull(app);

		WorkflowApiOptions apiOptions = app.Services.GetRequiredService<WorkflowApiOptions>();

		RouteGroupBuilder limits = app
			.MapGroup($"{apiOptions.RoutePrefix.TrimEnd('/')}/{{taskHub}}")
			.WithTags("WorkflowLimits")
			.WithMetadata(RawRouteValuesMarker.Instance)
			.ProducesProblem(StatusCodes.Status401Unauthorized)
			.ProducesProblem(StatusCodes.Status403Forbidden)
			.WithNameGate();

		limits.AllowConfiguredOrigins(apiOptions);
		limits.AnswerDeletedHubAsNotFound();
		limits.MapWorkflowLimitEndpoints();
		app.Services.GetRequiredService<WorkflowApiPlanes>().LimitsMapped = true;

		return app;
	}

	/// <summary>Answers <c>404</c> when a write of any route in the group finds its task hub deleted.</summary>
	/// <param name="group">The group whose routes to cover.</param>
	/// <remarks>
	/// The store refuses such a write with <see cref="HubNotFoundException"/>. Left unhandled it is a <c>500</c>, which a
	/// client reads as a failure worth repeating. The problem type tells this <c>404</c> apart from that of a server that
	/// has no such route.
	/// </remarks>
	private static void AnswerDeletedHubAsNotFound(this RouteGroupBuilder group)
		=> group.AddEndpointFilter(static async (context, next) =>
		{
			try
			{
				return await next(context).ConfigureAwait(false);
			}
			catch (HubNotFoundException exception)
			{
				return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status404NotFound, type: HUB_NOT_FOUND_PROBLEM_TYPE);
			}
		});

	/// <summary>Maps the hub list, the one control-plane route that sits above the task hubs rather than under one.</summary>
	/// <param name="app">The application to map onto.</param>
	/// <param name="apiOptions">The API's options, whose task hubs are what the list reports.</param>
	/// <remarks>
	/// The hub claim is applied here, to each name, because the route has no <c>{taskHub}</c> segment for
	/// <c>HubRequirement</c> to check it against. A caller without the claim is unrestricted and sees every hub.
	/// </remarks>
	private static void MapHubList(this WebApplication app, WorkflowApiOptions apiOptions)
	{
		RouteGroupBuilder deployment = app
			.MapGroup(apiOptions.RoutePrefix.TrimEnd('/'))
			.WithTags("Workflow")
			.ProducesProblem(StatusCodes.Status401Unauthorized)
			.ProducesProblem(StatusCodes.Status403Forbidden)
			.WithNameGate();

		deployment.AllowConfiguredOrigins(apiOptions);

		deployment.MapGet($"/{WorkflowApiServiceCollectionExtensions.HUBS_ROUTE_SEGMENT}", static Ok<TaskHubListResponse> (HttpContext http, WorkflowApiOptions options) =>
				TypedResults.Ok(new TaskHubListResponse
				{
					Hubs =
					[
						.. options.TaskHubs.Keys
							.Where(name => HubRequirement.IsSatisfiedBy(http.User, name))
							.Order(StringComparer.Ordinal)
							.Select(static name => new TaskHubResponse { Name = name }),
					],
				}))
			.WithName("ListHubs")
			.WithSummary("Lists the task hubs this deployment serves that the caller may reach.")
			.WithNameTreatment(WorkflowNameTreatment.NoInstanceData)
			.RequireAuthorization(WorkflowApiPolicies.HUBS_LIST);
	}

	/// <summary>Applies the configured CORS policy to a browser-facing route group.</summary>
	/// <param name="group">A control-plane, admin-plane or approval group. Never the store plane's.</param>
	/// <param name="options">The API's options, whose origin list decides whether there is a policy to require.</param>
	/// <remarks>
	/// Requiring the policy with no origin configured would fail every request: an endpoint carrying CORS metadata
	/// insists on the CORS middleware, which is only added when there is an origin to allow.
	/// </remarks>
	private static void AllowConfiguredOrigins(this RouteGroupBuilder group, WorkflowApiOptions options)
	{
		if (options.Cors.AllowedOrigins.Count > 0)
		{
			group.RequireCors(WorkflowApiServiceCollectionExtensions.CORS_POLICY_NAME);
		}
	}

	/// <summary>Reports whether the current caller would pass one named policy, decided the way a request to an endpoint requiring it is.</summary>
	/// <param name="http">The current request.</param>
	/// <param name="policyName">The policy to evaluate.</param>
	/// <param name="policyProvider">Resolves the policy by name.</param>
	/// <param name="policyEvaluator">The evaluator the authorization middleware itself uses.</param>
	/// <returns>A task completing with whether the caller satisfies the policy.</returns>
	/// <remarks>
	/// <c>IAuthorizationService</c> alone checks a policy's requirements against whoever the default scheme
	/// authenticated and ignores the schemes the policy is pinned to, so a JWT carrying the store scope would be told
	/// it may use the store plane, which refuses it. The evaluator honours the pin, but does so by assigning
	/// <see cref="HttpContext.User"/>, so the caller is put back after each policy. <paramref name="http"/> is passed as
	/// the resource, as the middleware does for a routed request, so <c>HubRequirement</c> can resolve this route's
	/// task hub rather than failing closed on every hub-restricted caller.
	/// </remarks>
	private static async Task<bool> IsAuthorizedAsync(HttpContext http, string policyName, IAuthorizationPolicyProvider policyProvider, IPolicyEvaluator policyEvaluator)
	{
		if (await policyProvider.GetPolicyAsync(policyName).ConfigureAwait(false) is not { } policy)
		{
			return false;
		}

		ClaimsPrincipal caller = http.User;
		try
		{
			AuthenticateResult authentication = await policyEvaluator.AuthenticateAsync(policy, http).ConfigureAwait(false);
			PolicyAuthorizationResult result = await policyEvaluator.AuthorizeAsync(policy, authentication, http, http).ConfigureAwait(false);
			return result.Succeeded;
		}
		finally
		{
			http.User = caller;
		}
	}
}
