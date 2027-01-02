// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Components;
using GoldBull.Workflow.Ui.Live;
using GoldBull.Workflow.Ui.Options;
using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Adds the workflow screens to a Blazor host.
/// </summary>
public static class WorkflowUiServiceCollectionExtensions
{
	private const string API_SECTION_NAME = WorkflowApiClientOptions.SECTION_NAME;

	/// <summary>
	/// Adds the workflow module: its pages and navigation entries, its permissions, its options and the clients of the
	/// workflow API.
	/// </summary>
	/// <param name="services">The service collection to add to.</param>
	/// <param name="configuration">
	/// The configuration of the host. <c>WorkflowUi</c> binds <see cref="WorkflowUiOptions"/>. <c>WorkflowApi:BaseAddress</c>
	/// is the address of the API as the server reaches it, required outside the browser; <c>WorkflowApi:Scopes</c>
	/// (separated by spaces) and <c>WorkflowApi:Resource</c> are what a token for the API has to carry, for an identity
	/// provider that issues one per API. <c>WorkflowApi:RequestTimeout</c> binds <see cref="WorkflowApiClientOptions.RequestTimeout"/>:
	/// how long a screen waits for the API to answer, 30 seconds by default; <c>WorkflowApi:LongRequestTimeout</c> binds
	/// <see cref="WorkflowApiClientOptions.LongRequestTimeout"/>, which the operations that run long on the server wait for
	/// instead, 10 minutes by default.
	/// </param>
	/// <param name="configure">Sets options in code after the configuration was bound, or <see langword="null"/>.</param>
	/// <returns><paramref name="services"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The base path or the base address is not usable.</exception>
	/// <exception cref="InvalidOperationException">
	/// <c>WorkflowApi:BaseAddress</c> is missing outside the browser, or the module was already added. A
	/// <c>WorkflowApi:RequestTimeout</c> or <c>WorkflowApi:LongRequestTimeout</c> that is not accepted fails when the host starts.
	/// </exception>
	/// <remarks>
	/// <para>
	/// Call it on the server and, when pages run in the browser, in the browser project too. In the browser the calls go
	/// through the host's forwarder, see <c>AddUiBrowserSignIn</c>.
	/// </para>
	/// <para>
	/// Saved filters and the choice of how screens are kept up to date are kept through <see cref="IUiPreferenceStore"/>.
	/// The module adds the kit's store of the browser only where none is registered, so a host's own store wins.
	/// </para>
	/// <para>
	/// Every call to the API, on the server and in the browser alike, is limited by <see cref="WorkflowApiTimeoutHandler"/>:
	/// an API that does not answer in time fails the call with an <see cref="HttpRequestException"/> whose inner exception is
	/// a <see cref="WorkflowApiTimeoutException"/>, which a screen shows as an error that says how long it waited, with a way
	/// to try again, and the events stream of a live view is left alone. The inbox of <c>AddWorkflowApprovalsUi</c> shares the limit.
	/// </para>
	/// <para>
	/// A host supplies the rest, which <c>VerifyUiHost</c> checks in part: an authentication state, cascaded to the pages,
	/// with a signed-in user; an <see cref="IApiCredentialProvider"/> for calls to the API; the Lumeo services, overlay and toast
	/// providers, style sheets and script; <c>_content/GoldBull.Ui/ui.css</c> and the module's
	/// style sheet <see cref="WorkflowUiModule.STYLE_SHEET"/>; and the module assemblies for the router, see
	/// <see cref="UiModuleAssemblies"/>. A host built with <c>AddUiShell</c> and <c>AddUiShellServer</c> has all of that.
	/// The package's README lists it for a host of its own.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// builder.Services.AddUiShell(o => o.StartPage = "hubs");
	/// builder.AddUiShellServer("Authentication");
	/// builder.Services.AddWorkflowUi(builder.Configuration);
	/// </code>
	/// </example>
	public static IServiceCollection AddWorkflowUi(this IServiceCollection services, IConfiguration configuration, Action<WorkflowUiOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configuration);

