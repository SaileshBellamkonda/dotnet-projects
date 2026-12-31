// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.LogMgmt.Ui;

/// <summary>What adding the log module registers, and who is offered its screen.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LogMgmtUiRegistrationTests : LogUiTestContext
{
	[Fact]
	public void AddLogMgmtUi_Module_HasTheSearchInTheNavigation()
	{
		UiModule module = Assert.Single(Services.GetServices<UiModule>(), static module => module.Id == LogMgmtUiModule.ID);

		Assert.Equal(
			[("Log search", "logs", LogMgmtUiPermissions.SEARCH), ("Holds and partitions", "logs/retention", LogMgmtUiPermissions.RETENTION)],
			module.NavItems.Select(static item => (item.Title, item.Href, item.RequiredPermission!)));
		Assert.All(module.NavItems, static item => Assert.Equal(LogMgmtUiModule.NAV_GROUP_ID, item.GroupId));
		Assert.Equal(LogMgmtUiModule.NAV_GROUP_ID, Assert.Single(module.NavGroups).Id);
		Assert.Equal([LogMgmtUiModule.STYLE_SHEET], module.StyleSheets);
		Assert.Equal(typeof(LogMgmtUiModule).Assembly, module.Assembly);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Permissions_Screens_AreOfferedToASignedInUserOnlyAsync(bool signedIn)
	{
		if (!signedIn)
		{
			AddAuthorization().SetNotAuthorized();
		}

		IUiPermissionProvider permissions = Assert.Single(Services.GetServices<IUiPermissionProvider>(), static provider => provider.ModuleId == LogMgmtUiModule.ID);

		Assert.Equal(signedIn, await permissions.IsGrantedAsync(LogMgmtUiPermissions.SEARCH, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal(signedIn, await permissions.IsGrantedAsync(LogMgmtUiPermissions.RETENTION, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.False(await permissions.IsGrantedAsync("ui.other", Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public void AddLogMgmtUi_Client_IsRegisteredForTheConfiguredApi()
	{
		ServiceCollection services = new();

		services.AddLogMgmtUi(Configuration("https://logs.example.com"));

		Assert.Contains(services, static descriptor => descriptor.ServiceType == typeof(ILogSearchApiClient));
		UiDownstreamApi api = Assert.Single(services.Select(static descriptor => descriptor.IsKeyedService ? null : descriptor.ImplementationInstance).OfType<UiDownstreamApi>());
		Assert.Equal((LogMgmtUiModule.API_NAME, new Uri("https://logs.example.com")), (api.Name, api.ServerBaseAddress));
	}

	[Fact]
	public void AddLogMgmtUi_WithoutAnAddressOnTheServer_Throws()
		=> Assert.Throws<InvalidOperationException>(static () => new ServiceCollection().AddLogMgmtUi(Configuration(address: null)));
}
