// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

using Refit;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Covers the request timeout of the workflow API clients as a host gets it: the options that hold it, their validation and
/// binding, and the handler pipeline that the registrations of the clients build.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowApiClientRequestTimeoutTests
{
	[Fact]
	public void TheTimeout_IsThirtySecondsUnlessConfigured()
	{
		Assert.Equal(TimeSpan.FromSeconds(30), new WorkflowApiClientOptions().RequestTimeout);
		Assert.Equal(TimeSpan.FromSeconds(30), WorkflowApiClientOptions.DefaultRequestTimeout);
		Assert.Equal(TimeSpan.FromMinutes(10), WorkflowApiClientOptions.MaximumRequestTimeout);
		Assert.Equal("WorkflowApi", WorkflowApiClientOptions.SECTION_NAME);
	}

	[Fact]
	public void TheLongTimeout_IsTenMinutesUnlessConfigured()
	{
		Assert.Equal(TimeSpan.FromMinutes(10), new WorkflowApiClientOptions().LongRequestTimeout);
		Assert.Equal(TimeSpan.FromMinutes(10), WorkflowApiClientOptions.DefaultLongRequestTimeout);
		Assert.Equal(TimeSpan.FromHours(1), WorkflowApiClientOptions.MaximumLongRequestTimeout);
	}

	[Theory]
	[InlineData("00:20:00", 1200)]
	[InlineData("1:00:00", 3600)]
	[InlineData("00:00:00.5", 0.5)]
	public void TheLongTimeout_BindsFromTheWorkflowApiSection_AndLeavesTheStandardOneAlone(string value, double seconds)
	{
		ServiceCollection services = new();
		services.Configure<WorkflowApiClientOptions>(Configuration(("WorkflowApi:LongRequestTimeout", value)).GetSection(WorkflowApiClientOptions.SECTION_NAME));
		services.AddHttpClient("api").AddWorkflowApiRequestTimeout();
		using ServiceProvider provider = services.BuildServiceProvider();

		WorkflowApiClientOptions options = provider.GetRequiredService<IOptions<WorkflowApiClientOptions>>().Value;

		Assert.Equal(TimeSpan.FromSeconds(seconds), options.LongRequestTimeout);
		Assert.Equal(TimeSpan.FromSeconds(30), options.RequestTimeout);
	}

	[Theory]
	[InlineData("00:00:00")]
	[InlineData("-00:00:01")]
	[InlineData("01:00:00.001")]
	[InlineData("1.00:00:00")]
	public void ALongTimeoutThatIsNotAccepted_IsRefusedWhenTheOptionsAreRead_NamingTheSetting(string value)
	{
		ServiceCollection services = new();
		services.Configure<WorkflowApiClientOptions>(Configuration(("WorkflowApi:LongRequestTimeout", value)).GetSection(WorkflowApiClientOptions.SECTION_NAME));
		services.AddHttpClient("api").AddWorkflowApiRequestTimeout();
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException error = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IOptions<WorkflowApiClientOptions>>().Value);

		Assert.Contains("WorkflowApi:LongRequestTimeout", error.Message, StringComparison.Ordinal);
		Assert.Contains("60 minutes", error.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("WorkflowApi:RequestTimeout", error.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void BothTimeoutsThatAreNotAccepted_AreNamed()
	{
		ServiceCollection services = new();
		services.Configure<WorkflowApiClientOptions>(static options =>
		{
			options.RequestTimeout = TimeSpan.Zero;
			options.LongRequestTimeout = TimeSpan.FromHours(2);
		});
		services.AddHttpClient("api").AddWorkflowApiRequestTimeout();
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException error = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IOptions<WorkflowApiClientOptions>>().Value);

		Assert.Contains("WorkflowApi:RequestTimeout", error.Message, StringComparison.Ordinal);
		Assert.Contains("WorkflowApi:LongRequestTimeout", error.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void TheOperationsThatRunLong_AreMarkedOnTheClientInterfaces_AndNoOthers()
	{
		// The decision, operation by operation. A call that works through many rows or partitions in one request is long; a read
		// that is paged or aggregated, and a call that touches one instance or one entity, is not.
		string[] marked =
		[
			.. new[] { typeof(IWorkflowApiClient), typeof(IWorkflowAdminApiClient), typeof(IWorkflowApprovalApiClient) }
				.SelectMany(static client => client.GetMethods()
					.Where(static method => method.GetCustomAttributes<HeadersAttribute>().Any(static headers => headers.Headers.Contains("X-GoldBull-Request-Timeout: long", StringComparer.Ordinal)))
					.Select(method => $"{client.Name}.{method.Name}"))
				.Order(StringComparer.Ordinal),
		];

		Assert.Equal(
			[
				"IWorkflowAdminApiClient.DeleteHubAsync",
				"IWorkflowAdminApiClient.RunMaintenanceAsync",
				"IWorkflowApiClient.ApplyEntityCleanupAsync",
				"IWorkflowApiClient.ListEntitiesForCleanupAsync",
				"IWorkflowApiClient.PurgeWorkflowsAsync",
				"IWorkflowApiClient.ResumeWorkflowsAsync",
				"IWorkflowApiClient.SuspendWorkflowsAsync",
				"IWorkflowApiClient.TerminateWorkflowsAsync",
			],
			marked);
	}

	[Fact]
	public async Task AMaintenanceCall_IsNotCutAtTheStandardTimeout_ButAtTheLongOne_AndTheMarkerNeverLeaves()
	{
		ManualTimeProvider clock = new();
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(clock);
		using RecordingHandler api = new();
		services.AddWorkflowAdminApiClient(new Uri("https://workflow.test/"))
			.ConfigurePrimaryHttpMessageHandler(() => api);
		using ServiceProvider provider = services.BuildServiceProvider();
		IWorkflowAdminApiClient client = provider.GetRequiredService<IWorkflowAdminApiClient>();

		Task<ApiResponse<string>> call = client.RunMaintenanceAsync("default", TestContext.Current.CancellationToken);
		await api.Started.ConfigureAwait(true);

		// What the API receives: no marker, and the interface's own Accept still there beside it.
		Assert.DoesNotContain("X-GoldBull-Request-Timeout", api.HeaderNames);
		Assert.Contains("application/json", api.Accept);

		clock.Advance(WorkflowApiClientOptions.DefaultRequestTimeout);
		clock.Advance(WorkflowApiClientOptions.DefaultLongRequestTimeout - WorkflowApiClientOptions.DefaultRequestTimeout - TimeSpan.FromSeconds(1));
		Assert.False(call.IsCompleted);

		clock.Advance(TimeSpan.FromSeconds(1));
		using ApiResponse<string> response = await call.ConfigureAwait(true);

		ApiRequestException error = Assert.IsType<ApiRequestException>(response.Error);
		WorkflowApiTimeoutException timeout = Assert.IsType<WorkflowApiTimeoutException>(Assert.IsType<HttpRequestException>(error.InnerException).InnerException);
		Assert.Equal(WorkflowApiClientOptions.DefaultLongRequestTimeout, timeout.Limit);
		Assert.Equal("600 seconds", timeout.WaitedFor);
	}

	[Fact]
	public async Task AnOrdinaryCall_OfTheSameClientRegistration_IsStillCutAtTheStandardTimeout()
	{
		ManualTimeProvider clock = new();
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(clock);
		using RecordingHandler api = new();
		services.AddWorkflowApiClient(new Uri("https://workflow.test/"))
			.ConfigurePrimaryHttpMessageHandler(() => api);
		using ServiceProvider provider = services.BuildServiceProvider();
		IWorkflowApiClient client = provider.GetRequiredService<IWorkflowApiClient>();

		Task<ApiResponse<HubListResponse>> call = client.ListHubsAsync(TestContext.Current.CancellationToken);
		await api.Started.ConfigureAwait(true);
		clock.Advance(WorkflowApiClientOptions.DefaultRequestTimeout);
		using ApiResponse<HubListResponse> response = await call.ConfigureAwait(true);

		Assert.Equal(WorkflowApiClientOptions.DefaultRequestTimeout, Assert.IsType<WorkflowApiTimeoutException>(Assert.IsType<HttpRequestException>(Assert.IsType<ApiRequestException>(response.Error).InnerException).InnerException).Limit);
	}

	[Theory]
	[InlineData("00:00:45", 45)]
	[InlineData("0:01:30", 90)]
	[InlineData("00:10:00", 600)]
	[InlineData("00:00:00.5", 0.5)]
	public void TheTimeout_BindsFromTheWorkflowApiSection(string value, double seconds)
	{
		ServiceCollection services = new();
		services.Configure<WorkflowApiClientOptions>(Configuration(("WorkflowApi:RequestTimeout", value)).GetSection(WorkflowApiClientOptions.SECTION_NAME));
		services.AddHttpClient("api").AddWorkflowApiRequestTimeout();
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal(TimeSpan.FromSeconds(seconds), provider.GetRequiredService<IOptions<WorkflowApiClientOptions>>().Value.RequestTimeout);
	}

	[Fact]
	public void WithoutASetting_TheDefaultHolds_WhateverElseTheSectionSays()
	{
		// The section also holds the address of the API, the scopes of its token and, in a host that serves the API, its own options.
		ServiceCollection services = new();
		services.Configure<WorkflowApiClientOptions>(Configuration(
			("WorkflowApi:BaseAddress", "https://workflow.test/"),
			("WorkflowApi:EnableStore", "true")).GetSection(WorkflowApiClientOptions.SECTION_NAME));
		services.AddHttpClient("api").AddWorkflowApiRequestTimeout();
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal(TimeSpan.FromSeconds(30), provider.GetRequiredService<IOptions<WorkflowApiClientOptions>>().Value.RequestTimeout);
	}

	[Theory]
	[InlineData("00:00:00")]
	[InlineData("-00:00:01")]
	[InlineData("00:10:00.001")]
	[InlineData("1.00:00:00")]
	public void ATimeoutThatIsNotAccepted_IsRefusedWhenTheOptionsAreRead_NamingTheSetting(string value)
	{
		ServiceCollection services = new();
		services.Configure<WorkflowApiClientOptions>(Configuration(("WorkflowApi:RequestTimeout", value)).GetSection(WorkflowApiClientOptions.SECTION_NAME));
		services.AddHttpClient("api").AddWorkflowApiRequestTimeout();
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException error = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IOptions<WorkflowApiClientOptions>>().Value);

		Assert.Contains("WorkflowApi:RequestTimeout", error.Message, StringComparison.Ordinal);
		Assert.Contains("10 minutes", error.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void ATimeoutSetInCode_IsValidatedLikeOneFromTheConfiguration()
	{
		ServiceCollection services = new();
		services.Configure<WorkflowApiClientOptions>(static options => options.RequestTimeout = Timeout.InfiniteTimeSpan);
		services.AddWorkflowApiClient(new Uri("https://workflow.test/"));
		using ServiceProvider provider = services.BuildServiceProvider();

		// An infinite wait is exactly what this timeout exists to prevent.
		Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<WorkflowApiClientOptions>>().Value);
	}

	[Fact]
	public void TheValidator_IsRegisteredOnce_WhateverTheNumberOfClients()
	{
		ServiceCollection services = new();
		services.AddWorkflowApiClient(new Uri("https://workflow.test/"));
		services.AddWorkflowAdminApiClient(new Uri("https://workflow.test/"));
		services.AddWorkflowApprovalApiClient(new Uri("https://workflow.test/"));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Single(provider.GetServices<IValidateOptions<WorkflowApiClientOptions>>());
	}

	[Fact]
	public void TheBuilderExtension_RefusesAMissingBuilder()
		=> Assert.Throws<ArgumentNullException>(() => WorkflowApiClientHttpClientBuilderExtensions.AddWorkflowApiRequestTimeout(null!));

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void EveryRegisteredClient_HasTheTimeoutHandlerInItsPipeline_AndLeavesTheHttpClientTimeoutInfinite(int which)
	{
		ServiceCollection services = new();
		IHttpClientBuilder builder = which switch
		{
			0 => services.AddWorkflowApiClient(new Uri("https://workflow.test/")),
			1 => services.AddWorkflowAdminApiClient(new Uri("https://workflow.test/")),
			_ => services.AddWorkflowApprovalApiClient(new Uri("https://workflow.test/")),
		};
		using ServiceProvider provider = services.BuildServiceProvider();

		using HttpClient http = provider.GetRequiredService<IHttpClientFactory>().CreateClient(builder.Name);

		Assert.Single(HandlersOf<WorkflowApiTimeoutHandler>(provider, builder.Name));
		Assert.Equal(Timeout.InfiniteTimeSpan, http.Timeout);
	}

	[Fact]
	public void TheHttpClientTimeoutThatTheHostSets_Wins()
	{
		// The registration only keeps the HttpClient from cutting requests on its own; a host that wants it back says so.
		ServiceCollection services = new();
		IHttpClientBuilder builder = services.AddWorkflowApiClient(new Uri("https://workflow.test/"), static client => client.Timeout = TimeSpan.FromSeconds(5));
		using ServiceProvider provider = services.BuildServiceProvider();

		using HttpClient http = provider.GetRequiredService<IHttpClientFactory>().CreateClient(builder.Name);

		Assert.Equal(TimeSpan.FromSeconds(5), http.Timeout);
	}

	[Fact]
	public void TheHandlers_AHostAddsLater_RunInsideTheTimeout()
	{
		// So that the limit covers whatever they wait for, such as a token.
		ServiceCollection services = new();
		services.AddTransient(static _ => new MarkerHandler());
		IHttpClientBuilder builder = services.AddWorkflowApiClient(new Uri("https://workflow.test/")).AddHttpMessageHandler<MarkerHandler>();
		using ServiceProvider provider = services.BuildServiceProvider();

		List<DelegatingHandler> handlers = Pipeline(provider, builder.Name);
		int timeout = handlers.FindIndex(static handler => handler is WorkflowApiTimeoutHandler);
		int marker = handlers.FindIndex(static handler => handler is MarkerHandler);

		Assert.InRange(timeout, 0, int.MaxValue);
		Assert.True(timeout < marker, "The timeout handler has to be outside the host's own handler.");
	}

	[Fact]
	public async Task ARegisteredClient_AgainstAnApiThatNeverAnswers_ReportsATimeoutAsAFailureToReachIt()
	{
		ManualTimeProvider clock = new();
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(clock);
		services.Configure<WorkflowApiClientOptions>(static options => options.RequestTimeout = TimeSpan.FromSeconds(10));
		services.AddWorkflowApiClient(new Uri("https://workflow.test/"))
			.ConfigurePrimaryHttpMessageHandler(static () => new SilentHandler());
		using ServiceProvider provider = services.BuildServiceProvider();
		IWorkflowApiClient client = provider.GetRequiredService<IWorkflowApiClient>();

		Task<ApiResponse<HubListResponse>> call = client.ListHubsAsync(TestContext.Current.CancellationToken);
		await WaitForATimerAsync(clock).ConfigureAwait(true);
		clock.Advance(TimeSpan.FromSeconds(9));
		Assert.False(call.IsCompleted);
		clock.Advance(TimeSpan.FromSeconds(1));
		using ApiResponse<HubListResponse> response = await call.ConfigureAwait(true);

		// What a screen sees: a response with no status and a transport failure that says what happened, not a
		// cancellation that it would take for the user leaving.
		Assert.False(response.IsSuccessStatusCode);
		ApiRequestException error = Assert.IsType<ApiRequestException>(response.Error);
		HttpRequestException transport = Assert.IsType<HttpRequestException>(error.InnerException);
		Assert.Equal("The workflow API did not answer within 10 seconds.", transport.Message);
		Assert.IsType<WorkflowApiTimeoutException>(transport.InnerException);
	}

	[Fact]
	public async Task ARegisteredClient_LeavesTheStreamOfEventsToItsReader()
	{
		ManualTimeProvider clock = new();
		TaskCompletionSource<HttpResponseMessage> opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(clock);
		using WaitingHandler api = new(opened.Task);
		services.AddWorkflowApiClient(new Uri("https://workflow.test/"))
			.ConfigurePrimaryHttpMessageHandler(() => api);
		using ServiceProvider provider = services.BuildServiceProvider();
		IWorkflowApiClient client = provider.GetRequiredService<IWorkflowApiClient>();
		using CancellationTokenSource reader = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

		Task<HttpResponseMessage> call = client.OpenWorkflowEventsAsync("default", "order-1", reader.Token);

		// Only once the request has reached the network can it be said that no timer was armed for it.
		await api.Started.ConfigureAwait(true);
		Assert.Equal(0, clock.PendingTimers);

		clock.Advance(WorkflowApiClientOptions.MaximumRequestTimeout * 2);
		Assert.False(call.IsCompleted);

		using HttpResponseMessage stream = new(HttpStatusCode.OK);
		opened.SetResult(stream);

		Assert.Same(stream, await call.ConfigureAwait(true));
	}

	private static IConfigurationRoot Configuration(params (string Key, string? Value)[] settings)
		=> new ConfigurationBuilder().AddInMemoryCollection(settings.ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal)).Build();

	/// <summary>Reads the handlers that the factory puts around the primary handler of a named client, outermost first.</summary>
	private static List<DelegatingHandler> Pipeline(ServiceProvider provider, string name)
	{
		List<DelegatingHandler> handlers = [];
		HttpMessageHandler? handler = provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(name);

		while (handler is DelegatingHandler delegating)
		{
			handlers.Add(delegating);
			handler = delegating.InnerHandler;
		}

		return handlers;
	}

	private static List<THandler> HandlersOf<THandler>(ServiceProvider provider, string name)
		where THandler : DelegatingHandler
		=> [.. Pipeline(provider, name).OfType<THandler>()];

	// The call arms its timer on another thread, so a test waits for it to exist before it moves the clock.
	private static async Task WaitForATimerAsync(ManualTimeProvider clock)
	{
		while (clock.PendingTimers == 0)
		{
			await Task.Delay(5, TestContext.Current.CancellationToken).ConfigureAwait(true);
		}
	}

	/// <summary>An API that does not answer, until the request is cancelled.</summary>
	private sealed class SilentHandler : HttpMessageHandler
	{
		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);

			throw new InvalidOperationException("Unreachable: the delay only ends when the request is cancelled.");
		}
	}

	/// <summary>An API that does not answer until the request is cancelled, and notes what the request carried.</summary>
	private sealed class RecordingHandler : HttpMessageHandler
	{
		private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

		/// <summary>Gets a task that completes when a request has reached the handler.</summary>
		public Task Started => _started.Task;

		/// <summary>Gets the names of the headers the request carried when it arrived.</summary>
		public IReadOnlySet<string> HeaderNames { get; private set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		/// <summary>Gets the media types the request accepted when it arrived.</summary>
		public IReadOnlyList<string?> Accept { get; private set; } = [];

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			HeaderNames = new HashSet<string>(request.Headers.Select(static header => header.Key), StringComparer.OrdinalIgnoreCase);
			Accept = [.. request.Headers.Accept.Select(static accept => accept.MediaType)];
			_started.TrySetResult();

			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);

			throw new InvalidOperationException("Unreachable: the delay only ends when the request is cancelled.");
		}
	}

	/// <summary>An API that answers when a test says so.</summary>
	/// <param name="answer">The answer to give.</param>
	private sealed class WaitingHandler(Task<HttpResponseMessage> answer) : HttpMessageHandler
	{
		private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

		/// <summary>Gets a task that completes when a request has reached the handler.</summary>
		public Task Started => _started.Task;

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			_started.TrySetResult();

			return answer.WaitAsync(cancellationToken);
		}
	}

	/// <summary>A handler of a host, which only has to be found in the pipeline.</summary>
	private sealed class MarkerHandler : DelegatingHandler;
}
