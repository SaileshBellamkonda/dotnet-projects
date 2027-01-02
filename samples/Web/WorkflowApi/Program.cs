// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowApi;

/// <summary>
/// The host's entry point, exposed so <c>WebApplicationFactory&lt;Program&gt;</c> can host it in tests.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "WebApplicationFactory<Program> needs to name this type from the test assembly.")]
public sealed class Program
{
	[SuppressMessage("Style", "VSTHRD200:Use \"Async\" suffix for async methods", Justification = "Cannot suffix a Main function with Async")]
	private static async Task Main(string[] args)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

		// Read eagerly, before Build(): the task-hub list below decides which storage providers this host registers, and
		// registration has to happen before Build() too. The API is a library, so this ordering is the host's own
		// responsibility.
		WorkflowApiOptions apiOptions = builder.Configuration
			.GetSection(WorkflowApiOptions.SECTION_NAME)
			.Get<WorkflowApiOptions>() ?? new WorkflowApiOptions();

		builder.Services.AddWorkflowApi(apiOptions, builder.Environment);

		// The API-key failure throttle counts failures per client address, which behind a reverse proxy is the address of the proxy
		// unless this host trusts the forwarded headers of that proxy: add app.UseForwardedHeaders with KnownProxies or KnownNetworks
		// (and no wider trust) in a deployment that sits behind one, or every caller shares one counter.

		// The connector routes answer 501 without these two: one checks a document before it is published, the other drafts one
		// from an OpenAPI document. The routes stay off unless WorkflowApi:EnableConnectors is set, and publishing, importing and
		// testing also need WorkflowApi:EnableConnectorPublishing.
		if (apiOptions.EnableConnectors)
		{
			builder.Services.AddRestConnectorPublishing();
			builder.Services.AddOpenApiConnectorImport();
		}

		// Who may decide which approval is the host's call, and until it makes one nobody may. This host takes the groups
		// from a claim when told which; a bare string, like the telemetry endpoint below.
		string? approvalGroupClaimType = builder.Configuration["Approvals:GroupClaimType"];
		string? demoApprovalGroup = builder.Configuration["Approvals:DemoGroup"];
		if (!string.IsNullOrWhiteSpace(approvalGroupClaimType))
		{
			builder.Services.AddWorkflowApprovalClaimAuthorizer(approvalGroupClaimType);
		}
		else if (!string.IsNullOrWhiteSpace(demoApprovalGroup))
		{
			// For the approval demo only: it puts every caller into the group, so it is refused outside Development.
			if (!builder.Environment.IsDevelopment())
			{
				throw new InvalidOperationException(
					$"Approvals:DemoGroup lets every caller decide and is for the Development environment only; this is '{builder.Environment.EnvironmentName}'.");
			}

			builder.Services.AddSingleton<IWorkflowApprovalAuthorizer>(new DemoApprovalAuthorizer(demoApprovalGroup));
		}

		// Opt-in, not automatic: exporting telemetry somewhere -- and to where -- is a per-deployment choice
		// AddWorkflowApi itself cannot make (same reasoning as its own storage-provider silence). Reading a
		// bare string from configuration rather than binding an options section: this one setting doesn't
		// warrant its own section, and an unset value is the ordinary "no collector configured" case, not a
		// startup error.
		string? otlpEndpoint = builder.Configuration["Observability:OtlpEndpoint"];
		builder.Services.AddWorkflowObservability(observability =>
		{
			observability.ServiceName = "GoldBull.Web.WorkflowApi";
			observability.OtlpEndpoint = string.IsNullOrWhiteSpace(otlpEndpoint) ? null : new Uri(otlpEndpoint);

			// This host chose PostgreSQL (see the loop below), so it adds the matching instrumentation itself --
			// AddWorkflowObservability never does, to stay storage-provider-agnostic.
			observability.ConfigureTracing = tracing => tracing.AddNpgsql();
		});

		IHealthChecksBuilder healthChecks = builder.Services.AddHealthChecks();

		// A webhook reads its secrets by reference, for example secret:env:GITHUB_HOOK.
		if (apiOptions.Webhooks.Count > 0)
		{
			builder.Services.AddConnectionSecrets();
		}

