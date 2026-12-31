// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using AngleSharp.Dom;

using Lumeo;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// The connector screens. What they offer follows the discovery document (the feature of the hub and the two connector
/// policies), and everything that comes from a document is shown as text.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectorScreenTests : WorkflowUiTestContext
{
	// A description is free text of whoever wrote the document, so it carries markup here.
	private const string MARKUP = "<img src=x onerror=alert(1)>";

	private const string DOCUMENT = """
		{"format":1,"name":"crm","version":1,"connectionType":"Rest","operations":{
			"get-customer":{"method":"GET","path":"/customers/{id}","description":"<img src=x onerror=alert(1)>",
				"input":{"type":"object","properties":{"id":{"type":"string"}},"required":["id"]}}}}
		""";

	[Fact]
	public void WithoutTheFeature_TheListSaysSoAndAsksNothing()
	{
		OfferFeatures([]);

		IRenderedComponent<ConnectorListPage> cut = Render<ConnectorListPage>();

		Assert.Contains("does not offer connectors", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(ConnectorClient.Calls);
	}

	[Fact]
	public void WithoutTheReadPolicy_TheListIsNotShown()
	{
		Offer(WorkflowApiPolicyNames.CONNECTORS_READ);

		IRenderedComponent<ConnectorListPage> cut = Render<ConnectorListPage>();

		cut.WaitForAssertion(() => Assert.Contains("You do not have permission to open this page.", cut.Markup, StringComparison.Ordinal));
		Assert.Empty(ConnectorClient.Calls);
	}

	[Theory]
	[InlineData(true, null, true)]
	[InlineData(false, null, false)]
	[InlineData(true, WorkflowApiPolicyNames.CONNECTORS_READ, false)]
	public async Task TheNavigationPermission_NeedsTheFeatureAndTheReadPolicy(bool feature, string? denied, bool expected)
	{
		OfferFeatures(feature ? [WorkflowApiFeatureNames.CONNECTORS] : [], denied is null ? [] : [denied]);
		IUiPermissionProvider permissions = Services.GetServices<IUiPermissionProvider>().Single(static provider => provider.ModuleId == WorkflowUiModule.ID);

		bool granted = await permissions.IsGrantedAsync(WorkflowUiPermissions.CONNECTORS, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expected, granted);
	}

	[Fact]
	public void WhileTheListIsRead_ASpinnerShows()
	{
		Offer();
		TaskCompletionSource<ApiResponse<IReadOnlyList<WorkflowConnectorResponse>>> pending = new();
		ConnectorClient.ListPending = pending.Task;

		IRenderedComponent<ConnectorListPage> cut = Render<ConnectorListPage>();

		Assert.Empty(cut.FindAll("tbody tr"));
		Assert.Contains("Loading", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void NoConnectors_RendersTheEmptyMessage()
	{
		Offer();

		IRenderedComponent<ConnectorListPage> cut = Render<ConnectorListPage>();

		Assert.Contains("No connectors published.", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void AFailedList_RendersTheError()
	{
		Offer();
		ConnectorClient.ListResponse = FakeWorkflowApiClient.Failed<IReadOnlyList<WorkflowConnectorResponse>>(HttpStatusCode.ServiceUnavailable);

		IRenderedComponent<ConnectorListPage> cut = Render<ConnectorListPage>();

		Assert.Contains("Could not load connectors (503).", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void TheList_LinksEachVersionOfTheHubOfTheAddress()
	{
		ApiClient.ListHubsResponse = FakeWorkflowApiClient.Ok(new HubListResponse
		{
			Hubs = [new HubResponse { Name = "default" }, new HubResponse { Name = "other" }],
		});
		Offer();
		ConnectorClient.ListResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowConnectorResponse>>(
			[FakeWorkflowConnectorApiClient.Sample("crm", 1, "Retired"), FakeWorkflowConnectorApiClient.Sample("crm", 2)]);

		IRenderedComponent<ConnectorListPage> cut = Render<ConnectorListPage>(parameters => parameters.Add(page => page.Hub, "other"));

		Assert.Equal(["list:other"], ConnectorClient.Calls);
		Assert.Equal(
			["workflow/hubs/other/connectors/crm/versions/2", "workflow/hubs/other/connectors/crm/versions/1"],
			cut.FindAll("tbody a").Select(static link => link.GetAttribute("href")));
		Assert.Contains("Retired", cut.Markup, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null, 1)]
	[InlineData(WorkflowApiPolicyNames.CONNECTORS_PUBLISH, 0)]
	public void PublishingIsOffered_OnlyWithThePolicy(string? denied, int expected)
	{
		Offer(denied is null ? [] : [denied]);

		IRenderedComponent<ConnectorListPage> cut = Render<ConnectorListPage>();

		Assert.Equal(expected, cut.FindAll("[data-testid=wf-connector-publish-new]").Count);
		Assert.Equal(expected, cut.FindAll("[data-testid=wf-connector-import]").Count);
	}

	[Fact]
	public void TheVersion_ShowsOperationsStepNamesAndTheDocumentAsText()
	{
		Offer();
		ConnectorClient.GetResponse = Detail();

		IRenderedComponent<ConnectorVersionPage> cut = RenderVersion();

		Assert.Contains("get-customer", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("/customers/{id}", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("RestPublished/crm/get-customer", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("\"connectionType\"", cut.Find("[data-testid=wf-connector-document]").TextContent, StringComparison.Ordinal);
		Assert.Empty(cut.FindAll("img"));
	}

	[Fact]
	public void WithoutThePublishPolicy_NoActionAndNoTestAreOffered()
	{
		Offer(WorkflowApiPolicyNames.CONNECTORS_PUBLISH);
		ConnectorClient.GetResponse = Detail();

		IRenderedComponent<ConnectorVersionPage> cut = RenderVersion();

		Assert.Empty(cut.FindAll("[data-testid=wf-connector-retire]"));
		Assert.Empty(cut.FindAll("[data-testid=wf-connector-block]"));
		Assert.Empty(cut.FindAll("[data-testid=wf-connector-test]"));
	}

	[Theory]
	[InlineData("Active", 1, 1)]
	[InlineData("Retired", 0, 1)]
	[InlineData("Blocked", 0, 0)]
	public void TheActions_FollowTheStatus(string status, int retire, int block)
	{
		Offer();
		ConnectorClient.GetResponse = Detail(status);

		IRenderedComponent<ConnectorVersionPage> cut = RenderVersion();

		Assert.Equal(retire, cut.FindAll("[data-testid=wf-connector-retire]").Count);
		Assert.Equal(block, cut.FindAll("[data-testid=wf-connector-block]").Count);
		Assert.Equal(status == "Blocked" ? 0 : 1, cut.FindAll("[data-testid=wf-connector-test]").Count);
	}

	[Fact]
	public void Retire_AsksFirstAndShowsTheNewStatus()
	{
		Offer();
		ConnectorClient.GetResponse = Detail();
		ConnectorClient.WriteResponse = FakeWorkflowApiClient.Ok(FakeWorkflowConnectorApiClient.Sample("crm", 1, "Retired"));
		IRenderedComponent<OverlayProvider> dialogs = RenderOverlays();
		IRenderedComponent<ConnectorVersionPage> cut = RenderVersion();

		cut.Find("[data-testid=wf-connector-retire]").Click();

		Assert.DoesNotContain("retire:default:crm:1", ConnectorClient.Calls);
		dialogs.WaitForElement("[data-testid=confirm-ok]").Click();
		cut.WaitForAssertion(() => Assert.Contains("retire:default:crm:1", ConnectorClient.Calls));
		cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=wf-connector-retire]")));
	}

	[Fact]
	public void Block_SaysWhatItDoesAndNeedsTheNameTyped()
	{
		Offer();
		ConnectorClient.GetResponse = Detail();
		ConnectorClient.WriteResponse = FakeWorkflowApiClient.Ok(FakeWorkflowConnectorApiClient.Sample("crm", 1, "Blocked"));
		IRenderedComponent<OverlayProvider> dialogs = RenderOverlays();
		IRenderedComponent<ConnectorVersionPage> cut = RenderVersion();

		cut.Find("[data-testid=wf-connector-block]").Click();

		IElement confirm = dialogs.WaitForElement("[data-testid=confirm-ok]");
		Assert.True(confirm.HasAttribute("disabled"));
		Assert.Contains("including calls of running instances", dialogs.Markup, StringComparison.Ordinal);
		Assert.Contains("cannot be undone", dialogs.Markup, StringComparison.Ordinal);
		dialogs.Find("[data-testid=confirm-required-text]").Input("crm");
		dialogs.Find("[data-testid=confirm-ok]").Click();
		cut.WaitForAssertion(() => Assert.Contains("block:default:crm:1", ConnectorClient.Calls));
	}

	[Fact]
	public void Cancelling_ChangesNothing()
	{
		Offer();
		ConnectorClient.GetResponse = Detail();
		IRenderedComponent<OverlayProvider> dialogs = RenderOverlays();
		IRenderedComponent<ConnectorVersionPage> cut = RenderVersion();

		cut.Find("[data-testid=wf-connector-retire]").Click();
		dialogs.WaitForElement("[data-testid=confirm-cancel]").Click();

		// The button comes back once the screen has taken the answer of the dialog.
		cut.WaitForAssertion(() => Assert.False(cut.Find("[data-testid=wf-connector-retire]").HasAttribute("disabled")));
		Assert.DoesNotContain(ConnectorClient.Calls, static call => call.StartsWith("retire:", StringComparison.Ordinal) || call.StartsWith("block:", StringComparison.Ordinal));
	}

	[Fact]
	public async Task Publish_ListsTheStepNamesAndWhatTheConnectionNeeds()
	{
		Offer();
		ConnectorClient.ValidateResponse = FakeWorkflowApiClient.Ok(new WorkflowConnectorValidationResponse
		{
			Name = "crm",
			Version = 1,
			StepCount = 1,
			StepNames = ["sales/RestPublished/crm/get-customer"],
			StepNamesKeyed = true,
		});
		IRenderedComponent<ConnectorPublishPage> cut = Render<ConnectorPublishPage>();
		await TypeJsonAsync(cut, DOCUMENT).ConfigureAwait(true);

		await cut.Find("[data-testid=wf-connector-check]").ClickAsync().ConfigureAwait(true);

		Assert.Equal(DOCUMENT, ConnectorClient.LastDocument);
		string notes = cut.Find("[data-testid=wf-connector-steps]").TextContent;
		Assert.Contains("sales/RestPublished/crm/get-customer", notes, StringComparison.Ordinal);
		Assert.Contains("AllowedSteps", notes, StringComparison.Ordinal);
		Assert.Contains("Limits:AllowedMethods", notes, StringComparison.Ordinal);
		Assert.Contains("Limits:AllowedPathPrefixes", notes, StringComparison.Ordinal);
		Assert.DoesNotContain("service key is unknown", notes, StringComparison.Ordinal);
	}

	[Fact]
	public async Task StepNamesWithoutAKnownKey_AreSaidToBeSo()
	{
		Offer();
		ConnectorClient.ValidateResponse = FakeWorkflowApiClient.Ok(new WorkflowConnectorValidationResponse
		{
			Name = "crm",
			Version = 1,
			StepNames = ["RestPublished/crm/get-customer"],
		});
		IRenderedComponent<ConnectorPublishPage> cut = Render<ConnectorPublishPage>();
		await TypeJsonAsync(cut, DOCUMENT).ConfigureAwait(true);

		await cut.Find("[data-testid=wf-connector-check]").ClickAsync().ConfigureAwait(true);

		Assert.Contains("service key is unknown", cut.Find("[data-testid=wf-connector-steps]").TextContent, StringComparison.Ordinal);
	}

	[Fact]
	public async Task TheProblemsOfADocument_AreListed()
	{
		Offer();
		ConnectorClient.ValidateResponse = FakeWorkflowApiClient.Ok(new WorkflowConnectorValidationResponse { Problems = ["operations is empty.", MARKUP] });
		IRenderedComponent<ConnectorPublishPage> cut = Render<ConnectorPublishPage>();
		await TypeJsonAsync(cut, DOCUMENT).ConfigureAwait(true);

		await cut.Find("[data-testid=wf-connector-check]").ClickAsync().ConfigureAwait(true);

		Assert.Equal(["operations is empty.", MARKUP], cut.FindAll("[data-testid=wf-connector-problems] li").Select(static item => item.TextContent));
		Assert.Empty(cut.FindAll("img"));
	}

	[Theory]
	[InlineData(HttpStatusCode.Conflict, "A live worker of the task hub cannot run published connectors. Upgrade or stop it first.")]
	[InlineData(HttpStatusCode.Conflict, "The task hub would pass its limit of connector versions, published steps or step schema bytes.")]
	public async Task ARefusedPublication_IsShownAsTheApiStatesIt(HttpStatusCode status, string detail)
	{
		Offer();
		ConnectorClient.WriteResponse = await RefusedAsync(status, detail).ConfigureAwait(true);
		IRenderedComponent<ConnectorPublishPage> cut = Render<ConnectorPublishPage>();
		await TypeJsonAsync(cut, DOCUMENT).ConfigureAwait(true);

		await cut.Find("[data-testid=wf-connector-publish]").ClickAsync().ConfigureAwait(true);

		Assert.Contains(detail, cut.Find("[data-testid=wf-alert]").TextContent, StringComparison.Ordinal);
	}

	[Fact]
	public async Task APublication_UsesTheNameOfTheDocumentAndOpensTheVersion()
	{
		Offer();
		IRenderedComponent<ConnectorPublishPage> cut = Render<ConnectorPublishPage>();
		await TypeJsonAsync(cut, DOCUMENT).ConfigureAwait(true);

		await cut.Find("[data-testid=wf-connector-publish]").ClickAsync().ConfigureAwait(true);

		Assert.Contains("publish:default:crm", ConnectorClient.Calls);
		Assert.EndsWith("/workflow/hubs/default/connectors/crm/versions/1", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ADocumentWithoutAName_IsNotSent()
	{
		Offer();
		IRenderedComponent<ConnectorPublishPage> cut = Render<ConnectorPublishPage>();
		await TypeJsonAsync(cut, "{\"format\":1}").ConfigureAwait(true);

		await cut.Find("[data-testid=wf-connector-publish]").ClickAsync().ConfigureAwait(true);

		Assert.Empty(ConnectorClient.Calls);
		Assert.Contains("name", cut.Find("[data-testid=wf-alert]").TextContent, StringComparison.Ordinal);
	}

	[Fact]
	public void AnUploadedDocument_IsTheOneThatIsChecked()
	{
		Offer();
		IRenderedComponent<ConnectorPublishPage> cut = Render<ConnectorPublishPage>();

		cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText(DOCUMENT, "crm.json"));
		cut.WaitForAssertion(() => Assert.False(cut.Find("[data-testid=wf-connector-check]").HasAttribute("disabled")));
		cut.Find("[data-testid=wf-connector-check]").Click();

		Assert.Equal(DOCUMENT, ConnectorClient.LastDocument);
	}

	[Fact]
	public void AnUploadOverTheDocumentLimit_IsRefused()
	{
		Offer();
		IRenderedComponent<ConnectorPublishPage> cut = Render<ConnectorPublishPage>();

		cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText(new string(' ', (1024 * 1024) + 1), "big.json"));

		cut.WaitForAssertion(() => Assert.Contains("at most 1 MiB", cut.Find("[data-testid=wf-alert]").TextContent, StringComparison.Ordinal));
		Assert.Empty(ConnectorClient.Calls);
	}

	[Fact]
	public async Task ARefusedUpload_KeepsTheTypedDocument()
	{
		Offer();
		IRenderedComponent<ConnectorPublishPage> cut = Render<ConnectorPublishPage>();
		await TypeJsonAsync(cut, DOCUMENT).ConfigureAwait(true);

		cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText(new string(' ', (1024 * 1024) + 1), "big.json"));
		cut.WaitForAssertion(() => Assert.Contains("at most 1 MiB", cut.Find("[data-testid=wf-alert]").TextContent, StringComparison.Ordinal));
		await cut.Find("[data-testid=wf-connector-check]").ClickAsync().ConfigureAwait(true);

		Assert.Equal(DOCUMENT, ConnectorClient.LastDocument);
	}

	[Fact]
	public async Task AnUploadThatLosesTheCircuit_IsSaidToHaveFailed()
	{
		Offer();
		IRenderedComponent<ConnectorPublishPage> cut = Render<ConnectorPublishPage>();

		await cut.InvokeAsync(() => cut.FindComponent<InputFile>().Instance.OnChange.InvokeAsync(new InputFileChangeEventArgs([new DisconnectedFile()]))).ConfigureAwait(true);

		Assert.Contains("could not be read", cut.Find("[data-testid=wf-alert]").TextContent, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ARefusedPublication_TakesBackThatTheDocumentIsAccepted()
	{
		Offer();
		ConnectorClient.ValidateResponse = FakeWorkflowApiClient.Ok(new WorkflowConnectorValidationResponse { Name = "crm", Version = 1 });
		ConnectorClient.WriteResponse = await RefusedAsync(HttpStatusCode.Conflict, "The version exists.").ConfigureAwait(true);
		IRenderedComponent<ConnectorPublishPage> cut = Render<ConnectorPublishPage>();
		await TypeJsonAsync(cut, DOCUMENT).ConfigureAwait(true);
		await cut.Find("[data-testid=wf-connector-check]").ClickAsync().ConfigureAwait(true);
		Assert.Single(cut.FindAll("[data-testid=wf-connector-accepted]"));

		await cut.Find("[data-testid=wf-connector-publish]").ClickAsync().ConfigureAwait(true);

		Assert.Empty(cut.FindAll("[data-testid=wf-connector-accepted]"));
	}

	[Fact]
	public void TheImport_SendsTheFileAndShowsWarningsAndHintsWithoutPublishing()
	{
		Offer();
		ConnectorClient.ImportResponse = FakeWorkflowApiClient.Ok(new WorkflowConnectorImportResponse
		{
			Document = DOCUMENT,
			Warnings = ["A cookie parameter was left out.", MARKUP],
			AuthenticationHints = ["Set Auth:Type to Bearer."],
		});
		IRenderedComponent<ConnectorImportPage> cut = Render<ConnectorImportPage>();
		cut.Find("[data-testid=wf-connector-import-name]").Input("crm");
		cut.Find("[data-testid=wf-connector-import-operations]").Input("/customers*\n\n  getOrder ");
		cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("openapi: 3.1.0", "crm.yaml"));

		cut.WaitForAssertion(() => Assert.False(cut.Find("[data-testid=wf-connector-draft]").HasAttribute("disabled")));
		cut.Find("[data-testid=wf-connector-draft]").Click();

		cut.WaitForAssertion(() => Assert.Equal(["import:default:crm:1"], ConnectorClient.Calls));
		Assert.Equal("openapi: 3.1.0", ConnectorClient.LastImport);
		Assert.Equal(["/customers*", "getOrder"], ConnectorClient.LastOperations);
		Assert.Contains("A cookie parameter was left out.", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("Set Auth:Type to Bearer.", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(cut.FindAll("img"));

		cut.Find("[data-testid=wf-connector-use-draft]").Click();

		Assert.EndsWith("/workflow/hubs/default/connectors/publish", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
		IRenderedComponent<ConnectorPublishPage> publish = Render<ConnectorPublishPage>();
		publish.Find("[data-testid=wf-connector-check]").Click();
		Assert.Equal(DOCUMENT, ConnectorClient.LastDocument);
		Assert.DoesNotContain(ConnectorClient.Calls, static call => call.StartsWith("publish:", StringComparison.Ordinal));
	}

	[Fact]
	public void AnImportWithoutAValidName_IsNotSent()
	{
		Offer();
		IRenderedComponent<ConnectorImportPage> cut = Render<ConnectorImportPage>();
		cut.Find("[data-testid=wf-connector-import-name]").Input("not a name");
		cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("{}", "a.json"));

		cut.WaitForAssertion(() => Assert.False(cut.Find("[data-testid=wf-connector-draft]").HasAttribute("disabled")));
		cut.Find("[data-testid=wf-connector-draft]").Click();

		Assert.Empty(ConnectorClient.Calls);
		Assert.Contains("name", cut.Find("[data-testid=wf-alert]").TextContent, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(WorkflowApiPolicyNames.CONNECTORS_PUBLISH)]
	[InlineData(WorkflowApiPolicyNames.WORKFLOWS_CREATE)]
	public void TheTestForm_NeedsBothPolicies(string denied)
	{
		Offer(denied);
		ConnectorClient.GetResponse = Detail();

		IRenderedComponent<ConnectorVersionPage> cut = RenderVersion();

		Assert.Empty(cut.FindAll("[data-testid=wf-connector-test]"));
	}

	[Fact]
	public void TheTestForm_SaysWhatIsSentAndWhatTheConnectionNeeds()
	{
		Offer();
		ConnectorClient.GetResponse = Detail();

		IRenderedComponent<ConnectorVersionPage> cut = RenderVersion();

		string form = cut.Find("[data-testid=wf-connector-test]").TextContent;
		Assert.Contains("really sent", form, StringComparison.Ordinal);
		Assert.Contains("RestPublished/crm/get-customer", form, StringComparison.Ordinal);
		Assert.Contains("Limits:AllowedMethods", form, StringComparison.Ordinal);
		Assert.Contains("Limits:AllowedPathPrefixes", form, StringComparison.Ordinal);
		Assert.Single(cut.FindAll("[data-testid=schema-field-id]"));
	}

	[Fact]
	public void ATestRun_SendsTheArgumentsAndOpensTheInstance()
	{
		Offer();
		ConnectorClient.GetResponse = Detail();
		IRenderedComponent<ConnectorVersionPage> cut = RenderVersion();
		cut.Find("[data-testid=wf-connector-test-connection]").Input("crm-sandbox");
		cut.Find("[data-testid=schema-field-id]").Change("42");

		cut.Find("[data-testid=wf-connector-test-run]").Click();

		Assert.Contains("test:default:crm:1:get-customer", ConnectorClient.Calls);
		Assert.Equal("crm-sandbox", ConnectorClient.LastTest!.Connection);
		Assert.Equal("42", ConnectorClient.LastTest.Arguments!.Value.GetProperty("id").GetString());
		Assert.EndsWith("/workflow/hubs/default/instances/test-1", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
	}

	[Fact]
	public void ATestRunWithoutAConnection_IsNotSent()
	{
		Offer();
		ConnectorClient.GetResponse = Detail();
		IRenderedComponent<ConnectorVersionPage> cut = RenderVersion();

		cut.Find("[data-testid=wf-connector-test-run]").Click();

		Assert.DoesNotContain(ConnectorClient.Calls, static call => call.StartsWith("test:", StringComparison.Ordinal));
		Assert.Contains("Name the connection", cut.Find("[data-testid=wf-alert]").TextContent, StringComparison.Ordinal);
	}

	private static ApiResponse<WorkflowConnectorDetailResponse> Detail(string status = "Active")
		=> FakeWorkflowApiClient.Ok(new WorkflowConnectorDetailResponse
		{
			Connector = FakeWorkflowConnectorApiClient.Sample("crm", 1, status),
			Document = DOCUMENT,
			StepNames = ["RestPublished/crm/get-customer"],
			StepNamesKeyed = true,
		});

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership transfers to the returned ApiResponse<T>, which callers dispose.")]
	private static async Task<ApiResponse<WorkflowConnectorResponse>> RefusedAsync(HttpStatusCode status, string detail)
	{
		using HttpRequestMessage request = new(HttpMethod.Post, "http://localhost/unused");
		HttpResponseMessage response = new(status)
		{
			RequestMessage = request,
			Content = new StringContent($$"""{"status":{{(int)status}},"detail":"{{detail}}"}""", Encoding.UTF8, "application/problem+json"),
		};
		RefitSettings settings = new();
		ApiException error = await ApiException.Create(request, HttpMethod.Post, response, settings).ConfigureAwait(true);

		return new ApiResponse<WorkflowConnectorResponse>(response, default, settings, error);
	}

	private sealed class DisconnectedFile : IBrowserFile
	{
		public string Name => "crm.json";

		public DateTimeOffset LastModified => DateTimeOffset.UnixEpoch;

		public long Size => 1;

		public string ContentType => "application/json";

		public Stream OpenReadStream(long maxAllowedSize = 512000, CancellationToken cancellationToken = default)
			=> throw new JSDisconnectedException("The circuit is gone.");
	}

	private IRenderedComponent<ConnectorVersionPage> RenderVersion()
		=> Render<ConnectorVersionPage>(parameters => parameters
			.Add(page => page.Name, "crm")
			.Add(page => page.Version, 1));

	private void Offer(params string[] deniedPolicies) => OfferFeatures([WorkflowApiFeatureNames.CONNECTORS], deniedPolicies);
}