		IConfigurationSection section = configuration.GetSection(WorkflowUiOptions.SECTION_NAME);
		OptionsBuilder<WorkflowUiOptions> options = services.AddOptions<WorkflowUiOptions>().Bind(section);

		if (configure is not null)
		{
			options.Configure(configure);
		}

		options
			.Validate(
				static workflow => !string.IsNullOrWhiteSpace(workflow.DefaultTaskHub),
				$"{WorkflowUiOptions.SECTION_NAME}:{nameof(WorkflowUiOptions.DefaultTaskHub)} is required.")
			.Validate(
				static workflow => string.IsNullOrWhiteSpace(workflow.DefaultTaskHub) || WorkflowHubName.IsValid(workflow.DefaultTaskHub),
				$"{WorkflowUiOptions.SECTION_NAME}:{nameof(WorkflowUiOptions.DefaultTaskHub)} must be a task hub name: 1 to {WorkflowHubName.MAXIMUM_LENGTH} characters, not '.' or '..', without '/', '\\' or control characters.")
			.Validate(
				static workflow => WorkflowUiUrls.IsBasePath(workflow.BasePath),
				$"{WorkflowUiOptions.SECTION_NAME}:{nameof(WorkflowUiOptions.BasePath)} must be a relative path without query or fragment.")
			.ValidateOnStart();

		// The navigation is registered now, so the path it points below is read now as well.
		WorkflowUiOptions registered = new();
		section.Bind(registered);
		configure?.Invoke(registered);

		// The base is fixed here, like the routes of the module, so the one instance serves the module and every component.
		// A configuration that sets the hub to nothing binds null; the options check refuses that when the host starts.
		WorkflowUiUrls urls = new(registered.BasePath, registered.DefaultTaskHub ?? string.Empty);
		services.AddUiModule(CreateModule(urls));
		services.AddSingleton(urls);
		services.TryAddSingleton(TimeProvider.System);
		services.TryAddScoped<WorkflowHubSelection>();
		services.TryAddScoped<WorkflowHubAccess>();
		services.TryAddScoped<InstanceListReturn>();
		services.TryAddScoped<WorkflowTrail>();
		services.TryAddScoped<ConnectorDraft>();
		services.TryAddScoped<WorkflowPermissionProvider>();
		services.AddScoped<IUiPermissionProvider>(static provider => provider.GetRequiredService<WorkflowPermissionProvider>());
		services.AddScoped<IUiNavLinkResolver>(static provider => new WorkflowNavLinkResolver(
			WorkflowUiModule.ID,
			provider.GetRequiredService<WorkflowUiUrls>(),
			provider.GetRequiredService<WorkflowHubSelection>(),
			provider.GetRequiredService<NavigationManager>()));

		// One per circuit or browser application, so that a tab holds one events stream whatever its screens do. A host or a
		// test that registers its own service first keeps it.
		services.TryAddScoped<IWorkflowLiveService>(static provider => new WorkflowLiveService(
			provider.GetRequiredService<IWorkflowApiClient>(),
			provider.GetRequiredService<WorkflowPermissionProvider>(),
			provider.GetRequiredService<WorkflowHubSelection>(),
			provider.GetRequiredService<IJSRuntime>(),
			provider.GetRequiredService<IUiPreferenceStore>(),
			provider.GetService<TimeProvider>() ?? TimeProvider.System,
			provider.GetService<UiSessionState>(),
			provider.GetService<AuthenticationStateProvider>(),
			provider.GetService<ILoggerFactory>()?.CreateLogger<WorkflowLiveService>()));

		// The section that names the API also says how long a screen waits for it. A value that is not accepted stops the host
		// at start, not on the first screen.
		services.AddOptions<WorkflowApiClientOptions>()
			.Bind(configuration.GetSection(API_SECTION_NAME))
			.ValidateOnStart();

