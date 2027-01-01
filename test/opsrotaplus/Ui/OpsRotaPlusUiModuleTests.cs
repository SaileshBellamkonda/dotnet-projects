// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.OpsRotaPlus.Ui;

/// <summary>What the module registers, what its navigation asks for and what the package may depend on.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OpsRotaPlusUiModuleTests : OpsRotaPlusUiTestContext
{
	[Fact]
	public void EveryNavigationEntry_NeedsAPolicy()
	{
		UiModule module = Services.GetServices<UiModule>().Single(static module => module.Id == OpsRotaPlusUiModule.ID);

		Assert.NotEmpty(module.NavItems);
		Assert.All(module.NavItems, static item => Assert.Contains(item.RequiredPermission, OpsRotaPlusApiPolicyNames.All));
	}

	[Fact]
	public async Task Permissions_AreThePoliciesOfTheHostThatTheUserPasses()
	{
		Grant(OpsRotaPlusApiPolicyNames.READ, OpsRotaPlusApiPolicyNames.MANAGE);
		IUiPermissionProvider provider = Services.GetServices<IUiPermissionProvider>().Single(static provider => provider.ModuleId == OpsRotaPlusUiModule.ID);

		Assert.True(await provider.IsGrantedAsync(OpsRotaPlusApiPolicyNames.READ, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.True(await provider.IsGrantedAsync(OpsRotaPlusApiPolicyNames.MANAGE, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.False(await provider.IsGrantedAsync(OpsRotaPlusApiPolicyNames.RESPOND, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public void AServerHostWithoutAnApiAddress_IsRefused()
		=> Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddOpsRotaPlusUi(new ConfigurationBuilder().Build()));

	[Fact]
	public void TheScreens_KnowNoStoreNoEngineAndNoShell()
	{
		string[] references = [.. typeof(OpsRotaPlusUiModule).Assembly.GetReferencedAssemblies()
			.Select(static name => name.Name!)
			.Where(static name => name.StartsWith("GoldBull.", StringComparison.Ordinal))
			.Order(StringComparer.Ordinal)];

		Assert.Equal(["GoldBull.OpsRotaPlus.Api.Client", "GoldBull.Ui", "GoldBull.Ui.Abstractions"], references);
	}
}
