// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Web.WorkflowDemo.Orders;
using GoldBull.Web.WorkflowDemo.Platform;
using GoldBull.Web.WorkflowDemo.Support;
using GoldBull.Workflow.Api.Configuration;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>
/// The workflow demo's entry point. Each <c>#region</c> name says one purpose; a name appears where the services are
/// registered and, where there is something to map, again after <c>Build()</c>.
/// </summary>
internal sealed class Program
{
	[SuppressMessage("Style", "VSTHRD200:Use \"Async\" suffix for async methods", Justification = "Cannot suffix a Main function with Async")]
	private static async Task<int> Main(string[] args)
	{
		try
		{
			RunningDemo demo = await StartAsync(args).ConfigureAwait(false);
			await using (demo.ConfigureAwait(false))
			{
				await demo.WaitForShutdownAsync().ConfigureAwait(false);
			}

			return 0;
		}
		catch (DemoStartupException exception)
		{
			await Console.Error.WriteLineAsync(exception.Message).ConfigureAwait(false);
			return 1;
		}
	}

	/// <summary>Builds the web app that serves the REST API and runs the workers, without starting it.</summary>
	/// <param name="args">The command line, which is a source of configuration.</param>
	/// <param name="seams">
	/// What starts a database and what checks a given one, or <see langword="null"/> for PostgreSQL. The in-memory store uses
	/// neither.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the app. Disposing it removes the database container the demo started.</returns>
	/// <exception cref="DemoStartupException">The demo cannot run with this environment, configuration or database.</exception>
	internal static async Task<WebApplication> BuildApiAppAsync(string[] args, DemoDatabaseSeams? seams = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(args);

		WebApplicationBuilder builder = CreateBuilder(args);

		#region demo-configuration
		DemoOptions demo = DemoOptions.Read(builder.Configuration, builder.Environment);
		// The API's address stays first: it is the one that serves everything.
		builder.WebHost.UseUrls(demo.Chat is null ? [demo.ApiUrl] : [demo.ApiUrl, demo.Chat.Url]);
		#endregion

		#region workflow-database
		// The in-memory store has none.
		DemoDatabase? database = null;
		if (demo.Store == DemoStore.PostgreSql)
		{
			database = await DemoDatabase.OpenAsync(demo.ConnectionString, seams ?? DemoDatabaseSeams.PostgreSql, cancellationToken).ConfigureAwait(false);
			builder.Services.AddSingleton(_ => database);
			builder.Services.AddNpgsqlDataSource(database.ConnectionString);
		}
		#endregion

		#region workflow-store
		foreach (string hub in DemoHubs.All)
		{
			if (demo.Store == DemoStore.InMemory)
			{
				builder.Services.AddInMemoryWorkflowStore(options => options.HubName = hub, serviceKey: hub);
			}
			else
			{
				builder.Services.AddPostgreSqlWorkflowStore(options => options.HubName = hub, serviceKey: hub);
			}
		}
		#endregion

		#region workflow-client
		foreach (string hub in DemoHubs.All)
		{
			builder.Services.AddWorkflowClient(serviceKey: hub);
		}
		#endregion

		#region workflow-worker
		builder.Services.AddOrderSteps();
		builder.Services.AddWorkflowWorker(OrdersHubRegistration.Register, serviceKey: DemoHubs.ORDERS);
		builder.Services.AddSupportSteps();
		bool rabbitMq = DemoRabbitMq.IsConfigured(builder.Configuration);
		builder.Services.AddWorkflowWorker(
			worker =>
			{
				SupportHubRegistration.Register(worker);
				if (rabbitMq)
				{
					worker.AddRabbitMqSteps();
				}
			},
			serviceKey: DemoHubs.SUPPORT);
		builder.Services.AddPlatformSteps();
		builder.Services.AddWorkflowWorker(PlatformHubRegistration.Register, serviceKey: DemoHubs.PLATFORM);
		#endregion

		#region workflow-terraform
		// Off unless a terraform or tofu program is configured: then a plan, approve, apply workflow on the platform hub.
		if (DemoTerraform.Read(builder.Configuration) is { } terraform)
		{
			terraform.Configure(builder.Services);
			builder.Services.AddWorkflowWorker(DemoTerraform.Register, serviceKey: DemoHubs.PLATFORM);
			builder.Services.AddWorkflowApprovalGate(
				static provider => new DemoApprovalGate(provider.GetRequiredService<ILogger<DemoApprovalGate>>()), serviceKey: DemoHubs.PLATFORM);
		}
		#endregion

		#region workflow-approvals
		builder.Services.AddSingleton<IWorkflowApprovalAuthorizer, DemoApprovalAuthorizer>();
		builder.Services.AddSingleton<IWorkflowApprovalUserResolver, DemoApprovalUserResolver>();
		builder.Services.AddWorkflowApprovalGate(
			provider => provider.WithChatCards(new DemoApprovalGate(provider.GetRequiredService<ILogger<DemoApprovalGate>>()), demo.Chat),
			serviceKey: DemoHubs.ORDERS);
		// Off unless Demo:Chat names Slack or Teams: then the cards of the gate above, and decisions from them.
		if (demo.Chat is not null)
		{
			builder.AddDemoChatApprovals(demo.Chat);
		}
		#endregion

		#region workflow-schedules
		// One scheduler per hub, after the workers that create the hubs.
		foreach (string hub in DemoHubs.All)
		{
			builder.Services.AddWorkflowScheduler(serviceKey: hub);
		}
		#endregion

		#region workflow-maintenance
		foreach (string hub in DemoHubs.All)
		{
			builder.Services.AddWorkflowStoreMaintenance(serviceKey: hub);
		}
		#endregion

		#region workflow-api
		// Written out here rather than bound: the screens' app reads a section of the same name from the same files. No
		// sign-in and no API keys: the demo is for one person on one machine.
		builder.Services.AddWorkflowApi(
			new WorkflowApiOptions
			{
				TaskHubs = DemoHubs.All.ToDictionary(static hub => hub, static hub => new TaskHubOptions { HubName = hub }, StringComparer.OrdinalIgnoreCase),
				Authentication = new WorkflowApiAuthenticationOptions { DisableAuthorization = true },
				EnableAdmin = true,
				EnableApprovals = true,
				EnableSchedules = true,
				EnableLimits = true,
				// So that the screens can start a run for tenant-a or tenant-b. A real host sets the key itself.
				AllowCallerFairnessKey = true,
				Webhooks = DemoWebhooks.Create(),
			},
			builder.Environment);
		#endregion

		#region workflow-webhooks
		// Reads the webhook's secret, a value for development in appsettings.json.
		builder.Services.AddConnectionSecrets();
		#endregion

		#region workflow-messaging
		// Off unless Connections:rabbitmq is there: then a consumer that onboards customers, and the publish step above.
		if (rabbitMq)
		{
			builder.AddDemoRabbitMq();
		}
		#endregion

		#region workflow-observability
		string? otlpEndpoint = builder.Configuration["Observability:OtlpEndpoint"];
		builder.Services.AddWorkflowObservability(observability =>
		{
			observability.ServiceName = "GoldBull.Web.WorkflowDemo";
			observability.OtlpEndpoint = string.IsNullOrWhiteSpace(otlpEndpoint) ? null : new Uri(otlpEndpoint);
		});
		#endregion

		#region workflow-health
		IHealthChecksBuilder healthChecks = builder.Services.AddHealthChecks();
		foreach (string hub in DemoHubs.All)
		{
			healthChecks.AddWorkflowStoreHealthCheck($"workflow-store:{hub}", serviceKey: hub);
			healthChecks.AddWorkflowWorkerHealthCheck($"workflow-worker:{hub}", serviceKey: hub);
		}
		#endregion

		#region workflow-demo-seed
		// After the workers, which create their hubs when they start.
		if (demo.Seed)
		{
			builder.Services.AddHostedService<DemoSeeder>();
		}
		#endregion

		WebApplication app = builder.Build();

		#region workflow-database
		if (database is null)
		{
			DemoLog.StoreInMemory(app.Logger);
		}
		else
		{
			// Resolved first, so that the app disposes it last: the container goes after everything that used it.
			_ = app.Services.GetRequiredService<DemoDatabase>();
			if (database.IsContainer)
			{
				DemoLog.DatabaseInContainer(app.Logger);
			}
			else
			{
				DemoLog.DatabaseGiven(app.Logger);
			}
		}
		#endregion

		#region workflow-api
		app.UseDemoOriginCheck();
		app.MapWorkflowApi();
		app.MapWorkflowAdminApi();
		#endregion

		#region workflow-approvals
		app.MapWorkflowApprovalApi();
		if (demo.Chat is not null)
		{
			app.UseDemoChatListener();
			app.MapWorkflowChatApprovalApi();
		}
		#endregion

		#region workflow-schedules
		app.MapWorkflowScheduleApi();
		#endregion

		#region workflow-limits
		app.MapWorkflowLimitApi();
		#endregion

		#region workflow-webhooks
		app.MapWorkflowWebhookApi();
		#endregion

		#region workflow-health
		app.MapHealthChecks("/health");
		#endregion

		return app;
	}

