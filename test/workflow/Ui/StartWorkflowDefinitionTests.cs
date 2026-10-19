// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using AngleSharp.Dom;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using static GoldBull.Workflow.Ui.StartForm;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers the definitions of the start form: listed only with their feature and permission, and a picked one with a form
/// made from its input schema.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StartWorkflowDefinitionTests : WorkflowUiTestContext
{
	private const string SCHEMA = """{"type":"object","properties":{"orderId":{"type":"integer"}},"required":["orderId"]}""";

	[Theory]
	[InlineData(false, true)]
	[InlineData(true, false)]
	public void WithoutTheDefinitionFeatureOrPermission_NoDefinitionIsReadOrOffered(bool offered, bool authorized)
	{
		OfferFeatures(offered ? [WorkflowApiFeatureNames.DEFINITION_LIST] : [], authorized ? [] : [WorkflowApiPolicyNames.WORKFLOWS_CREATE]);
		Definitions();

		IRenderedComponent<StartWorkflowPage> cut = RenderPage();

		// The page has answered once it shows the form, or refuses a user who may not start a workflow.
		cut.WaitForAssertion(() => Assert.True(
			cut.Markup.Contains("Access denied", StringComparison.Ordinal)
			|| cut.FindAll("[data-testid=wf-start-submit]").Count == 1), FormTimeout);
		Assert.DoesNotContain("definitions:default", ApiClient.Calls);
		Assert.Empty(cut.FindAll(".wf-definition"));
	}

	[Fact]
	public async Task APickedDefinition_StartsItsWorkflowWithWhatItsFormHolds()
	{
		OfferFeatures([WorkflowApiFeatureNames.DEFINITION_LIST]);
		Definitions();
		IRenderedComponent<StartWorkflowPage> cut = RenderForm();

		await PickAsync(cut, 0).ConfigureAwait(true);
		await SchemaField(cut, "orderId").ChangeAsync("7").ConfigureAwait(true);
		await StartButton(cut).ClickAsync().ConfigureAwait(true);

		StartWorkflowRequest request = ApiClient.LastStartWorkflowRequest!;
		Assert.Equal("Order", request.Name);
		Assert.Equal("v2", request.Version);
		Assert.Equal(7, request.Input!.Value.GetProperty("orderId").GetInt32());
		// Entities cannot be started, so besides a typed name only the workflow is offered.
		await cut.Find("[data-testid=wf-start-definition]").ClickAsync().ConfigureAwait(true);
		Assert.Equal(["Enter a name", "Order (v2)"], cut.FindAll("[data-testid^=wf-start-definition-option-]").Select(static option => option.TextContent.Trim()));
	}

	[Fact]
	public async Task AnInputTheDefinitionRefuses_IsNotSent()
	{
		OfferFeatures([WorkflowApiFeatureNames.DEFINITION_LIST]);
		Definitions();
		IRenderedComponent<StartWorkflowPage> cut = RenderForm();

		await PickAsync(cut, 0).ConfigureAwait(true);
		await StartButton(cut).ClickAsync().ConfigureAwait(true);

		Assert.Contains("The input does not fit the definition.", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("A value is required.", cut.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain(ApiClient.Calls, static call => call.StartsWith("start:", StringComparison.Ordinal));
	}

	[Fact]
	public async Task ACopiedInstance_PicksItsDefinitionAndFillsTheForm()
	{
		OfferFeatures([WorkflowApiFeatureNames.DEFINITION_LIST]);
		Definitions();
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(new WorkflowInstanceResponse
		{
			InstanceId = "i-1",
			Name = "Order",
			Version = "v2",
			Status = "Completed",
			Input = """{"orderId":42}""",
			CreatedTime = DateTimeOffset.UtcNow,
			LastUpdatedTime = DateTimeOffset.UtcNow,
		});
		Services.GetRequiredService<NavigationManager>().NavigateTo("workflow/hubs/default/start?from=i-1");

		IRenderedComponent<StartWorkflowPage> cut = RenderForm();

		Assert.Equal("42", SchemaField(cut, "orderId").GetAttribute("value"));
		await StartButton(cut).ClickAsync().ConfigureAwait(true);
		StartWorkflowRequest? request = ApiClient.LastStartWorkflowRequest;
		Assert.NotNull(request);
		Assert.Equal(42, request.Input!.Value.GetProperty("orderId").GetInt32());
	}

	[Fact]
	public async Task ACopiedHiddenInstance_StaysHiddenWithItsDefinitionPicked()
	{
		OfferFeatures([WorkflowApiFeatureNames.DEFINITION_LIST, WorkflowApiFeatureNames.WORKFLOW_HIDDEN]);
		Definitions();
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(new WorkflowInstanceResponse
		{
			InstanceId = "i-1",
			Name = "Order",
			Version = "v2",
			Status = "Completed",
			Input = """{"orderId":42}""",
			IsHidden = true,
			CreatedTime = DateTimeOffset.UtcNow,
			LastUpdatedTime = DateTimeOffset.UtcNow,
		});
		Services.GetRequiredService<NavigationManager>().NavigateTo("workflow/hubs/default/start?from=i-1");

		IRenderedComponent<StartWorkflowPage> cut = RenderForm();
		await StartButton(cut).ClickAsync().ConfigureAwait(true);

		Assert.True(ApiClient.LastStartWorkflowRequest!.IsHidden);
		Assert.Equal("v2", ApiClient.LastStartWorkflowRequest.Version);
	}

	private IRenderedComponent<StartWorkflowPage> RenderPage()
	{
		return Render<StartWorkflowPage>();
	}

	private IRenderedComponent<StartWorkflowPage> RenderForm() => WaitForTheForm(RenderPage());

	private void Definitions()
	{
		using JsonDocument schema = JsonDocument.Parse(SCHEMA);
		ApiClient.ListDefinitionsResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<DefinitionResponse>>(
		[
			new DefinitionResponse { Kind = "Workflow", Name = "Order", Version = "v2", InputSchema = schema.RootElement.Clone(), WorkerCount = 1 },
			new DefinitionResponse { Kind = "Entity", Name = "counter", WorkerCount = 1 },
		]);
	}

	private static async Task PickAsync(IRenderedComponent<StartWorkflowPage> cut, int definition)
	{
		await cut.Find("[data-testid=wf-start-definition]").ClickAsync().ConfigureAwait(true);
		await cut.Find($"[data-testid=wf-start-definition-option-{definition.ToString(CultureInfo.InvariantCulture)}]").ClickAsync().ConfigureAwait(true);
	}
	private static IElement SchemaField(IRenderedComponent<StartWorkflowPage> cut, string path)
		=> cut.Find($"[data-testid=schema-field-{path}]");
}
