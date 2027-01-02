// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers how the connector screens fail: a hub without the feature, a lookup or a call that fails, a file or an entry that
/// is not taken and an answer that arrives after what it was about has changed.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectorFailureTests : WorkflowUiTestContext
{
	private const string ALERT = "[data-testid=wf-alert]";
	private const string DOWNLOAD_SCRIPT = "./_content/GoldBull.Workflow.Ui/Components/RunExport.razor.js";

	private const string DOCUMENT = """
		{"format":1,"name":"crm","version":1,"operations":{
			"get":{"method":"GET","path":"/a","input":{"type":"object","properties":{"id":{"type":"string"}},"required":["id"]}},
			"list":{"method":"GET","path":"/b"}}}
		""";

	[Theory]
	[InlineData("list")]
	[InlineData("version")]
	[InlineData("publish")]
	[InlineData("import")]
	public void WithoutTheFeature_EveryScreenSaysSo(string screen)
	{
		OfferFeatures([]);

		string markup = RenderScreen(screen);

		Assert.Contains("does not offer connectors", markup, StringComparison.Ordinal);
		Assert.Empty(ConnectorClient.Calls);
	}

	[Theory]
	[InlineData("list")]
	[InlineData("version")]
	[InlineData("publish")]
	[InlineData("import")]
	public void APermissionLookupThatFails_IsTheErrorOfTheScreen(string screen)
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(HttpStatusCode.InternalServerError);

		string markup = RenderScreen(screen);

		Assert.Contains("Could not check your permissions (500).", markup, StringComparison.Ordinal);
		Assert.Empty(ConnectorClient.Calls);
	}

	[Theory]
	[InlineData(HttpStatusCode.Forbidden, "Access denied")]
	[InlineData(HttpStatusCode.InternalServerError, "Could not load the connector (500).")]
	public void AVersionThatCannotBeRead_IsTheStateOfTheScreen(HttpStatusCode status, string expected)
	{
		Offer();
		ConnectorClient.GetResponse = FakeWorkflowApiClient.Failed<WorkflowConnectorDetailResponse>(status);

		IRenderedComponent<ConnectorVersionView> cut = RenderVersion();

		cut.WaitForAssertion(() => Assert.Contains(expected, cut.Markup, StringComparison.Ordinal));
	}

	[Fact]
	public void ADocumentWithoutOperations_OffersNoTest()
	{
		Offer();
		ConnectorClient.GetResponse = Detail("{}");

		IRenderedComponent<ConnectorVersionView> cut = RenderVersion();

		cut.WaitForAssertion(() => Assert.Contains("No operation can be read from the document.", cut.Markup, StringComparison.Ordinal));
		Assert.Empty(cut.FindAll("[data-testid=wf-connector-test]"));
	}

	[Fact]
	public void AnotherVersion_IsReadAndTheSameOneIsNot()
	{
		Offer();
		ConnectorClient.GetResponse = Detail(DOCUMENT);
		IRenderedComponent<ConnectorVersionView> cut = RenderVersion();

		cut.Render(parameters => parameters.Add(view => view.Name, "crm").Add(view => view.Version, 1));
		cut.Render(parameters => parameters.Add(view => view.Name, "crm").Add(view => view.Version, 2));

		cut.WaitForAssertion(() => Assert.Equal(["get:default:crm:1", "get:default:crm:2"], ConnectorClient.Calls));
	}

	[Fact]
	public void ARefusedRetirement_IsShown()
	{
		Offer();
		ConnectorClient.GetResponse = Detail(DOCUMENT);
		ConnectorClient.WriteResponse = FakeWorkflowApiClient.Failed<WorkflowConnectorResponse>(HttpStatusCode.Conflict);
		IRenderedComponent<OverlayProvider> dialogs = RenderOverlays();
		IRenderedComponent<ConnectorVersionView> cut = RenderVersion();

		cut.Find("[data-testid=wf-connector-retire]").Click();
		dialogs.WaitForElement("[data-testid=confirm-ok]").Click();

		cut.WaitForAssertion(() => Assert.Contains("Could not retire the connector (409).", cut.Find(ALERT).TextContent, StringComparison.Ordinal));
	}

	[Fact]
	public async Task AVersionReadThatEndsAfterTheScreenIsGone_IsDropped()
	{
		Offer();
		ConnectorClient.GetResponse = Detail(DOCUMENT);
		TaskCompletionSource gate = new();
		ConnectorClient.Gates["get"] = gate.Task;
		IRenderedComponent<ConnectorVersionView> cut = RenderVersion();

		await cut.InvokeAsync(() =>
		{
			cut.Instance.Dispose();
			cut.Instance.Dispose();
		}).ConfigureAwait(true);
		await cut.InvokeAsync(gate.SetResult).ConfigureAwait(true);

		Assert.Empty(cut.FindAll("[data-testid=wf-connector-document]"));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ADocumentTooLargeToEdit_IsShownAndCanBeDownloaded(bool taken)
	{
		Offer();
		BunitJSModuleInterop module = JSInterop.SetupModule(DOWNLOAD_SCRIPT);
		JSRuntimeInvocationHandler download = module.SetupVoid("download", static _ => true);
		if (taken)
		{
			download.SetVoidResult();
		}
		else
		{
			download.SetException(new JSException("No download here."));
		}

		IRenderedComponent<ConnectorPublishView> cut = Render<ConnectorPublishView>();
		Upload(cut, DOCUMENT + new string(' ', 17 * 1024));
		cut.WaitForElement("[data-testid=wf-connector-download]").Click();

		cut.WaitForAssertion(() => Assert.Single(download.Invocations));
		Assert.Equal("crm.json", Assert.Single(download.Invocations).Arguments[0]);
		Assert.Equal(taken ? 0 : 1, cut.FindAll(ALERT).Count);
	}

	[Fact]
	public void AFileThatIsNotUtf8_IsRefused()
	{
		Offer();
		IRenderedComponent<ConnectorPublishView> cut = Render<ConnectorPublishView>();

		cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary([0xC3, 0x28], "crm.json"));

		cut.WaitForAssertion(() => Assert.Contains("The file is not UTF-8 text.", cut.Find(ALERT).TextContent, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("check")]
	[InlineData("publish")]
	public async Task ADocumentOverTheLimitInBytes_IsNotSent(string button)
	{
		Offer();
		IRenderedComponent<ConnectorPublishView> cut = Render<ConnectorPublishView>();
		await TypeJsonAsync(cut, new string('é', 600 * 1024)).ConfigureAwait(true);

		await cut.Find($"[data-testid=wf-connector-{button}]").ClickAsync().ConfigureAwait(true);

		Assert.Contains("at most 1 MiB", cut.Find(ALERT).TextContent, StringComparison.Ordinal);
		Assert.Empty(ConnectorClient.Calls);
	}

	[Fact]
	public async Task ARefusedCheck_IsShown()
	{
		Offer();
		ConnectorClient.ValidateResponse = FakeWorkflowApiClient.Failed<WorkflowConnectorValidationResponse>(HttpStatusCode.ServiceUnavailable);
		IRenderedComponent<ConnectorPublishView> cut = Render<ConnectorPublishView>();
		await TypeJsonAsync(cut, DOCUMENT).ConfigureAwait(true);

		await cut.Find("[data-testid=wf-connector-check]").ClickAsync().ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Contains("Could not check the document (503).", cut.Find(ALERT).TextContent, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("check", "validate")]
	[InlineData("publish", "publish")]
	public async Task AnAnswerAboutAnEarlierDocument_IsDropped(string button, string operation)
	{
		Offer();
		ConnectorClient.WriteResponse = FakeWorkflowApiClient.Failed<WorkflowConnectorResponse>(HttpStatusCode.Conflict);
		ConnectorClient.ValidateResponse = FakeWorkflowApiClient.Ok(new WorkflowConnectorValidationResponse { Problems = ["An old problem."] });
		TaskCompletionSource gate = new();
		ConnectorClient.Gates[operation] = gate.Task;
		IRenderedComponent<ConnectorPublishView> cut = Render<ConnectorPublishView>();
		await TypeJsonAsync(cut, DOCUMENT).ConfigureAwait(true);
		// The click ends only when the answer it waits for is released
		Task click = cut.Find($"[data-testid=wf-connector-{button}]").ClickAsync();

		await TypeJsonAsync(cut, "{}").ConfigureAwait(true);
		await cut.InvokeAsync(gate.SetResult).ConfigureAwait(true);
		await click.ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.False(cut.Find("[data-testid=wf-connector-check]").HasAttribute("disabled")));
		Assert.Empty(cut.FindAll(ALERT));
		Assert.Empty(cut.FindAll("[data-testid=wf-connector-problems]"));
	}

	[Theory]
	[InlineData("0")]
	[InlineData("one")]
	public void AnInvalidVersion_IsNotImported(string version)
	{
		Offer();
		IRenderedComponent<ConnectorImportView> cut = Render<ConnectorImportView>();
		cut.Find("[data-testid=wf-connector-import-name]").Input("crm");
		cut.Find("[data-testid=wf-connector-import-version]").Input(version);

		Draft(cut);

		cut.WaitForAssertion(() => Assert.Contains("The version is a whole number from 1.", cut.Find(ALERT).TextContent, StringComparison.Ordinal));
		Assert.Empty(ConnectorClient.Calls);
	}

	[Fact]
	public void ARefusedImport_IsShown()
	{
		Offer();
		ConnectorClient.ImportResponse = FakeWorkflowApiClient.Failed<WorkflowConnectorImportResponse>(HttpStatusCode.BadRequest);
		IRenderedComponent<ConnectorImportView> cut = Render<ConnectorImportView>();
		cut.Find("[data-testid=wf-connector-import-name]").Input("crm");

		Draft(cut);

		cut.WaitForAssertion(() => Assert.Contains("Could not draft the connector (400).", cut.Find(ALERT).TextContent, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ADraft_CanBeDownloadedAndShowsItsErrors(bool taken)
	{
		Offer();
		BunitJSModuleInterop module = JSInterop.SetupModule(DOWNLOAD_SCRIPT);
		JSRuntimeInvocationHandler download = module.SetupVoid("download", static _ => true);
		if (taken)
		{
			download.SetVoidResult();
		}
		else
		{
			download.SetException(new JSException("No download here."));
		}

		ConnectorClient.ImportResponse = FakeWorkflowApiClient.Ok(new WorkflowConnectorImportResponse { Document = "{}", Errors = ["One operation has no id."] });
		IRenderedComponent<ConnectorImportView> cut = Render<ConnectorImportView>();
		cut.Find("[data-testid=wf-connector-import-name]").Input("crm");
		Draft(cut);

		cut.WaitForElement("[data-testid=wf-connector-download]").Click();

		cut.WaitForAssertion(() => Assert.Single(download.Invocations));
		Assert.Equal("connector.json", Assert.Single(download.Invocations).Arguments[0]);
		Assert.Contains("One operation has no id.", cut.Find("[data-testid=wf-connector-import-errors]").TextContent, StringComparison.Ordinal);
		Assert.Equal(taken ? 0 : 1, cut.FindAll(ALERT).Count);
	}

	[Fact]
	public async Task AnImportOfEarlierEntries_IsDropped()
	{
		Offer();
		ConnectorClient.ImportResponse = FakeWorkflowApiClient.Ok(new WorkflowConnectorImportResponse { Document = "{}" });
		TaskCompletionSource gate = new();
		ConnectorClient.Gates["import"] = gate.Task;
		IRenderedComponent<ConnectorImportView> cut = Render<ConnectorImportView>();
		await cut.Find("[data-testid=wf-connector-import-name]").InputAsync("crm").ConfigureAwait(true);
		Draft(cut);
		cut.WaitForAssertion(() => Assert.Single(ConnectorClient.Calls));

		await cut.Find("[data-testid=wf-connector-import-name]").InputAsync("erp").ConfigureAwait(true);
		await cut.InvokeAsync(gate.SetResult).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.False(cut.Find("[data-testid=wf-connector-draft]").HasAttribute("disabled")));
		Assert.Empty(cut.FindAll("[data-testid=wf-connector-draft-document]"));
	}

	[Fact]
	public async Task APickedOperation_ReplacesTheFormAndItsEntries()
	{
		IRenderedComponent<ConnectorTestForm> cut = RenderTestForm();
		await cut.Find("[data-testid=wf-connector-test-run]").ClickAsync(new()).ConfigureAwait(true);
		Assert.Single(cut.FindAll(ALERT));
		Lumeo.Select select = cut.FindComponent<Lumeo.Select>().Instance;

		await cut.InvokeAsync(() => select.ValueChanged.InvokeAsync("get")).ConfigureAwait(true);
		Assert.Single(cut.FindAll(ALERT));

		await cut.InvokeAsync(() => select.ValueChanged.InvokeAsync("list")).ConfigureAwait(true);

		Assert.Empty(cut.FindAll(ALERT));
		Assert.Empty(cut.FindAll("[data-testid=schema-field-id]"));
		Assert.Contains("RestPublished/crm/list", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void MissingArguments_AreNotSent()
	{
		IRenderedComponent<ConnectorTestForm> cut = RenderTestForm();
		cut.Find("[data-testid=wf-connector-test-connection]").Input("crm-sandbox");

		cut.Find("[data-testid=wf-connector-test-run]").Click();

		cut.WaitForAssertion(() => Assert.Contains("The arguments are a JSON object", cut.Find(ALERT).TextContent, StringComparison.Ordinal));
		Assert.Empty(ConnectorClient.Calls);
	}

	[Fact]
	public void ARefusedTestRun_IsShown()
	{
		ConnectorClient.TestResponse = FakeWorkflowApiClient.Failed<StartWorkflowResponse>(HttpStatusCode.Conflict);
		IRenderedComponent<ConnectorTestForm> cut = RenderTestForm();
		cut.Find("[data-testid=wf-connector-test-connection]").Input("crm-sandbox");
		cut.Find("[data-testid=schema-field-id]").Change("42");

		cut.Find("[data-testid=wf-connector-test-run]").Click();

		cut.WaitForAssertion(() => Assert.Contains("Could not run the test (409).", cut.Find(ALERT).TextContent, StringComparison.Ordinal));
	}

	private static void Upload<TComponent>(IRenderedComponent<TComponent> cut, string text)
		where TComponent : class, Microsoft.AspNetCore.Components.IComponent
		=> cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText(text, "crm.json"));

	private static void Draft(IRenderedComponent<ConnectorImportView> cut)
	{
		Upload(cut, "openapi: 3.1.0");
		cut.WaitForAssertion(() => Assert.False(cut.Find("[data-testid=wf-connector-draft]").HasAttribute("disabled")));
		cut.Find("[data-testid=wf-connector-draft]").Click();
	}

	private static ApiResponse<WorkflowConnectorDetailResponse> Detail(string document)
		=> FakeWorkflowApiClient.Ok(new WorkflowConnectorDetailResponse
		{
			Connector = FakeWorkflowConnectorApiClient.Sample("crm", 1),
			Document = document,
			StepNames = ["RestPublished/crm/get"],
		});

	private IRenderedComponent<ConnectorVersionView> RenderVersion()
		=> Render<ConnectorVersionView>(parameters => parameters.Add(view => view.Name, "crm").Add(view => view.Version, 1));

	private IRenderedComponent<ConnectorTestForm> RenderTestForm()
		=> Render<ConnectorTestForm>(parameters => parameters
			.Add(form => form.TaskHub, "default")
			.Add(form => form.Name, "crm")
			.Add(form => form.Version, 1)
			.Add(form => form.Document, DOCUMENT)
			.Add(form => form.StepNames, []));

	private string RenderScreen(string screen)
	{
		switch (screen)
		{
			case "list":
				return Render<ConnectorListView>().Markup;
			case "version":
				return RenderVersion().Markup;
			case "publish":
				return Render<ConnectorPublishView>().Markup;
			default:
				return Render<ConnectorImportView>().Markup;
		}
	}

	private void Offer() => OfferFeatures([WorkflowApiFeatureNames.CONNECTORS]);
}
