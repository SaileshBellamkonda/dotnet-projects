// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using GoldBull.Ui;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Dashboards.Ui.Tests;

// TC-HOST-003: the screens are a module of their own and need no workflow package.
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DashboardsModuleTests
{
	[Fact]
	[Trait("Case", "TC-HOST-003")]
	public void AddDashboardsUi_ShouldRegisterTheModuleWithoutWorkflowPackages()
	{
		ServiceCollection services = new();

		services.AddDashboardsUi();

		UiModule? module = services.Select(static service => service.ImplementationInstance).OfType<UiModule>().SingleOrDefault();
		Assert.NotNull(module);
		Assert.Equal("dashboards", module.Id);
		Assert.Equal("dashboards", Assert.Single(module.NavItems).Href);
		Assert.Contains(DashboardsUiModule.STYLE_SHEET, module.StyleSheets);
		Assert.DoesNotContain(module.Assembly.GetReferencedAssemblies(), static reference => reference.Name!.Contains("Workflow", StringComparison.Ordinal));
	}

	[Theory]
	[Trait("Case", "TC-HOST-003")]
	[InlineData(typeof(DashboardList), "/dashboards")]
	[InlineData(typeof(DashboardView), "/dashboards/{Id:guid}")]
	public void Page_ShouldHaveItsRoute(Type page, string template)
	{
		Assert.Equal(template, Assert.Single(page.GetCustomAttributes<RouteAttribute>()).Template);
		Assert.NotEmpty(page.GetCustomAttributes<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>());
	}
}