		// One named client serves every client of the API, so the limit is added once: to the clients that share it below, and
		// to the inbox that registers itself later.
		UiDownstreamApi api = DescribeApi(configuration);
		services.AddUiApiClient<IWorkflowApiClient>(api, static (client, _) => WorkflowApiClientFactory.Create(client))
			.AddWorkflowApiRequestTimeout();

		// The administration screens call the same API with the same credential; it refuses what the user may not do.
		services.AddUiApiClient<IWorkflowAdminApiClient>(api, static (client, _) => WorkflowApiClientFactory.CreateAdmin(client));

		// The schedule routes are apart from the main client, as a host maps them apart.
		services.AddUiApiClient<IWorkflowScheduleApiClient>(api, static (client, _) => WorkflowApiClientFactory.CreateSchedules(client));

		// So are the limit and fairness routes.
		services.AddUiApiClient<IWorkflowLimitApiClient>(api, static (client, _) => WorkflowApiClientFactory.CreateLimits(client));

		// So are the connector routes.
		services.AddUiApiClient<IWorkflowConnectorApiClient>(api, static (client, _) => WorkflowApiClientFactory.CreateConnectors(client));

		return services;
	}

	private static UiDownstreamApi DescribeApi(IConfiguration configuration)
	{
		IConfigurationSection section = configuration.GetSection(API_SECTION_NAME);
		string? address = section["BaseAddress"];

		// A browser calls its host, which knows where the API is.
		if (string.IsNullOrWhiteSpace(address) && !OperatingSystem.IsBrowser())
		{
			throw new InvalidOperationException($"{API_SECTION_NAME}:BaseAddress is required.");
		}

		return new UiDownstreamApi(WorkflowUiModule.API_NAME)
		{
			ServerBaseAddress = string.IsNullOrWhiteSpace(address) ? null : new Uri(address),
			Scopes = section["Scopes"]?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [],
			Resource = section["Resource"],
		};
	}

	private static UiModule CreateModule(WorkflowUiUrls urls)
	{
		// The entries lead to the default hub. Without a usable one (the options check stops such a host at start) they lead to
		// the entry address, which finds a hub itself.
		WorkflowHubUrls? hub = urls.DefaultTaskHub.Length == 0 ? null : urls.ForHub(urls.DefaultTaskHub);

		return new UiModule(WorkflowUiModule.ID, UiRouteAssemblies.Build("GoldBull.Workflow.Ui.Routes", WorkflowPageRoutes.For(urls.BasePath)))
		{
			RoutePrefixes = urls.BasePath.Length == 0 ? [] : [urls.BasePath],
			NavGroups =
			[
				new UiNavGroup(WorkflowUiModule.NAV_GROUP_ID, "Workflow"),
				new UiNavGroup(WorkflowUiModule.ADMIN_NAV_GROUP_ID, "Workflow administration", 10),
			],
			HeaderItems = [new UiHeaderItem(typeof(WorkflowHubSwitcher), 0)],
			NavItems =
			[
				// Every other screen lives below the dashboard's address, so only that address is the dashboard.
				new UiNavItem("Dashboard", hub?.Dashboard ?? urls.Dashboard)
				{
					Icon = UiIcons.DASHBOARD,
					GroupId = WorkflowUiModule.NAV_GROUP_ID,
					Order = 0,
					MatchExact = true,
					RequiredPermission = WorkflowUiPermissions.HUB,
				},
				new UiNavItem("Instances", hub?.Instances ?? urls.Dashboard)
				{
					Icon = UiIcons.INSTANCES,
					GroupId = WorkflowUiModule.NAV_GROUP_ID,
					Order = 10,
					RequiredPermission = WorkflowUiPermissions.INSTANCES,
				},
				new UiNavItem("Runs", hub?.Runs ?? urls.Dashboard)
				{
					Icon = UiIcons.RUNS,
					GroupId = WorkflowUiModule.NAV_GROUP_ID,
					Order = 15,
					RequiredPermission = WorkflowUiPermissions.RUNS,
				},
				new UiNavItem("Entities", hub?.Entities ?? urls.Dashboard)
				{
					Icon = UiIcons.ENTITIES,
					GroupId = WorkflowUiModule.NAV_GROUP_ID,
					Order = 20,
					RequiredPermission = WorkflowUiPermissions.ENTITIES,
				},
				new UiNavItem("Schedules", hub?.Schedules ?? urls.Dashboard)
				{
					Icon = UiIcons.NODE_TIMER,
					GroupId = WorkflowUiModule.NAV_GROUP_ID,
					Order = 22,
					RequiredPermission = WorkflowUiPermissions.SCHEDULES,
				},
				new UiNavItem("Connectors", hub?.Connectors ?? urls.Dashboard)
				{
					Icon = UiIcons.NODE_STEP,
					GroupId = WorkflowUiModule.NAV_GROUP_ID,
					Order = 23,
					RequiredPermission = WorkflowUiPermissions.CONNECTORS,
				},
				new UiNavItem("Workers", hub?.Workers ?? urls.Dashboard)
				{
					Icon = UiIcons.WORKERS,
					GroupId = WorkflowUiModule.NAV_GROUP_ID,
					Order = 25,
					RequiredPermission = WorkflowUiPermissions.WORKERS,
				},
				new UiNavItem("Limits", hub?.Limits ?? urls.Dashboard)
				{
					Icon = UiIcons.NODE_WAITING,
					GroupId = WorkflowUiModule.NAV_GROUP_ID,
					Order = 27,
					RequiredPermission = WorkflowUiPermissions.LIMITS,
				},
				new UiNavItem("Task hubs", urls.AdminHubs)
				{
					Icon = UiIcons.TASK_HUBS,
					GroupId = WorkflowUiModule.ADMIN_NAV_GROUP_ID,
					Order = 0,
					RequiredPermission = WorkflowUiPermissions.ADMIN_HUBS,
				},
				new UiNavItem("API keys", urls.AdminKeys)
				{
					Icon = UiIcons.API_KEYS,
					GroupId = WorkflowUiModule.ADMIN_NAV_GROUP_ID,
					Order = 10,
					RequiredPermission = WorkflowUiPermissions.ADMIN_KEYS,
				},
				new UiNavItem("Maintenance", urls.AdminMaintenance)
				{
					Icon = UiIcons.MAINTENANCE,
					GroupId = WorkflowUiModule.ADMIN_NAV_GROUP_ID,
					Order = 20,
					RequiredPermission = WorkflowUiPermissions.ADMIN_MAINTENANCE,
				},
			],
			// What no navigation entry leads to; a shell with a command palette offers these besides the entries.
			Commands =
			[
				new UiCommand("Start workflow", hub?.Start ?? urls.Dashboard)
				{
					Category = "Workflow",
					Icon = UiIcons.START,
					Keywords = ["new", "create", "run"],
					RequiredPermissions = [WorkflowApiPolicyNames.WORKFLOWS_CREATE],
				},
				new UiCommand("Show running instances", hub?.InstancesWithStatus("Running") ?? urls.Dashboard)
				{
					Category = "Workflow",
					Icon = UiIcons.FILTER,
					RequiredPermissions = [WorkflowUiPermissions.INSTANCES],
				},
				new UiCommand("Show failed instances", hub?.InstancesWithStatus("Failed") ?? urls.Dashboard)
				{
					Category = "Workflow",
					Icon = UiIcons.FILTER,
					Keywords = ["errors"],
					RequiredPermissions = [WorkflowUiPermissions.INSTANCES],
				},
				new UiCommand("Clean up entities", hub?.EntityCleanup ?? urls.Dashboard)
				{
					Category = "Workflow",
					Icon = UiIcons.CLEAN_UP,
					Keywords = ["locks", "empty", "delete"],
					RequiredPermissions = [WorkflowApiPolicyNames.ENTITIES_CLEAN],
				},
			],
			StyleSheets = [WorkflowUiModule.STYLE_SHEET],
		};
	}
}
