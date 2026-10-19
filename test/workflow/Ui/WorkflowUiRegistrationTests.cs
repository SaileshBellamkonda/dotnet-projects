// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Live;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers what <see cref="WorkflowUiServiceCollectionExtensions.AddWorkflowUi"/> registers and refuses, and the addresses
/// of <see cref="WorkflowUiUrls"/>.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowUiRegistrationTests
{
	[Fact]
	public void TheModule_HasAScopedResolverOfItsNavigationLinks()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(WorkflowUiTestContext.Configuration());
		services.AddScoped<NavigationManager>(static _ => new TestNavigation());
		using ServiceProvider provider = services.BuildServiceProvider();
		using IServiceScope first = provider.CreateScope();
		using IServiceScope second = provider.CreateScope();

		IUiNavLinkResolver resolver = Assert.Single(first.ServiceProvider.GetServices<IUiNavLinkResolver>());

		Assert.Equal(WorkflowUiModule.ID, resolver.ModuleId);
		Assert.Same(resolver, Assert.Single(first.ServiceProvider.GetServices<IUiNavLinkResolver>()));
		Assert.NotSame(resolver, Assert.Single(second.ServiceProvider.GetServices<IUiNavLinkResolver>()));
	}

	private sealed class TestNavigation : NavigationManager
	{
		public TestNavigation() => Initialize("http://localhost/", "http://localhost/");

		protected override void NavigateToCore(string uri, NavigationOptions options) => Uri = ToAbsoluteUri(uri).AbsoluteUri;
	}

	[Fact]
	public void TheModule_PutsTheHubSwitcherIntoTheHeader()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(WorkflowUiTestContext.Configuration());
		using ServiceProvider provider = services.BuildServiceProvider();

		UiModule module = Assert.Single(provider.GetServices<UiModule>());

		Assert.Equal(typeof(WorkflowHubSwitcher), Assert.Single(module.HeaderItems).Component);
	}

	[Fact]
	public void TheModule_BringsItsPagesNavigationAndStyleSheet()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(WorkflowUiTestContext.Configuration());
		using ServiceProvider provider = services.BuildServiceProvider();

		UiModule module = Assert.Single(provider.GetServices<UiModule>());

		Assert.Equal(WorkflowUiModule.ID, module.Id);
		Assert.NotEqual(typeof(WorkflowListPage).Assembly, module.Assembly);
		Assert.Contains(module.Assembly.GetExportedTypes(), static type => type.BaseType == typeof(WorkflowListPage));
		Assert.Equal(["workflow"], module.RoutePrefixes);
		Assert.Equal(
			[
				"workflow/hubs/default",
				"workflow/hubs/default/instances",
				"workflow/hubs/default/runs",
				"workflow/hubs/default/entities",
				"workflow/hubs/default/workers",
				"workflow/admin/hubs",
				"workflow/admin/keys",
				"workflow/admin/maintenance",
			],
			module.NavItems.Select(static item => item.Href));
		Assert.Equal(
			[
				WorkflowUiPermissions.HUB,
				WorkflowUiPermissions.INSTANCES,
				WorkflowUiPermissions.RUNS,
				WorkflowUiPermissions.ENTITIES,
				WorkflowUiPermissions.WORKERS,
				WorkflowUiPermissions.ADMIN_HUBS,
				WorkflowUiPermissions.ADMIN_KEYS,
				WorkflowUiPermissions.ADMIN_MAINTENANCE,
			],
			module.NavItems.Select(static item => item.RequiredPermission));
		Assert.Equal([true, false, false, false, false, false, false, false], module.NavItems.Select(static item => item.MatchExact));
		Assert.Equal(["_content/GoldBull.Workflow.Ui/workflow-ui.css"], module.StyleSheets);
	}

	[Fact]
	public void ThePageClasses_CarryNoRouteOfTheirOwn()
	{
		Type[] routed = [.. typeof(WorkflowListPage).Assembly.GetExportedTypes().Where(static type => type.IsDefined(typeof(RouteAttribute), inherit: false))];

		Assert.Empty(routed);
	}

	[Fact]
	public void TheModuleAssembly_RoutesTheWorkflowPagesBelowTheBase()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(WorkflowUiTestContext.Configuration(), static options => options.BasePath = "ops/wf");
		using ServiceProvider provider = services.BuildServiceProvider();

		UiModule module = Assert.Single(provider.GetServices<UiModule>());

		Assert.Equal(
			[
				"/ops/wf",
				"/ops/wf/admin/hubs",
				"/ops/wf/admin/keys",
				"/ops/wf/admin/maintenance",
				"/ops/wf/hubs",
				"/ops/wf/hubs/{Hub}",
				"/ops/wf/hubs/{Hub}/entities",
				"/ops/wf/hubs/{Hub}/entities/cleanup",
				"/ops/wf/hubs/{Hub}/entities/{EntityName}/{*EntityKey}",
				"/ops/wf/hubs/{Hub}/instances",
				"/ops/wf/hubs/{Hub}/instances/{*InstanceId}",
				"/ops/wf/hubs/{Hub}/runs",
				"/ops/wf/hubs/{Hub}/start",
				"/ops/wf/hubs/{Hub}/workers",
			],
			module.Assembly.GetExportedTypes()
				.SelectMany(static type => type.GetCustomAttributes<RouteAttribute>(inherit: false))
				.Select(static route => route.Template)
				.Order(StringComparer.Ordinal));
	}

	[Fact]
	public void AtTheApplicationBase_TheEntryIsHubsAlone_AndTheRootAddressIsLeftToTheShell()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(WorkflowUiTestContext.Configuration(), static options => options.BasePath = string.Empty);
		using ServiceProvider provider = services.BuildServiceProvider();

		UiModule module = Assert.Single(provider.GetServices<UiModule>());
		string[] templates = [.. module.Assembly.GetExportedTypes()
			.SelectMany(static type => type.GetCustomAttributes<RouteAttribute>(inherit: false))
			.Select(static route => route.Template)];

		Assert.Contains("/hubs", templates);
		Assert.Contains("/hubs/{Hub}", templates);
		Assert.DoesNotContain("/", templates);
		Assert.Equal(13, templates.Length);
	}

	[Fact]
	public void ABasePathSetInCode_GivesAnotherAssemblyThanTheDefault()
	{
		ServiceCollection first = new();
		first.AddWorkflowUi(WorkflowUiTestContext.Configuration());
		ServiceCollection second = new();
		second.AddWorkflowUi(WorkflowUiTestContext.Configuration(), static options => options.BasePath = "ops/wf");
		using ServiceProvider firstProvider = first.BuildServiceProvider();
		using ServiceProvider secondProvider = second.BuildServiceProvider();

		Assert.NotEqual(
			Assert.Single(firstProvider.GetServices<UiModule>()).Assembly,
			Assert.Single(secondProvider.GetServices<UiModule>()).Assembly);
	}

	[Fact]
	public void TheModule_OffersCommandsThatEachNeedAPermission()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(WorkflowUiTestContext.Configuration(), static options => options.BasePath = "ops");
		using ServiceProvider provider = services.BuildServiceProvider();

		IReadOnlyList<UiCommand> commands = Assert.Single(provider.GetServices<UiModule>()).Commands;

		Assert.Equal(
			["ops/hubs/default/start", "ops/hubs/default/instances?status=Running", "ops/hubs/default/instances?status=Failed", "ops/hubs/default/entities/cleanup"],
			commands.Select(static command => command.Href));
		Assert.Equal(
			[WorkflowApiPolicyNames.WORKFLOWS_CREATE, WorkflowUiPermissions.INSTANCES, WorkflowUiPermissions.INSTANCES, WorkflowApiPolicyNames.ENTITIES_CLEAN],
			commands.Select(static command => Assert.Single(command.RequiredPermissions)));
	}

	[Fact]
	public void ABasePathSetInCode_MovesTheNavigationAndTheAddresses()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(WorkflowUiTestContext.Configuration(), static options => options.BasePath = "/ops/wf/");
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal(
			[
				"ops/wf/hubs/default",
				"ops/wf/hubs/default/instances",
				"ops/wf/hubs/default/runs",
				"ops/wf/hubs/default/entities",
				"ops/wf/hubs/default/workers",
				"ops/wf/admin/hubs",
				"ops/wf/admin/keys",
				"ops/wf/admin/maintenance",
			],
			Assert.Single(provider.GetServices<UiModule>()).NavItems.Select(static item => item.Href));
		Assert.Equal("ops/wf/hubs/default/start", provider.GetRequiredService<WorkflowUiUrls>().ForHub("default").Start);
	}

	[Fact]
	public void Options_BindFromTheWorkflowUiSection()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(WorkflowUiTestContext.Configuration(("WorkflowUi:DefaultTaskHub", "wasm-hub")));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal("wasm-hub", provider.GetRequiredService<IOptions<WorkflowUiOptions>>().Value.DefaultTaskHub);
	}

	[Fact]
	public void TheApi_IsDescribedByItsAddressScopesAndResource()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(WorkflowUiTestContext.Configuration(
			("WorkflowApi:BaseAddress", "https://api.test/"),
			("WorkflowApi:Scopes", "workflow.discovery.read  workflow.workflows.list"),
			("WorkflowApi:Resource", "urn:workflow")));
		using ServiceProvider provider = services.BuildServiceProvider();

		UiDownstreamApi api = Assert.Single(provider.GetServices<UiDownstreamApi>());

		Assert.Equal(WorkflowUiModule.API_NAME, api.Name);
		Assert.Equal(new Uri("https://api.test/"), api.ServerBaseAddress);
		Assert.Equal(["workflow.discovery.read", "workflow.workflows.list"], api.Scopes);
		Assert.Equal("urn:workflow", api.Resource);
	}

	[Fact]
	public void TheRequestTimeout_IsThirtySecondsUnlessTheWorkflowApiSectionSaysOtherwise()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(WorkflowUiTestContext.Configuration());
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal(TimeSpan.FromSeconds(30), provider.GetRequiredService<IOptions<WorkflowApiClientOptions>>().Value.RequestTimeout);
	}

	[Fact]
	public void TheRequestTimeout_BindsFromTheWorkflowApiSection()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(WorkflowUiTestContext.Configuration(("WorkflowApi:RequestTimeout", "00:01:30")));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal(TimeSpan.FromSeconds(90), provider.GetRequiredService<IOptions<WorkflowApiClientOptions>>().Value.RequestTimeout);
	}

	[Fact]
	public void TheLongRequestTimeout_IsTenMinutesUnlessTheWorkflowApiSectionSaysOtherwise()
	{
		ServiceCollection defaults = new();
		defaults.AddWorkflowUi(WorkflowUiTestContext.Configuration());
		ServiceCollection configured = new();
		configured.AddWorkflowUi(WorkflowUiTestContext.Configuration(("WorkflowApi:LongRequestTimeout", "00:20:00")));
		using ServiceProvider defaultProvider = defaults.BuildServiceProvider();
		using ServiceProvider configuredProvider = configured.BuildServiceProvider();

		Assert.Equal(TimeSpan.FromMinutes(10), defaultProvider.GetRequiredService<IOptions<WorkflowApiClientOptions>>().Value.LongRequestTimeout);

		WorkflowApiClientOptions options = configuredProvider.GetRequiredService<IOptions<WorkflowApiClientOptions>>().Value;
		Assert.Equal(TimeSpan.FromMinutes(20), options.LongRequestTimeout);
		Assert.Equal(TimeSpan.FromSeconds(30), options.RequestTimeout);
	}

	[Theory]
	[InlineData("00:00:00")]
	[InlineData("-00:00:05")]
	[InlineData("01:00:00.001")]
	public void ALongRequestTimeoutThatIsNotAccepted_IsRefusedWhenTheOptionsAreRead(string value)
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(WorkflowUiTestContext.Configuration(("WorkflowApi:LongRequestTimeout", value)));
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException error = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IOptions<WorkflowApiClientOptions>>().Value);

		Assert.Contains("WorkflowApi:LongRequestTimeout", error.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("00:00:00")]
	[InlineData("-00:00:05")]
	[InlineData("00:10:00.001")]
	public void ARequestTimeoutThatIsNotAccepted_IsRefusedWhenTheOptionsAreRead(string value)
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(WorkflowUiTestContext.Configuration(("WorkflowApi:RequestTimeout", value)));
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException error = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IOptions<WorkflowApiClientOptions>>().Value);

		Assert.Contains("WorkflowApi:RequestTimeout", error.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void TheApi_IsCalledThroughOneTimeoutHandler_AndTheHttpClientDoesNotCutRequestsEarlierOrLater()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(WorkflowUiTestContext.Configuration());
		using ServiceProvider provider = services.BuildServiceProvider();

		using HttpClient http = provider.GetRequiredService<IHttpClientFactory>().CreateClient(WorkflowUiModule.API_NAME);

		Assert.Single(Pipeline(provider).OfType<WorkflowApiTimeoutHandler>());
		Assert.Equal(Timeout.InfiniteTimeSpan, http.Timeout);
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2025:Do not pass 'IDisposable' instances into unawaited tasks",
		Justification = "The request is awaited, through Assert.ThrowsAsync, before the test ends and it is disposed.")]
	public async Task TheApi_ThatNeverAnswers_FailsTheCallAtTheConfiguredTimeoutAsATransportFailure()
	{
		ManualClock clock = new(DateTimeOffset.UnixEpoch);
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(clock);
		services.AddWorkflowUi(WorkflowUiTestContext.Configuration(("WorkflowApi:RequestTimeout", "00:00:10")));
		using SilentHandler api = new();
		SilentApi(services, api);
		using ServiceProvider provider = services.BuildServiceProvider();
		using HttpMessageInvoker invoker = new(provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(WorkflowUiModule.API_NAME), disposeHandler: true);
		using HttpRequestMessage request = new(HttpMethod.Get, "https://workflow.test/v1/api/hubs");

		Task<HttpResponseMessage> call = invoker.SendAsync(request, Xunit.TestContext.Current.CancellationToken);
		await api.Started.ConfigureAwait(true);
		clock.Advance(TimeSpan.FromSeconds(9));
		Assert.False(call.IsCompleted);
		clock.Advance(TimeSpan.FromSeconds(1));

		HttpRequestException error = await Assert.ThrowsAsync<HttpRequestException>(() => call).ConfigureAwait(true);

		Assert.Equal("The workflow API did not answer within 10 seconds.", error.Message);
		Assert.IsType<WorkflowApiTimeoutException>(error.InnerException);
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2025:Do not pass 'IDisposable' instances into unawaited tasks",
		Justification = "The request is awaited, through Assert.ThrowsAnyAsync, before the test ends and it is disposed.")]
	public async Task TheApi_StreamOfEvents_IsNotCutByTheTimeout()
	{
		ManualClock clock = new(DateTimeOffset.UnixEpoch);
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(clock);
		services.AddWorkflowUi(WorkflowUiTestContext.Configuration(("WorkflowApi:RequestTimeout", "00:00:10")));
		using SilentHandler api = new();
		SilentApi(services, api);
		using ServiceProvider provider = services.BuildServiceProvider();
		using HttpMessageInvoker invoker = new(provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(WorkflowUiModule.API_NAME), disposeHandler: true);
		using HttpRequestMessage request = new(HttpMethod.Get, "https://workflow.test/v1/api/default/workflows/order-1/events");
		request.Headers.Accept.Add(new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("text/event-stream"));
		using CancellationTokenSource reader = CancellationTokenSource.CreateLinkedTokenSource(Xunit.TestContext.Current.CancellationToken);

		Task<HttpResponseMessage> call = invoker.SendAsync(request, reader.Token);

		// Only once the request has reached the network can it be said that no timer was armed for it.
		await api.Started.ConfigureAwait(true);
		Assert.Equal(0, clock.PendingTimers);
		clock.Advance(TimeSpan.FromMinutes(5));
		Assert.False(call.IsCompleted);

		// Only its reader ends it.
		await reader.CancelAsync().ConfigureAwait(true);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call).ConfigureAwait(true);
	}

	[Fact]
	public void AHostWithoutADefaultTaskHub_IsRefusedWhenTheOptionsAreRead()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(WorkflowUiTestContext.Configuration(("WorkflowUi:DefaultTaskHub", null)));
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException error = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IOptions<WorkflowUiOptions>>().Value);

		Assert.Contains("WorkflowUi:DefaultTaskHub", error.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("a/b")]
	[InlineData("a\\b")]
	[InlineData("..")]
	[InlineData(".")]
	public void ADefaultTaskHubThatCannotBeAddressed_IsRefusedWhenTheOptionsAreRead(string hub)
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(WorkflowUiTestContext.Configuration(("WorkflowUi:DefaultTaskHub", hub)));
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException error = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IOptions<WorkflowUiOptions>>().Value);

		Assert.Contains("WorkflowUi:DefaultTaskHub", error.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void AServerWithoutTheAddressOfTheApi_IsRefused()
	{
		ServiceCollection services = new();

		InvalidOperationException error = Assert.Throws<InvalidOperationException>(
			() => services.AddWorkflowUi(WorkflowUiTestContext.Configuration(("WorkflowApi:BaseAddress", null))));

		Assert.Contains("WorkflowApi:BaseAddress", error.Message, StringComparison.Ordinal);
	}

	// The handlers that the factory puts around the primary handler of the API's named client, outermost first.
	private static List<DelegatingHandler> Pipeline(ServiceProvider provider)
	{
		List<DelegatingHandler> handlers = [];
		HttpMessageHandler? handler = provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(WorkflowUiModule.API_NAME);

		while (handler is DelegatingHandler delegating)
		{
			handlers.Add(delegating);
			handler = delegating.InnerHandler;
		}

		return handlers;
	}

	// Puts an API that never answers where the network would be, whatever the primary handler of the client was.
	private static void SilentApi(ServiceCollection services, SilentHandler api)
		=> services.Configure<HttpClientFactoryOptions>(
			WorkflowUiModule.API_NAME,
			options => options.HttpMessageHandlerBuilderActions.Add(builder => builder.PrimaryHandler = api));

	/// <summary>An API that does not answer until the request is cancelled.</summary>
	private sealed class SilentHandler : HttpMessageHandler
	{
		private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

		/// <summary>Gets a task that completes when a request has reached the handler.</summary>
		public Task Started => _started.Task;

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			_started.TrySetResult();
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);

			throw new InvalidOperationException("Unreachable: the delay only ends when the request is cancelled.");
		}
	}

	[Theory]
	[InlineData("workflow?hub=1")]
	[InlineData("workflow#top")]
	[InlineData("https://elsewhere.test/workflow")]
	public void ABasePathThatIsNotARelativePath_IsRefused(string basePath)
		=> Assert.Throws<ArgumentException>(() => new WorkflowUiUrls(basePath));

	[Fact]
	public void Addresses_AreRelativeAndEscapedOneSegmentAtATime()
	{
		WorkflowHubUrls urls = new WorkflowUiUrls("workflow").ForHub("my hub");

		Assert.Equal("workflow/hubs/my%20hub/instances", urls.Instances);
		Assert.Equal("workflow/hubs/my%20hub/instances/a%20b%231/c%3Fd", urls.Instance("a b#1/c?d"));
		Assert.Equal("workflow/hubs/my%20hub/entities/count%20er/a/b", urls.Entity("count er", "a/b"));
		Assert.Equal("workflow/hubs/my%20hub/entities/cleanup", urls.EntityCleanup);
		// What an API reports is linked as it is, never refused.
		Assert.Equal("workflow/hubs/my%20hub/entities/counter/", urls.Entity("counter", string.Empty));
	}

	[Fact]
	public void AnEmptyBasePath_PutsTheScreensAtTheApplicationBase()
	{
		WorkflowUiUrls urls = new("/");

		Assert.Equal("hubs/default/instances", urls.ForHub("default").Instances);
		Assert.Equal("admin/keys", urls.AdminKeys);
		// The entry is never the empty address: that one belongs to the shell.
		Assert.Equal("hubs", urls.Dashboard);
		Assert.Equal("ops/wf", new WorkflowUiUrls("/ops/wf/").Dashboard);
	}

	[Fact]
	public void ByDefault_TheScreensAreAtTheApplicationBase()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(WorkflowUiTestContext.Configuration(("WorkflowUi:BasePath", null)));
		using ServiceProvider provider = services.BuildServiceProvider();

		UiModule module = Assert.Single(provider.GetServices<UiModule>());
		WorkflowUiUrls urls = provider.GetRequiredService<WorkflowUiUrls>();

		Assert.Empty(module.RoutePrefixes);
		Assert.Equal(string.Empty, urls.BasePath);
		Assert.Equal("hubs", urls.Dashboard);
		Assert.Equal("hubs/default", module.NavItems[0].Href);
		Assert.Equal("hubs/default/instances", module.NavItems[1].Href);
		Assert.Equal("hubs/default/start", module.Commands[0].Href);
		Assert.Equal(string.Empty, new WorkflowUiOptions().BasePath);
	}

	[Theory]
	[InlineData("a/b")]
	[InlineData("..")]
	public void WithoutAnAddressableDefaultHub_TheHubBoundEntriesLeadToTheEntryAddress(string hub)
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(WorkflowUiTestContext.Configuration(("WorkflowUi:DefaultTaskHub", hub)));
		using ServiceProvider provider = services.BuildServiceProvider();

		UiModule module = Assert.Single(provider.GetServices<UiModule>());

		Assert.Equal(
			["workflow", "workflow", "workflow", "workflow", "workflow", "workflow/admin/hubs", "workflow/admin/keys", "workflow/admin/maintenance"],
			module.NavItems.Select(static item => item.Href));
		Assert.All(module.Commands, static command => Assert.Equal("workflow", command.Href));
	}
}
