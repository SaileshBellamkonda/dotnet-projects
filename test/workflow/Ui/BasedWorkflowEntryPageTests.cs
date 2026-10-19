// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers the entry page of a module registered with a base path of its own: the entry addresses follow it, and the
/// addresses of the default base answer nothing.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BasedWorkflowEntryPageTests() : WorkflowUiTestContext(("WorkflowUi:BasePath", "ops/wf"))
{
	[Theory]
	[InlineData("ops/wf")]
	[InlineData("ops/wf/hubs")]
	public void TheEntryAddresses_LeadToTheConfiguredHubBelowTheBase(string address)
	{
		IRenderedComponent<Router> cut = this.RenderRoute(address);

		cut.WaitForAssertion(() => Assert.Equal("http://localhost/ops/wf/hubs/default", Services.GetRequiredService<NavigationManager>().Uri));
	}

	[Theory]
	[InlineData("workflow")]
	[InlineData("workflow/hubs")]
	public void TheEntryAddressesOfTheDefaultBase_AnswerNothing(string address)
	{
		Assert.Contains("Not found", this.RenderRoute(address).Markup, StringComparison.Ordinal);
	}
}
