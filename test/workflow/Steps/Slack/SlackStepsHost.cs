// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Headers;
using System.Text;

using GoldBull.Workflow.Steps.Slack.Internal;

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>A request as the service of the stub received it.</summary>
/// <param name="Method">The method.</param>
/// <param name="Address">The address.</param>
/// <param name="Body">The body as text, or <see langword="null"/> for none.</param>
/// <param name="ContentType">The media type of the body, or <see langword="null"/> for none.</param>
/// <param name="RetryMode">What the step allows the connection to send again.</param>
/// <param name="IdempotencyKey">The key that the step gave the connection, or <see langword="null"/>.</param>
internal sealed record SentRequest(
	HttpMethod Method, Uri Address, string? Body, MediaTypeHeaderValue? ContentType, ConnectionRetryMode RetryMode, string? IdempotencyKey);

/// <summary>
/// The Slack steps over a connection whose client ends in a handler of the test. The client has no pipeline, so what reaches the handler is what
/// the step itself sent.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class SlackStepsHost : IDisposable, IConnectionSource, IConnectionHttpClientProvider, IConnectionRedactor, IConnectionRedaction
{
	public const string BASE_ADDRESS = "https://slack.com/api/";

	public const string CONNECTION = "slack";

	private readonly ServiceProvider _services;
	private readonly HttpClient _client;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client disposes its handler.")]
	public SlackStepsHost(string reply = SlackReplies.POSTED)
	{
		Reply = reply;
		_client = new HttpClient(new Handler(this)) { BaseAddress = new Uri(BASE_ADDRESS) };
		ServiceCollection services = new();
		services.AddSingleton<IConnectionSource>(this);
		services.AddSingleton<IConnectionHttpClientProvider>(this);
		services.AddSingleton<IConnectionRedactor>(this);
		services.AddSingleton<ILogger<SlackSteps>>(new ListLogger(Logs));
		new RecordingStepWorkerBuilder(services).AddSlackSteps();
		_services = services.BuildServiceProvider();
	}

	/// <summary>Gets the requests that reached the service.</summary>
	public List<SentRequest> Sent { get; } = [];

	/// <summary>Gets what the steps logged.</summary>
	public List<string> Logs { get; } = [];

	/// <summary>Gets the step names that a client was asked for under.</summary>
	public List<string?> ClientSteps { get; } = [];

	/// <summary>Gets or sets the status that the service answers with.</summary>
	public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

	/// <summary>Gets or sets the body that the service answers with.</summary>
	public string Reply { get; set; }

	/// <summary>Gets or sets the delay of the <c>Retry-After</c> header of the answer, or <see langword="null"/> for no header.</summary>
	public TimeSpan? RetryAfter { get; set; }

	/// <summary>Gets or sets what the transport throws instead of answering.</summary>
	public Exception? Failure { get; set; }

	public static CancellationToken Cancel => TestContext.Current.CancellationToken;

	public static StepRunContext Context(string stepName) => new() { Instance = new WorkflowInstanceId { InstanceId = "test" }, StepName = stepName };

	public Task<SlackPostMessageResultV1> PostAsync(SlackPostMessageRequestV1? request = null, CancellationToken? cancellationToken = null)
		=> Steps.PostMessageV1Async(
			request ?? new SlackPostMessageRequestV1(CONNECTION, SlackReplies.CHANNEL, "Build finished"),
			Context("Slack/PostMessage"),
			cancellationToken ?? Cancel);

	public Task<SlackUpdateMessageResultV1> UpdateAsync(SlackUpdateMessageRequestV1? request = null)
		=> Steps.UpdateMessageV1Async(
			request ?? new SlackUpdateMessageRequestV1(CONNECTION, SlackReplies.CHANNEL, SlackReplies.UPDATED_TIMESTAMP, "Build failed"),
			Context("Slack/UpdateMessage"),
			Cancel);

	public Task<SlackFindUserResultV1> FindAsync(string email = "spengler@example.com")
		=> Steps.FindUserV1Async(new SlackFindUserRequestV1(CONNECTION, email), Context("Slack/FindUser"), Cancel);

	public ISlackSteps Steps => _services.GetRequiredService<ISlackSteps>();

	public ValueTask<ConnectionDefinition?> GetAsync(string name, CancellationToken cancellationToken)
		=> ValueTask.FromResult<ConnectionDefinition?>(new ConnectionDefinition { Name = name, Type = "slack" });

	public ValueTask<HttpClient> GetClientAsync(string connectionName, string? stepName, CancellationToken cancellationToken)
	{
		ClientSteps.Add(stepName);
		return ValueTask.FromResult(_client);
	}

	public ValueTask<IConnectionRedaction> CreateAsync(ConnectionDefinition connection, HttpRequestMessage? sentRequest, CancellationToken cancellationToken)
		=> ValueTask.FromResult<IConnectionRedaction>(this);

	public string Redact(string text) => text;

	public void Dispose()
	{
		_client.Dispose();
		_services.Dispose();
	}

	private sealed class ListLogger(List<string> entries) : ILogger<SlackSteps>
	{
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> entries.Add(formatter(state, exception));
	}

	private sealed class Handler(SlackStepsHost host) : HttpMessageHandler
	{
		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			string? body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
			_ = request.Options.TryGetValue(ConnectionRequestOptions.RetryMode, out ConnectionRetryMode mode);
			_ = request.Options.TryGetValue(ConnectionRequestOptions.IdempotencyKey, out string? key);
			host.Sent.Add(new SentRequest(request.Method, request.RequestUri!, body, request.Content?.Headers.ContentType, mode, key));

			if (host.Failure is { } failure)
			{
				throw failure;
			}

			HttpResponseMessage response = new(host.Status) { Content = new StringContent(host.Reply, Encoding.UTF8, "application/json") };
			if (host.RetryAfter is { } delay)
			{
				response.Headers.RetryAfter = new RetryConditionHeaderValue(delay);
			}

			return response;
		}
	}
}
