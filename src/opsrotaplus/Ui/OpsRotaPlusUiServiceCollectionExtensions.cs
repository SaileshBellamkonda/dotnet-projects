// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.OpsRotaPlus.Ui.Services;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.OpsRotaPlus.Ui;

/// <summary>Adds the OpsRotaPlus screens to a Blazor host.</summary>
public static class OpsRotaPlusUiServiceCollectionExtensions
{
	/// <summary>Adds the UI module, its permissions and the client of the API the screens call.</summary>
	/// <param name="services">The service collection to add to.</param>
	/// <param name="configuration">
	/// The configuration. The section <c>OpsRotaPlusApi</c> holds <c>BaseAddress</c>, and <c>Scopes</c> or <c>Resource</c> where
	/// the identity provider needs them.
	/// </param>
	/// <returns>The same <paramref name="services"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when a server host names no address of the API.</exception>
	/// <remarks>
	/// The host registers an authorization policy for each name in <c>OpsRotaPlusApiPolicyNames</c>: the screens ask those
	/// policies what to offer, and the API enforces its own.
	/// </remarks>
	public static IServiceCollection AddOpsRotaPlusUi(this IServiceCollection services, IConfiguration configuration)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configuration);

		IConfigurationSection section = configuration.GetSection(OpsRotaPlusUiModule.API_SECTION);
		string? address = section["BaseAddress"];

		// A browser calls its host, which knows where the API is.
		if (string.IsNullOrWhiteSpace(address) && !OperatingSystem.IsBrowser())
		{
			throw new InvalidOperationException($"{OpsRotaPlusUiModule.API_SECTION}:BaseAddress is required.");
		}

		services.AddUiModule(CreateModule());
		services.TryAddSingleton(TimeProvider.System);
		services.TryAddScoped<OpsRotaPlusPermissionProvider>();
		services.AddScoped<IUiPermissionProvider>(static provider => provider.GetRequiredService<OpsRotaPlusPermissionProvider>());

		UiDownstreamApi api = new(OpsRotaPlusUiModule.API_NAME)
		{
			ServerBaseAddress = string.IsNullOrWhiteSpace(address) ? null : new Uri(address),
			Scopes = section["Scopes"]?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [],
			Resource = section["Resource"],
		};
		services.AddUiApiClient<IOpsRotaPlusApiClient>(api, static (client, _) => OpsRotaPlusApiClientFactory.Create(client));

		return services;
	}

	private static UiModule CreateModule() => new(OpsRotaPlusUiModule.ID, typeof(OpsRotaPlusUiModule).Assembly)
	{
		RoutePrefixes = [OpsRotaPlusUiModule.ON_CALL_PATH],
		NavGroups = [new UiNavGroup(OpsRotaPlusUiModule.NAV_GROUP_ID, "OpsRotaPlus")],
		NavItems =
		[
			// The alerts live below the address of this screen, so only that address is this one.
			new UiNavItem("On call", OpsRotaPlusUiModule.ON_CALL_PATH)
			{
				Icon = UiIcons.ACTIVE,
				GroupId = OpsRotaPlusUiModule.NAV_GROUP_ID,
				Order = 0,
				MatchExact = true,
				RequiredPermission = OpsRotaPlusApiPolicyNames.READ,
			},
			new UiNavItem("Alerts", OpsRotaPlusUiModule.ALERTS_PATH)
			{
				Icon = UiIcons.FAILURE,
				GroupId = OpsRotaPlusUiModule.NAV_GROUP_ID,
				Order = 10,
				RequiredPermission = OpsRotaPlusApiPolicyNames.READ,
			},
			new UiNavItem("Schedule", OpsRotaPlusUiModule.SCHEDULE_PATH)
			{
				Icon = UiIcons.NODE_TIMER,
				GroupId = OpsRotaPlusUiModule.NAV_GROUP_ID,
				Order = 20,
				RequiredPermission = OpsRotaPlusApiPolicyNames.READ,
			},
			new UiNavItem("Escalation levels", OpsRotaPlusUiModule.ESCALATION_LEVELS_PATH)
			{
				Icon = UiIcons.SORT_ASCENDING,
				GroupId = OpsRotaPlusUiModule.NAV_GROUP_ID,
				Order = 30,
				RequiredPermission = OpsRotaPlusApiPolicyNames.READ,
			},
			new UiNavItem("SLA targets", OpsRotaPlusUiModule.SLA_TARGETS_PATH)
			{
				Icon = UiIcons.NODE_TIMED_OUT,
				GroupId = OpsRotaPlusUiModule.NAV_GROUP_ID,
				Order = 40,
				RequiredPermission = OpsRotaPlusApiPolicyNames.READ,
			},
			new UiNavItem("Automation rules", OpsRotaPlusUiModule.AUTOMATION_RULES_PATH)
			{
				Icon = UiIcons.NODE_STEP,
				GroupId = OpsRotaPlusUiModule.NAV_GROUP_ID,
				Order = 50,
				RequiredPermission = OpsRotaPlusApiPolicyNames.ADMIN,
			},
			new UiNavItem("People", OpsRotaPlusUiModule.PEOPLE_PATH)
			{
				Icon = UiIcons.ACCOUNT,
				GroupId = OpsRotaPlusUiModule.NAV_GROUP_ID,
				Order = 60,
				RequiredPermission = OpsRotaPlusApiPolicyNames.READ,
			},
			new UiNavItem("Calendar feeds", OpsRotaPlusUiModule.CALENDAR_FEEDS_PATH)
			{
				Icon = UiIcons.LIVE_ON,
				GroupId = OpsRotaPlusUiModule.NAV_GROUP_ID,
				Order = 70,
				RequiredPermission = OpsRotaPlusApiPolicyNames.READ,
			},
		],
		StyleSheets = [OpsRotaPlusUiModule.STYLE_SHEET],
	};
}
