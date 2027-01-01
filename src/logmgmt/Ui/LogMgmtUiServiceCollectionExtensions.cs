// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.LogMgmt.Ui;

/// <summary>Adds the log screens to a user interface.</summary>
public static class LogMgmtUiServiceCollectionExtensions
{
	private const string API_SECTION_NAME = "LogMgmtApi";

	/// <summary>Adds the log module.</summary>
	/// <param name="services">The service collection to add to.</param>
	/// <param name="configuration">
	/// The configuration of the host. <c>LogMgmtApi:BaseAddress</c> is the address of the log API as the server reaches it,
	/// required outside the browser; <c>LogMgmtApi:Scopes</c> (separated by spaces) and <c>LogMgmtApi:Resource</c> are what a
	/// token for it has to carry.
	/// </param>
	/// <returns><paramref name="services"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException"><c>LogMgmtApi:BaseAddress</c> is missing outside the browser, or the module was already added.</exception>
	/// <remarks>
	/// The host supplies an authentication state with a signed-in user, an <see cref="IApiCredentialProvider"/> for calls
	/// to the API, the Lumeo services, providers, style sheets and script, and the module's style sheet
	/// <see cref="LogMgmtUiModule.STYLE_SHEET"/>. A host built with <c>AddUiShell</c> and <c>AddUiShellServer</c> has all of
	/// that. In a browser project call it too; the calls then go through the host's forwarder.
	/// </remarks>
	public static IServiceCollection AddLogMgmtUi(this IServiceCollection services, IConfiguration configuration)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configuration);

		IConfigurationSection section = configuration.GetSection(API_SECTION_NAME);
		string? address = section["BaseAddress"];

		// A browser calls its host, which knows where the API is.
		if (string.IsNullOrWhiteSpace(address) && !OperatingSystem.IsBrowser())
		{
			throw new InvalidOperationException($"{API_SECTION_NAME}:BaseAddress is required.");
		}

		UiDownstreamApi api = new(LogMgmtUiModule.API_NAME)
		{
			ServerBaseAddress = string.IsNullOrWhiteSpace(address) ? null : new Uri(address),
			Scopes = section["Scopes"]?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [],
			Resource = section["Resource"],
		};
		services.AddUiModule(CreateModule());
		services.TryAddSingleton(TimeProvider.System);
		services.AddScoped<IUiPermissionProvider, LogMgmtPermissionProvider>();
		services.AddUiApiClient<ILogSearchApiClient>(api, static (client, _) => LogMgmtApiClientFactory.Create(client));
		services.AddUiApiClient<ILogHoldApiClient>(api, static (client, _) => LogMgmtApiClientFactory.CreateHoldClient(client));

		return services;
	}

	private static UiModule CreateModule() => new(LogMgmtUiModule.ID, typeof(LogMgmtUiModule).Assembly)
	{
		RoutePrefixes = ["logs"],
		NavGroups = [new UiNavGroup(LogMgmtUiModule.NAV_GROUP_ID, "Logs", 20)],
		NavItems =
		[
			new UiNavItem("Log search", "logs")
			{
				Icon = UiIcons.FILTER,
				GroupId = LogMgmtUiModule.NAV_GROUP_ID,
				RequiredPermission = LogMgmtUiPermissions.SEARCH,
			},
			new UiNavItem("Holds and partitions", "logs/retention")
			{
				Icon = UiIcons.FILTER,
				GroupId = LogMgmtUiModule.NAV_GROUP_ID,
				RequiredPermission = LogMgmtUiPermissions.RETENTION,
			},
		],
		StyleSheets = [LogMgmtUiModule.STYLE_SHEET],
	};
}