	/// <summary>Builds the web app that serves the screens, without starting it.</summary>
	/// <param name="args">The command line, which is a source of configuration.</param>
	/// <param name="apiAddress">Where the API app listens.</param>
	/// <param name="dashboardsDatabase">
	/// The database the dashboards are kept in, with their schema applied; <see langword="null"/> for screens without dashboards.
	/// </param>
	/// <returns>The app.</returns>
	/// <exception cref="DemoStartupException">The demo cannot run with this environment or configuration.</exception>
	internal static WebApplication BuildUiApp(string[] args, Uri apiAddress, string? dashboardsDatabase = null)
	{
		ArgumentNullException.ThrowIfNull(args);
		ArgumentNullException.ThrowIfNull(apiAddress);

		WebApplicationBuilder builder = CreateBuilder(args);

		#region demo-configuration
		DemoOptions demo = DemoOptions.Read(builder.Configuration, builder.Environment);
		builder.WebHost.UseUrls(demo.UiUrl);

		// Added last, so that nothing the two apps share, a file or a variable, can point the screens elsewhere.
		builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
		{
			["WorkflowApi:BaseAddress"] = apiAddress.AbsoluteUri,
			["WorkflowUi:DefaultTaskHub"] = DemoHubs.ORDERS,
			["Authentication:Mode"] = "Development",
			["Ui:RenderMode"] = "Server",
		});
		#endregion

