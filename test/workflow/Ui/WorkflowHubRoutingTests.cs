// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Bunit.TestDoubles;

using GoldBull.Workflow.Ui.Live;

using Lumeo;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers where the pages answer: below <c>hubs/{hub}</c> for the pages of a hub and below <c>admin</c> for the
/// administration, for the default base, the application base and a base of two segments, and that the addresses of
/// before answer nothing.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowHubRoutingTests : WorkflowUiTestContext
{
	private const string NOT_FOUND = "Not found";
	private static readonly string[] _adminFeatures =
	[
		WorkflowApiFeatureNames.ADMIN,
		WorkflowApiFeatureNames.ADMIN_API_KEYS,
		WorkflowApiFeatureNames.ADMIN_MAINTENANCE,
		WorkflowApiFeatureNames.HUB_LIST,
	];

	/// <summary>
	/// Gives the pages no list of hubs (the API refuses it), so that the discovery of the hub in each address decides: these
	/// tests walk many hub names, and what they prove is where a page answers.
	/// </summary>
	public WorkflowHubRoutingTests() => ApiClient.ListHubsResponse = FakeWorkflowApiClient.Failed<HubListResponse>(HttpStatusCode.Forbidden);

	[Fact]
	public void TheHubOfTheAddress_IsTheHubThePageReads()
	{
		IRenderedComponent<Router> cut = this.RenderRoute("workflow/hubs/h2/instances/y");

		cut.WaitForAssertion(() => Assert.Contains("get:h2:y", ApiClient.Calls));
		Assert.DoesNotContain("get:default:y", ApiClient.Calls);
	}

	[Fact]
	public void MovingToAnotherHubWithTheSameInstance_ReadsTheInstanceFromTheOtherHub()
	{
		IRenderedComponent<Router> cut = this.RenderRoute("workflow/hubs/h2/instances/y");
		cut.WaitForAssertion(() => Assert.Contains("get:h2:y", ApiClient.Calls));

		Services.GetRequiredService<NavigationManager>().NavigateTo("workflow/hubs/h3/instances/y");

		cut.WaitForAssertion(() => Assert.Contains("get:h3:y", ApiClient.Calls));
	}

	[Theory]
	[InlineData("workflow/hubs/instances/instances/x", "get:instances:x")]
	[InlineData("workflow/hubs/hubs/instances/x", "get:hubs:x")]
	[InlineData("workflow/hubs/admin/instances/x", "get:admin:x")]
	[InlineData("workflow/hubs/orders.v2/instances/x", "get:orders.v2:x")]
	[InlineData("workflow/hubs/a%20b/instances/x", "get:a b:x")]
	[InlineData("workflow/hubs/default/instances/orders/2026/7", "get:default:orders/2026/7")]
	[InlineData("workflow/hubs/default/instances/hubs/x", "get:default:hubs/x")]
	[InlineData("workflow/hubs/default/instances/a%20b%231", "get:default:a b#1")]
	public void APageBelowAHub_IsReachedWhateverTheNamesAre(string address, string call)
	{
		IRenderedComponent<Router> cut = this.RenderRoute(address);

		cut.WaitForAssertion(() => Assert.Contains(call, ApiClient.Calls));
	}

	[Theory]
	[InlineData("workflow/hubs/h/instances", "list:h")]
	[InlineData("workflow/hubs/h/entities", "entities:h")]
	[InlineData("workflow/hubs/h/entities/counter/a/b", "entity:h:counter:a/b")]
	
	[InlineData("workflow/hubs/h", "counts:h")]
	public void EveryPageOfAHub_AnswersBelowTheHub(string address, string call)
	{
		IRenderedComponent<Router> cut = this.RenderRoute(address);

		cut.WaitForAssertion(() => Assert.Contains(call, ApiClient.Calls));
	}

	[Theory]
	[InlineData("workflow/hubs/h/start", "Start workflow")]
	[InlineData("workflow/hubs/h/runs", "Runs")]
	[InlineData("workflow/hubs/h/entities/cleanup", "Cleanup scan")]
	[InlineData("workflow/hubs/h/workers", "Workers")]
	[InlineData("workflow/hubs/h/limits", "Limits")]
	public void ThePagesThatReadNothingAtOnce_ShowTheirHeadingBelowTheHub(string address, string heading)
	{
		IRenderedComponent<Router> cut = this.RenderRoute(address);

		cut.WaitForAssertion(() => Assert.Equal(heading, cut.Find("h1").TextContent.Trim()));
		Assert.Equal("h", Services.GetRequiredService<WorkflowHubSelection>().Current);
	}

	[Theory]
	[InlineData("workflow/instances")]
	[InlineData("workflow/instances/i-1")]
	[InlineData("workflow/runs")]
	[InlineData("workflow/start")]
	[InlineData("workflow/entities")]
	[InlineData("workflow/entities/cleanup")]
	[InlineData("workflow/entities/counter/a")]
	[InlineData("workflow/workers")]
	public void TheAddressesOfBefore_AnswerNothing(string address)
	{
		IRenderedComponent<Router> cut = this.RenderRoute(address);

		Assert.Contains(NOT_FOUND, cut.Markup, StringComparison.Ordinal);
		Assert.Empty(ApiClient.Calls);
	}

	[Theory]
	[InlineData("workflow/hubs/h/unknown")]
	public void AnAddressNoPageHas_AnswersNothing(string address)
	{
		IRenderedComponent<Router> cut = this.RenderRoute(address);

		Assert.Contains(NOT_FOUND, cut.Markup, StringComparison.Ordinal);
		Assert.Empty(ApiClient.Calls);
	}

	[Fact]
	public void TheAdministrationPages_AnswerBelowAdminAndTakeTheHeldHub()
	{
		OfferFeatures(_adminFeatures);
		Services.GetRequiredService<WorkflowHubSelection>().Select("other");

		IRenderedComponent<Router> keys = this.RenderRoute("workflow/admin/keys");
		keys.WaitForAssertion(() => Assert.Contains("keys:other", AdminClient.Calls));
		Assert.Equal("API keys", keys.Find("h1").TextContent.Trim());
	}

	[Fact]
	public void TheOtherAdministrationPages_AnswerBelowAdmin()
	{
		OfferFeatures(_adminFeatures);

		Assert.Equal("Task hubs", this.RenderRoute("workflow/admin/hubs").Find("h1").TextContent.Trim());
		Assert.Equal("Maintenance", this.RenderRoute("workflow/admin/maintenance").Find("h1").TextContent.Trim());
	}

	[Fact]
	public void TheAdministrationPages_DoNotAnswerBelowAHub()
	{
		IRenderedComponent<Router> cut = this.RenderRoute("workflow/hubs/h/admin/keys");

		Assert.Contains(NOT_FOUND, cut.Markup, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("ops/wf", "ops/wf/hubs/default/instances", "hubs/default/instances")]
	[InlineData("", "hubs/default/instances", "ops/wf/hubs/default/instances")]
	public void ABaseSetInCode_RoutesItsOwnAddressesAndNotTheOthers(string basePath, string own, string other)
	{
		using BasedContext context = new(basePath);

		IRenderedComponent<Router> routed = context.RenderRoute(own);
		routed.WaitForAssertion(() => Assert.Contains("list:default", context.ApiClient.Calls));

		context.ApiClient.Calls.Clear();
		IRenderedComponent<Router> elsewhere = context.RenderRoute(other);

		Assert.Contains(NOT_FOUND, elsewhere.Markup, StringComparison.Ordinal);
		Assert.Empty(context.ApiClient.Calls);
	}

	[Fact]
	public void TheDefaultBase_DoesNotAnswerTheOtherBasesAddresses()
	{
		Assert.Contains(NOT_FOUND, this.RenderRoute("ops/wf/hubs/default/instances").Markup, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("ops/wf", "ops/wf/hubs/h/instances/a/b", "get:h:a/b")]
	[InlineData("", "hubs/h/instances/a/b", "get:h:a/b")]
	public void ABaseSetInCode_BindsTheParametersToo(string basePath, string address, string call)
	{
		using BasedContext context = new(basePath);

		IRenderedComponent<Router> cut = context.RenderRoute(address);

		cut.WaitForAssertion(() => Assert.Contains(call, context.ApiClient.Calls));
	}

	[Theory]
	[InlineData("ops/wf", "ops/wf/admin/keys")]
	[InlineData("", "admin/keys")]
	public void ABaseSetInCode_MovesTheAdministrationPagesToo(string basePath, string address)
	{
		using BasedContext context = new(basePath);
		context.ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Ok(new EntrypointResponse
		{
			TaskHub = "default",
			Features = _adminFeatures.ToDictionary(static feature => feature, static _ => true, StringComparer.Ordinal),
			Authorized = WorkflowApiPolicyNames.All.ToDictionary(static policy => policy, static _ => true, StringComparer.Ordinal),
		});

		IRenderedComponent<Router> cut = context.RenderRoute(address);

		cut.WaitForAssertion(() => Assert.Contains("keys:default", context.AdminClient.Calls));
	}

	/// <summary>
	/// A host whose workflow module is registered with a base path, the way a host sets it in code. The module reads the base
	/// when it is registered, so each base needs a context of its own.
	/// </summary>
	private sealed class BasedContext : BunitContext
	{
		public BasedContext(string basePath)
		{
			Services.AddLumeo();
			JSInterop.Mode = JSRuntimeMode.Loose;
			AddAuthorization().SetAuthorized("operator");
			Services.AddSingleton<IWorkflowLiveService>(new FakeWorkflowLiveService());
			Services.AddWorkflowUi(Configuration(), options => options.BasePath = basePath);
			Services.AddSingleton<IWorkflowApiClient>(ApiClient);
			Services.AddSingleton<IWorkflowAdminApiClient>(AdminClient);
		}

		// No list of hubs (the API refuses it): the discovery of the hub in each address decides.
		public FakeWorkflowApiClient ApiClient { get; } = new() { ListHubsResponse = FakeWorkflowApiClient.Failed<HubListResponse>(HttpStatusCode.Forbidden) };

		public FakeWorkflowAdminApiClient AdminClient { get; } = new();
	}
}
