// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Bunit.Extensions.WaitForHelpers;

using GoldBull.Workflow.Ui.Live;

using Lumeo;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// The screens in a host that is no shell. It supplies only what the README of the package lists, finds the pages through
/// the module's assembly and shows them in a layout of its own. The API client and the credential handling are the real
/// ones; only the network is stubbed.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MinimalHostTests : BunitContext
{
	private const string CREDENTIAL = "Bearer host-token";

	private const int MAX_PASSES = 100;

	private static readonly TimeSpan _passWait = TimeSpan.FromMilliseconds(100);

	private static readonly RenderFragment<RouteData> _found = static routeData => builder =>
	{
		builder.OpenComponent<AuthorizeRouteView>(0);
		builder.AddComponentParameter(1, nameof(AuthorizeRouteView.RouteData), routeData);
		builder.AddComponentParameter(2, nameof(AuthorizeRouteView.DefaultLayout), typeof(HostLayout));
		builder.CloseComponent();
	};

	private readonly ConcurrentQueue<string> _calls = new();

	/// <summary>Registers what such a host supplies, and nothing else.</summary>
	public MinimalHostTests()
	{
		// The scripts of Lumeo, the component kit and the screens do not run here.
		JSInterop.Mode = JSRuntimeMode.Loose;
		Services.AddLumeo();
		AddAuthorization().SetAuthorized("operator");
		Services.AddScoped<IApiCredentialProvider>(static _ => new HostCredential());
		Services.AddWorkflowUi(WorkflowUiTestContext.Configuration(("WorkflowApi:BaseAddress", "https://workflow.test/")));
		Services.AddHttpClient(WorkflowUiModule.API_NAME).ConfigurePrimaryHttpMessageHandler(() => new StubNetwork(_calls));
	}

	[Fact]
	public void SuchAHost_PassesTheCheck()
	{
		using ServiceProvider provider = Services.BuildServiceProvider();

		Assert.Null(Record.Exception(() => provider.VerifyUiHost()));
	}

	[Fact]
	public void AHostThatOnlyAddsTheScreens_IsToldWhatToSupply()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(WorkflowUiTestContext.Configuration());
		using ServiceProvider provider = services.BuildServiceProvider();

		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => provider.VerifyUiHost());

		Assert.Contains(nameof(AuthenticationStateProvider), error.Message, StringComparison.Ordinal);
		Assert.Contains("AddLumeo()", error.Message, StringComparison.Ordinal);
		Assert.Contains(nameof(IApiCredentialProvider), error.Message, StringComparison.Ordinal);
		Assert.Contains("_content/GoldBull.Ui/ui.css", error.Message, StringComparison.Ordinal);
		Assert.Contains(WorkflowUiModule.STYLE_SHEET, error.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void TheListPage_ComesFromTheModulesAssembly_AndItsCallCarriesTheHostsCredential()
	{
		IRenderedComponent<Router> host = RenderHost("workflow/hubs/default/instances");

		host.WaitForAssertion(() => Assert.Contains(host.FindAll("tbody a"), static link => string.Equals(link.TextContent, "i-1", StringComparison.Ordinal)));
		Assert.Contains($"GET /v1/api/default/workflows {CREDENTIAL}", _calls);
		Assert.All(_calls, static call => Assert.EndsWith(CREDENTIAL, call, StringComparison.Ordinal));
	}

	[Fact]
	public void TheInstancePage_AsksInADialogOfTheHostsProvider_BeforeItTerminates()
	{
		IRenderedComponent<Router> host = RenderHost("workflow/hubs/default/instances/i-1");
		host.WaitForAssertion(() => Assert.Equal("Order", host.Find("h1").TextContent.Trim()));

		host.WaitForAssertion(() => Button(host, "button", "Terminate"));
		Button(host, "button", "Terminate").Click();
		host.WaitForAssertion(() => Button(host, "[role=dialog] button", "Terminate"));
		Assert.DoesNotContain(_calls, static call => call.StartsWith("POST", StringComparison.Ordinal));

		Button(host, "[role=dialog] button", "Terminate").Click();

		host.WaitForAssertion(() => Assert.Contains($"POST /v1/api/default/workflows/i-1/terminate {CREDENTIAL}", _calls));
		host.WaitForAssertion(() => Assert.Contains("Termination requested.", host.Markup, StringComparison.Ordinal));
	}

	[Fact]
	public void TheClientOfAScope_LeavesTheHttpClientTimeoutToTheRequestTimeoutHandler()
	{
		// The HttpClient of a scope is built by the host's registration, not taken from the factory, so what the factory's
		// client says does not prove it. The generated client holds the one it sends with.
		using ServiceProvider provider = Services.BuildServiceProvider();
		using IServiceScope scope = provider.CreateScope();
		IWorkflowApiClient client = scope.ServiceProvider.GetRequiredService<IWorkflowApiClient>();

		PropertyInfo? property = client.GetType().GetProperty("Client");
		HttpClient http = Assert.IsType<HttpClient>(property?.GetValue(client));

		Assert.Equal(Timeout.InfiniteTimeSpan, http.Timeout);
	}

	[Fact]
	public void AnApiThatNeverAnswers_LeavesTheListPageWithAnErrorAndATryAgain_OnceTheTimeoutRunsOut()
	{
		// The real client, the real credential handling and the real handler pipeline; only the network never answers, and
		// the clock is the test's. Without the timeout this page would show its spinner until the HttpClient gave up.
		ManualClock clock = new(DateTimeOffset.UnixEpoch);
		Services.AddSingleton<TimeProvider>(clock);
		Services.AddHttpClient(WorkflowUiModule.API_NAME).ConfigurePrimaryHttpMessageHandler(static () => new SilentNetwork());

		IRenderedComponent<Router> host = RenderHost("workflow/hubs/default/instances");

		host.WaitForAssertion(() => Assert.NotEmpty(host.FindAll("[data-testid=ui-state-spinner]")));
		Assert.DoesNotContain("could not be reached", host.Markup, StringComparison.Ordinal);

		AdvanceUntilShown(host, clock, "the workflow API did not answer within 30 seconds. Try again.");
		Assert.Contains(host.FindAll("button"), static button => button.TextContent.Contains("Try again", StringComparison.Ordinal));
		Assert.Empty(host.FindAll("[data-testid=ui-state-spinner]"));
	}

	[Theory]
	[InlineData("workflow/hubs/default")]
	[InlineData("workflow/hubs/default/instances")]
	public void AnApiThatNeverAnswers_TellsTheScreenHowLongItWaited_AndNotThatItCouldNotBeReached(string route)
	{
		// The failure becomes the text of a screen in one place, so every screen says the same: how long the client waited, and
		// that trying again is the thing to do.
		ManualClock clock = new(DateTimeOffset.UnixEpoch);
		Services.AddSingleton<TimeProvider>(clock);
		Services.AddHttpClient(WorkflowUiModule.API_NAME).ConfigurePrimaryHttpMessageHandler(static () => new SilentNetwork());

		IRenderedComponent<Router> host = RenderHost(route);

		AdvanceUntilShown(host, clock, "the workflow API did not answer within 30 seconds. Try again.");
		Assert.DoesNotContain("could not be reached", host.Markup, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("workflow/hubs/default")]
	[InlineData("workflow/hubs/default/instances")]
	public void AnApiThatCannotBeReached_KeepsTheOldText_AndSaysNothingOfAWait(string route)
	{
		Services.AddHttpClient(WorkflowUiModule.API_NAME).ConfigurePrimaryHttpMessageHandler(static () => new RefusingNetwork());

		IRenderedComponent<Router> host = RenderHost(route);

		host.WaitForAssertion(() => Assert.Contains("the workflow API could not be reached.", host.Markup, StringComparison.Ordinal));
		Assert.DoesNotContain("did not answer within", host.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void TheMaintenanceCall_IsNotCutAtTheStandardTimeout_ButAtTheLongOne()
	{
		// A round of maintenance can run for minutes on the server; the screen says that leaving the page stops it. Cutting it at
		// the standard limit would report an API that cannot be reached while the round carries on.
		ManualClock clock = new(DateTimeOffset.UnixEpoch);
		Services.AddSingleton<TimeProvider>(clock);
		using MaintenanceNetwork network = new();
		Services.AddHttpClient(WorkflowUiModule.API_NAME).ConfigurePrimaryHttpMessageHandler(() => network);

		IRenderedComponent<Router> host = RenderHost("workflow/admin/maintenance");
		host.WaitForAssertion(() => Button(host, "button", "Run maintenance"));
		Button(host, "button", "Run maintenance").Click();
		host.WaitForAssertion(() => host.Find("[data-testid=confirm-required-text]"));
		host.Find("[data-testid=confirm-required-text]").Input("default");
		Button(host, "[role=dialog] button", "Run now").Click();
		host.WaitForAssertion(() => Assert.True(network.MaintenanceStarted.IsCompleted));
		host.WaitForAssertion(() => Assert.Contains("Maintenance is running.", host.Markup, StringComparison.Ordinal));

		// The standard limit and every limit short of the long one pass, and the round is still running.
		clock.Advance(WorkflowApiClientOptions.DefaultRequestTimeout);
		clock.Advance(WorkflowApiClientOptions.DefaultLongRequestTimeout - WorkflowApiClientOptions.DefaultRequestTimeout - TimeSpan.FromMilliseconds(1));
		Assert.Contains("Maintenance is running.", host.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain("The API did not answer.", host.Markup, StringComparison.Ordinal);

		clock.Advance(TimeSpan.FromMilliseconds(1));

		host.WaitForAssertion(() => Assert.Contains("The API did not answer.", host.Markup, StringComparison.Ordinal));
		Assert.DoesNotContain("Maintenance is running.", host.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain("X-GoldBull-Request-Timeout", network.HeaderNames, StringComparer.OrdinalIgnoreCase);
	}

	/// <summary>Moves the clock past the limit of whatever request is waiting until the page shows <paramref name="text"/>.</summary>
	/// <remarks>
	/// A page makes its calls one after the other, each with a timer that starts only once the call before it has ended, so
	/// one step of the clock is not enough and a step taken before a timer starts is lost. bUnit runs an assertion only when
	/// the component renders: stepping the clock inside it stops when the page stops rendering, and the test then waits for a
	/// step nobody takes. Here the steps are the test's own, and the page gets a moment after each to show the outcome and to
	/// start its next call.
	/// </remarks>
	private static void AdvanceUntilShown(IRenderedComponent<Router> host, ManualClock clock, string text)
	{
		for (int pass = 0; pass < MAX_PASSES; pass++)
		{
			clock.Advance(WorkflowApiClientOptions.DefaultRequestTimeout);

			try
			{
				host.WaitForAssertion(() => Assert.Contains(text, host.Markup, StringComparison.Ordinal), _passWait);

				return;
			}
			catch (WaitForFailedException)
			{
				// The page is still on its way: its next call has not started its timer, or it has not rendered yet.
			}
		}

		Assert.Contains(text, host.Markup, StringComparison.Ordinal);
	}

	private static IElement Button(IRenderedComponent<Router> host, string selector, string text)
		=> host.FindAll(selector).Single(button => string.Equals(button.TextContent.Trim(), text, StringComparison.Ordinal));

	private IRenderedComponent<Router> RenderHost(string path)
	{
		Services.GetRequiredService<NavigationManager>().NavigateTo(path);

		// The host's own assembly here is the test's, which has no page: every page comes from a module.
		Assembly hostAssembly = typeof(MinimalHostTests).Assembly;
		IReadOnlyList<Assembly> modules = UiModuleAssemblies.GetAdditional(Services.GetServices<UiModule>(), hostAssembly);

		return Render<Router>(parameters => parameters
			.Add(router => router.AppAssembly, hostAssembly)
			.Add(router => router.AdditionalAssemblies, modules)
			.Add(router => router.Found, _found));
	}

	/// <summary>The layout of the host: the two providers of Lumeo a page needs to open a dialog or show a toast.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the renderer.")]
	private sealed class HostLayout : LayoutComponentBase
	{
		/// <inheritdoc/>
		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenComponent<OverlayProvider>(0);
			builder.CloseComponent();
			builder.OpenComponent<ToastProvider>(1);
			builder.CloseComponent();
			builder.AddContent(2, Body);
		}
	}

	private sealed class HostCredential : IApiCredentialProvider
	{
		public ValueTask<ApiCredentialResult> GetCredentialAsync(UiDownstreamApi api, CancellationToken cancellationToken = default)
			=> ValueTask.FromResult(ApiCredentialResult.FromCredential(new ApiCredential("Authorization", CREDENTIAL)));
	}

	/// <summary>A network that refuses every connection.</summary>
	private sealed class RefusingNetwork : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
			=> Task.FromException<HttpResponseMessage>(new HttpRequestException("Connection refused."));
	}

	/// <summary>
	/// A network where the API offers maintenance to an administrator and then never finishes a round, and which notes the headers
	/// the maintenance request carried when it arrived.
	/// </summary>
	private sealed class MaintenanceNetwork : HttpMessageHandler
	{
		private readonly TaskCompletionSource _maintenanceStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);

		/// <summary>Gets a task that completes when the maintenance request has reached the network.</summary>
		public Task MaintenanceStarted => _maintenanceStarted.Task;

		/// <summary>Gets the names of the headers of the maintenance request when it arrived.</summary>
		public IReadOnlyList<string> HeaderNames { get; private set; } = [];

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			string call = $"{request.Method} {request.RequestUri?.AbsolutePath}";

			if (string.Equals(call, "POST /v1/api/default/admin/maintenance", StringComparison.Ordinal))
			{
				HeaderNames = [.. request.Headers.Select(static header => header.Key)];
				_maintenanceStarted.TrySetResult();

				await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
			}

			EntrypointResponse entrypoint = new()
			{
				TaskHub = "default",
				Features = new Dictionary<string, bool>(StringComparer.Ordinal)
				{
					[WorkflowApiFeatureNames.ADMIN] = true,
					[WorkflowApiFeatureNames.ADMIN_MAINTENANCE] = true,
				},
				Authorized = WorkflowApiPolicyNames.All.ToDictionary(static policy => policy, static _ => true, StringComparer.Ordinal),
			};

			return string.Equals(call, "GET /v1/api/default", StringComparison.Ordinal)
				? new HttpResponseMessage(HttpStatusCode.OK)
				{
					RequestMessage = request,
					Content = new StringContent(JsonSerializer.Serialize(entrypoint, JsonSerializerOptions.Web), Encoding.UTF8, "application/json"),
				}
				: new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request };
		}
	}

	/// <summary>A network that does not answer until the request is cancelled.</summary>
	private sealed class SilentNetwork : HttpMessageHandler
	{
		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);

			throw new InvalidOperationException("Unreachable: the delay only ends when the request is cancelled.");
		}
	}

	/// <summary>Answers for the workflow API of one running instance, and records each call with its credential.</summary>
	private sealed class StubNetwork(ConcurrentQueue<string> calls) : HttpMessageHandler
	{
		private static readonly WorkflowInstanceResponse _instance = new()
		{
			InstanceId = "i-1",
			Name = "Order",
			Status = "Running",
			CreatedTime = new DateTimeOffset(2026, 1, 2, 3, 0, 0, TimeSpan.Zero),
			LastUpdatedTime = new DateTimeOffset(2026, 1, 2, 3, 5, 0, TimeSpan.Zero),
		};

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			string call = $"{request.Method} {request.RequestUri?.AbsolutePath}";
			calls.Enqueue($"{call} {request.Headers.Authorization}");

			string? body = call switch
			{
				"GET /v1/api/default" => Json(new EntrypointResponse
				{
					TaskHub = "default",
					Features = new Dictionary<string, bool>(StringComparer.Ordinal) { [WorkflowApiFeatureNames.WORKFLOW_QUERY] = true },
					Authorized = WorkflowApiPolicyNames.All.ToDictionary(static policy => policy, static _ => true, StringComparer.Ordinal),
				}),
				"GET /v1/api/default/workflows" => Json(new WorkflowPageResponse { Instances = [_instance] }),
				"GET /v1/api/default/workflows/i-1" => Json(_instance),
				"GET /v1/api/default/workflows/i-1/executions" => "[]",
				"POST /v1/api/default/workflows/i-1/terminate" => "accepted",
				_ => null,
			};

			return Task.FromResult(new HttpResponseMessage(body is null ? HttpStatusCode.NotFound : HttpStatusCode.OK)
			{
				RequestMessage = request,
				Content = new StringContent(body ?? string.Empty, Encoding.UTF8, "application/json"),
			});
		}

		private static string Json<T>(T value) => JsonSerializer.Serialize(value, JsonSerializerOptions.Web);
	}
}