		// One keyed PostgreSQL store per configured task hub. The {taskHub} route segment selects among them, so
		// multi-tenancy costs a keyed registration rather than any new machinery -- AddPostgreSqlWorkflowStore already
		// offers the seam. Provider selection belongs here, in the host, and not in Workflow.Api: a library cannot
		// choose a storage provider without dragging its package into every consumer.
		foreach ((string routeSegment, TaskHubOptions hub) in apiOptions.TaskHubs)
		{
			if (string.IsNullOrWhiteSpace(hub.ConnectionString))
			{
				// Named, and at startup. The config binder cannot enforce a required member, so this is where a missing
				// connection string is caught -- before the hub silently answers every request with a runtime failure.
				throw new InvalidOperationException(
					$"{WorkflowApiOptions.SECTION_NAME}:TaskHubs:{routeSegment}:ConnectionString is required.");
			}

			builder.Services.AddNpgsqlDataSource(hub.ConnectionString, serviceKey: routeSegment);
			builder.Services.AddPostgreSqlWorkflowStore(
				configureOptions: store =>
				{
					store.HubName = hub.HubName ?? routeSegment;
					if (hub.LeaseDuration is { } leaseDuration)
					{
						store.LeaseDuration = leaseDuration;
					}
				},
				serviceKey: routeSegment,
				npgsqlDataSourceServiceKey: routeSegment);
			builder.Services.AddWorkflowClient(serviceKey: routeSegment);
			healthChecks.AddWorkflowStoreHealthCheck($"workflow-store:{routeSegment}", serviceKey: routeSegment);
		}

		// Opt-in: API keys issued at run time (the admin plane's key routes) need one database to keep them in, shared by
		// every hub; any database with the workflow scripts applied will do, a hub's own included. Without it only the
		// statically configured keys authenticate and those routes answer 501. A bare string, like the telemetry endpoint
		// above. The store also needs a pepper, ApiKeyStore:Pepper (32 random bytes or more as base64): take it from a secret
		// source such as the environment variable ApiKeyStore__Pepper, never from a committed settings file, and give every
		// instance the same one. Without it the host does not start.
		string? apiKeyConnectionString = builder.Configuration["ApiKeyStore:ConnectionString"];
		if (!string.IsNullOrWhiteSpace(apiKeyConnectionString))
		{
			// The colon keeps this key apart from the hubs' data sources: a configured hub name cannot contain one.
			const string ApiKeyDataSource = "api-key-store:data-source";
			builder.Services.AddNpgsqlDataSource(apiKeyConnectionString, serviceKey: ApiKeyDataSource);
			builder.Services.AddPostgreSqlApiKeyStore(
				options => builder.Configuration.GetSection("ApiKeyStore").Bind(options),
				ApiKeyDataSource);
		}

		WebApplication app = builder.Build();

		app.MapWorkflowApi();

		// Opt-in: a worker process is a different trust boundary than a browser or service caller, and this
		// sample host has nowhere else to express "also expose the store plane" -- see WorkflowApiOptions.EnableStore.
		if (apiOptions.EnableStore)
		{
			app.MapWorkflowStoreApi();
		}

		// Opt-in for the same reason, and independent of it -- see WorkflowApiOptions.EnableAdmin.
		if (apiOptions.EnableAdmin)
		{
			app.MapWorkflowAdminApi();
		}

		// Opt-in too: without this the API serves nothing about approvals -- see WorkflowApiOptions.EnableApprovals.
		if (apiOptions.EnableApprovals)
		{
			app.MapWorkflowApprovalApi();
		}

		// Opt-in too: without this the API serves nothing about schedules -- see WorkflowApiOptions.EnableSchedules.
		if (apiOptions.EnableSchedules)
		{
			app.MapWorkflowScheduleApi();
		}

		// Opt-in too: without this the API serves nothing about limits. See WorkflowApiOptions.EnableLimits.
		if (apiOptions.EnableLimits)
		{
			app.MapWorkflowLimitApi();
		}

		// Opt-in too: without this the API serves nothing about connectors. See WorkflowApiOptions.EnableConnectors.
		if (apiOptions.EnableConnectors)
		{
			app.MapWorkflowConnectorApi();
		}

		// Opt-in too: the webhook route exists only where a hook is configured (WorkflowApi:Webhooks).
		if (apiOptions.Webhooks.Count > 0)
		{
			app.MapWorkflowWebhookApi();
		}

		app.MapHealthChecks("/health");

		await app.RunAsync().ConfigureAwait(false);
	}
}