		#region workflow-ui
		builder.Services.AddUiShell(static options =>
		{
			options.ProductName = "Workflow demo";
			options.StartPage = "hubs";
		});
		// Everybody is one fixed user; the mode is refused outside Development.
		builder.AddUiShellServer("Authentication");
		builder.Services.AddWorkflowUi(builder.Configuration);
		builder.Services.AddWorkflowApprovalsUi();
		#endregion

		#region demo-dashboards
		if (dashboardsDatabase is not null)
		{
			builder.Services.AddNpgsqlDataSource(dashboardsDatabase);
			builder.AddDashboardsServer();
			builder.Services.AddPostgreSqlDashboardStore(static options => options.Tenant = "demo");
			builder.Services.AddDashboardsUi();
			// The workflow data of the dashboards, read with the credential of the user like the workflow screens.
			builder.Services.AddWorkflowDashboards();
			// After the store's check of the schema, which is registered above.
			builder.Services.AddHostedService<DemoDashboardSeeder>();
		}
		#endregion

		WebApplication app = builder.Build();

		#region workflow-ui
		app.Services.VerifyUiHost();
		app.UseDemoOriginCheck();
		// No HTTPS redirection: the two apps speak plain HTTP to each other over loopback.
		app.MapUiShellServer<ShellDocument>();
		#endregion

		return app;
	}

	/// <summary>Builds and starts the demo.</summary>
	/// <param name="args">The command line, which is a source of configuration.</param>
	/// <param name="seams">What starts a database and what checks a given one, or <see langword="null"/> for PostgreSQL.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the running demo, which the caller disposes.</returns>
	/// <exception cref="DemoStartupException">The demo cannot run with this environment, configuration or database.</exception>
	internal static async Task<RunningDemo> StartAsync(string[] args, DemoDatabaseSeams? seams = null, CancellationToken cancellationToken = default)
	{
		WebApplication api = await BuildApiAppAsync(args, seams, cancellationToken).ConfigureAwait(false);
		try
		{
			await api.StartAsync(cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			await api.DisposeAsync().ConfigureAwait(false);
			throw;
		}

		WebApplication? ui = null;
		try
		{
			// The demo applies the dashboards schema to the container it starts, and runs no script against a database it is given.
			string? dashboards = api.Services.GetService<DemoDatabase>() is { IsContainer: true } database ? database.ConnectionString : null;
			ui = BuildUiApp(args, new Uri(api.Urls.First()), dashboards);
			await ui.StartAsync(cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			if (ui is not null)
			{
				await ui.DisposeAsync().ConfigureAwait(false);
			}

			await api.StopAsync(CancellationToken.None).ConfigureAwait(false);
			await api.DisposeAsync().ConfigureAwait(false);
			throw;
		}

		RunningDemo demo = new(api, ui);
		string screens = demo.UiAddress.AbsoluteUri;
		string rest = demo.ApiAddress.AbsoluteUri;
		DemoLog.Ready(ui.Logger, screens, rest);
		if (api.Urls.Count > 1)
		{
			string callbacks = api.Urls.Last();
			DemoLog.ChatReady(ui.Logger, callbacks);
		}

		return demo;
	}

	// Named after this assembly and rooted beside it, whoever the process's entry point is: the tests build the apps too.
	private static WebApplicationBuilder CreateBuilder(string[] args) => WebApplication.CreateBuilder(new WebApplicationOptions
	{
		Args = args,
		ApplicationName = typeof(Program).Assembly.GetName().Name,
		ContentRootPath = AppContext.BaseDirectory,
	});
}
