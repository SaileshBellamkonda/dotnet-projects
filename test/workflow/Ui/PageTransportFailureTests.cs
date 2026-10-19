// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Lumeo;

using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// What the pages do when the API cannot be reached, in both shapes that takes: the generated client reporting it
/// through a response with no status code, and a client that throws.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class PageTransportFailureTests : WorkflowUiTestContext
{
	private const string UNREACHABLE = "the workflow API could not be reached.";

	[Theory]
	[InlineData("/workflow/hubs/default", "Could not count workflows")]
	[InlineData("/workflow/hubs/default/instances", "Could not load workflows")]
	[InlineData("/workflow/hubs/default/start", "Could not check your permissions")]
	[InlineData("/workflow/hubs/default/instances/i-1", "Could not load workflow")]
	[InlineData("/workflow/hubs/default/entities", "Could not load entities")]
	[InlineData("/workflow/hubs/default/entities/counter/a", "Could not load entity")]
	[InlineData("/workflow/hubs/default/entities/cleanup", "Could not check your permissions")]
	[InlineData("/workflow/hubs/default/runs?name=Order", "Could not check your permissions")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WithAClientThatThrows_EveryPageRendersAnErrorAndNoSpinner(string route, string failure)
	{
		Services.RemoveAll<IWorkflowApiClient>();
		Services.AddSingleton(DispatchProxy.Create<IWorkflowApiClient, ThrowingWorkflowApiClient>());

		IRenderedComponent<Router> cut = this.RenderRoute(route);

		cut.WaitForAssertion(() => Assert.Contains($"{failure}: {UNREACHABLE}", cut.Markup, StringComparison.Ordinal));
		Assert.Empty(cut.FindAll("[data-testid=ui-state-spinner]"));
	}

	// What the request timeout of the client throws. It is a failure to reach the API, not a cancellation, which a screen reads
	// as the user having left and answers with nothing: the screens that read lists and counts say so and offer to try again.
	[Theory]
	[InlineData("/workflow/hubs/default", "Could not count workflows")]
	[InlineData("/workflow/hubs/default/instances", "Could not load workflows")]
	[InlineData("/workflow/hubs/default/entities", "Could not load entities")]
	[InlineData("/workflow/hubs/default/entities/counter/a", "Could not load entity")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WithAnApiThatTimesOut_TheScreenShowsAnErrorWithATryAgain_AndNoSpinner(string route, string failure)
	{
		IWorkflowApiClient timedOut = DispatchProxy.Create<IWorkflowApiClient, TimedOutWorkflowApiClient>();
		Services.RemoveAll<IWorkflowApiClient>();
		Services.AddSingleton(timedOut);

		IRenderedComponent<Router> cut = this.RenderRoute(route);

		cut.WaitForAssertion(() => Assert.Contains($"{failure}: {UNREACHABLE}", cut.Markup, StringComparison.Ordinal));
		Assert.Empty(cut.FindAll("[data-testid=ui-state-spinner]"));

		int before = ((TimedOutWorkflowApiClient)timedOut).Calls;
		IElement tryAgain = cut.FindAll("button").First(static button => button.TextContent.Contains("Try again", StringComparison.Ordinal));
		tryAgain.Click();

		// The way to try again asks the API again, and says so again when it still does not answer.
		cut.WaitForAssertion(() => Assert.True(((TimedOutWorkflowApiClient)timedOut).Calls > before));
		cut.WaitForAssertion(() => Assert.Contains($"{failure}: {UNREACHABLE}", cut.Markup, StringComparison.Ordinal));
		Assert.Contains(cut.FindAll("button"), static button => button.TextContent.Contains("Try again", StringComparison.Ordinal));
	}

	// The generated client does not throw: the pages that load nothing but the permissions have to say so too.
	[Theory]
	[InlineData("/workflow/hubs/default", "Could not count workflows")]
	[InlineData("/workflow/hubs/default/instances", "Could not load workflows")]
	[InlineData("/workflow/hubs/default/instances/i-1", "Could not load workflow")]
	[InlineData("/workflow/hubs/default/entities", "Could not load entities")]
	[InlineData("/workflow/hubs/default/entities/counter/a", "Could not load entity")]
	[InlineData("/workflow/hubs/default/start", "Could not check your permissions")]
	[InlineData("/workflow/hubs/default/entities/cleanup", "Could not check your permissions")]
	[InlineData("/workflow/hubs/default/runs?name=Order", "Could not check your permissions")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WithTheGeneratedClientAndAnUnreachableApi_EveryPageRendersAnErrorAndNoSpinner(string route, string failure)
	{
		Services.RemoveAll<IWorkflowApiClient>();
		Services.AddWorkflowApiClient(new Uri("http://workflow.invalid"))
			.ConfigurePrimaryHttpMessageHandler(static () => new UnreachableHandler());

		IRenderedComponent<Router> cut = this.RenderRoute(route);

		cut.WaitForAssertion(() => Assert.Contains($"{failure}: {UNREACHABLE}", cut.Markup, StringComparison.Ordinal));
		Assert.Empty(cut.FindAll("[data-testid=ui-state-spinner]"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void StartingWhenTheApiIsNotReached_SaysSoAndLeavesTheButtonUsable()
	{
		ApiClient.StartWorkflowResponse = Unreachable<StartWorkflowResponse>();

		IRenderedComponent<StartWorkflowPage> cut = Render<StartWorkflowPage>();
		cut.Find("[data-testid=wf-start-name]").Input("Sample");
		FindButton(cut, "Start").Click();

		Assert.Contains($"Could not start workflow: {UNREACHABLE}", cut.Markup, StringComparison.Ordinal);
		Assert.False(FindButton(cut, "Start").HasAttribute("disabled"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ScanningWhenTheApiIsNotReached_SaysSo()
	{
		ApiClient.ListEntitiesForCleanupResponse = Unreachable<EntityCleanupResponse>();

		IRenderedComponent<EntityCleanupPage> cut = Render<EntityCleanupPage>();
		cut.FindAll("[role=checkbox]")[0].Click();
		FindButton(cut, "Scan").Click();

		Assert.Contains($"Could not run the cleanup scan: {UNREACHABLE}", cut.Markup, StringComparison.Ordinal);
		Assert.False(FindButton(cut, "Scan").HasAttribute("disabled"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AControlActionWhenTheApiIsNotReached_SaysSoAndLeavesTheButtonUsable()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(new WorkflowInstanceResponse
		{
			InstanceId = "i-1",
			Name = "Sample",
			Status = "Running",
			CreatedTime = DateTimeOffset.UtcNow,
			LastUpdatedTime = DateTimeOffset.UtcNow,
		});
		ApiClient.ControlResponse = Unreachable<string>();

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));
		FindButton(cut, "Terminate").Click();
		dialogHost.FindAll("button").Single(button => button.TextContent.Contains("Terminate", StringComparison.Ordinal)).Click();

		Assert.Contains($"Could not terminate workflow: {UNREACHABLE}", cut.Markup, StringComparison.Ordinal);
		Assert.False(FindButton(cut, "Terminate").HasAttribute("disabled"));
	}

	private static IElement FindButton<TComponent>(IRenderedComponent<TComponent> cut, string text)
		where TComponent : Microsoft.AspNetCore.Components.IComponent
		=> cut.FindAll("button").Single(button => string.Equals(button.TextContent.Trim(), text, StringComparison.Ordinal));

	/// <summary>Builds what the generated client returns when no response arrives.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership transfers to the returned ApiResponse<T>.")]
	private static ApiResponse<T> Unreachable<T>()
	{
		HttpRequestMessage request = new();
		RefitSettings settings = new();
		ApiRequestException error = new(request, HttpMethod.Get, settings, new HttpRequestException("Connection refused."));

		return new(request, null!, default!, settings, error);
	}

	/// <summary>Fails every request the way a refused connection does.</summary>
	private sealed class UnreachableHandler : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
			=> Task.FromException<HttpResponseMessage>(new HttpRequestException("Connection refused."));
	}
}
