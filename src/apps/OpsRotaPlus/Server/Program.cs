// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.OpsRotaPlus.Server.Internal;
using GoldBull.Connections;
using GoldBull.OpsRotaPlus.Api;
using GoldBull.OpsRotaPlus.Store;
using GoldBull.OpsRotaPlus.Workflow;
using GoldBull.Workflow;
using GoldBull.Workflow.Api;
using GoldBull.Workflow.Api.Configuration;
using GoldBull.Workflow.Store;

using Microsoft.AspNetCore.Authentication.JwtBearer;

using Npgsql;

namespace GoldBull.Apps.OpsRotaPlus.Server;

/// <summary>
/// The on-call service, exposed so <c>WebApplicationFactory&lt;Program&gt;</c> can host it in tests: the OpsRotaPlus API,
/// the screens, the webhook receiver, the worker that escalates and pages, and the notification adapters of the settings.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "WebApplicationFactory<Program> needs to name this type from the test assembly.")]
public sealed class Program
{
	private const string ROTA_DATA_SOURCE = "opsrotaplus";

	private const string WORKFLOW_DATA_SOURCE = "workflow";

	[SuppressMessage("Style", "VSTHRD200:Use \"Async\" suffix for async methods", Justification = "Cannot suffix a Main function with Async")]
	private static async Task Main(string[] args)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
		ConfigurationManager configuration = builder.Configuration;
		IServiceCollection services = builder.Services;

		(string authority, string audience) = HostSettings.ReadAuthentication(configuration);
		bool screens = HostSettings.ReadScreens(configuration);
		string taskHub = configuration[$"{HostSettings.SECTION}:TaskHub"] is { Length: > 0 } hub ? hub : "default";
		WorkflowApiOptions workflowApi = HostSettings.ReadWorkflowApi(configuration, taskHub, authority, audience);

		SecretSettings secrets = new(configuration);
		await using (secrets.ConfigureAwait(false))
		{
			string rota = await HostSettings.ReadConnectionStringAsync(configuration, secrets, "OpsRotaPlus").ConfigureAwait(false);
			string workflow = await HostSettings.ReadConnectionStringAsync(configuration, secrets, "Workflow", rota).ConfigureAwait(false);
			services.AddNpgsqlDataSource(rota, serviceKey: ROTA_DATA_SOURCE);
			services.AddNpgsqlDataSource(workflow, serviceKey: WORKFLOW_DATA_SOURCE);
			await services.AddNotificationAdaptersAsync(configuration, secrets).ConfigureAwait(false);
			if (screens)
			{
				await HostScreens.ResolveClientSecretAsync(configuration, secrets).ConfigureAwait(false);
			}

			await HookSafety.CheckAsync(workflowApi, configuration, secrets, builder.Environment.IsDevelopment()).ConfigureAwait(false);
		}

		services.AddTokenSafeLogging();
		services.AddConnections(configuration);
		services.AddOpsRotaPlusPostgreSQL(npgsqlDataSourceServiceKey: ROTA_DATA_SOURCE);

		services.AddPostgreSqlWorkflowStore(store => store.HubName = taskHub, npgsqlDataSourceServiceKey: WORKFLOW_DATA_SOURCE);
		services.AddWorkflowClient();

		// The webhook receiver finds the store and client of a hook by the name of its task hub.
		services.AddKeyedSingleton<IWorkflowStore>(taskHub, static (provider, _) => provider.GetRequiredService<IWorkflowStore>());
		services.AddWorkflowClient(serviceKey: taskHub);

		services.AddWorkflowWorker(worker => worker
			.AddOpsRotaPlusSteps(options => configuration.GetSection($"{HostSettings.SECTION}:Escalation").Bind(options))
			.AddOpsRotaPlusEscalationWorkflow()
			.AddOpsRotaPlusAlertIntake(options => configuration.GetSection($"{HostSettings.SECTION}:Intake").Bind(options))
			.AddOpsRotaPlusAcknowledgeLinks(options => configuration.GetSection($"{HostSettings.SECTION}:AcknowledgeLinks").Bind(options)));

		services.AddWorkflowApi(workflowApi, builder.Environment);

		// The workflow API picks its API key scheme by header; this host accepts the tokens of the issuer and nothing else.
		services.AddOpsRotaPlusApi(configuration.GetSection($"{HostSettings.SECTION}:Api").Get<OpsRotaPlusApiOptions>());

		// After the API, so that the default scheme set here is the one that stays.
		if (screens)
		{
			builder.AddHostScreens(workflowApi.RoutePrefix);
		}
		else
		{
			services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme);
		}

		services.AddWorkflowStoreMaintenance(HostRetention.Configure);
		services.AddWebhookRateLimit(workflowApi.RoutePrefix, configuration.GetValue($"{HostSettings.SECTION}:WebhookRequestsPerAddressPerMinute", 600));

		services.AddHealthChecks()
			.AddWorkflowStoreHealthCheck("workflow")
			.AddOpsRotaPlusHealthChecks("opsrotaplus", ROTA_DATA_SOURCE)
			.AddCheck<FallbackGroupHealthCheck>("fallback-group");

		WebApplication app = builder.Build();

		app.UseTokenSafeTraces();
		app.UseNamedProxies(configuration);
		app.UseExceptionHandler();
		app.UseStatusCodePages();
		app.UseHttpsRedirection();
		app.UseRateLimiter();

		if (screens)
		{
			app.MapHostScreens();
		}
		else
		{
			app.UseAuthentication();
			app.UseAuthorization();
		}

		// Bearer tokens only: a browser sends a sign-in cookie with a request that another site makes it send.
		RouteGroupBuilder api = app.MapGroup(string.Empty);
		api.RequireAuthorization(new Microsoft.AspNetCore.Authorization.AuthorizeAttribute { AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme });
		api.MapOpsRotaPlusApi();
		app.MapWorkflowWebhookApi();
		app.MapHealthChecks("/health").AllowAnonymous();

		await app.RunAsync().ConfigureAwait(false);
	}
}
