// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Live;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace GoldBull.Workflow.Ui;

public sealed partial class WorkflowUiRegistrationTests
{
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
}
