// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text.Json.Nodes;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.Webhook;

/// <summary>A request as the service of the stub received it.</summary>
/// <param name="Method">The method.</param>
/// <param name="Address">The address.</param>
/// <param name="Body">The bytes of the body, which a signature has to cover.</param>
/// <param name="Headers">The headers of the request and of its content.</param>
/// <param name="IdempotencyKey">The key that the step gave the connection, or <see langword="null"/>.</param>
internal sealed record SentWebhook(HttpMethod Method, Uri Address, byte[] Body, IReadOnlyDictionary<string, string> Headers, string? IdempotencyKey);

/// <summary>
/// The <c>Webhook/Send</c> step over a connection whose service is a handler of the test. The secrets are read by the real reader of the connection
/// services, from configuration.
/// </summary>
internal sealed class WebhookStepsHost : IDisposable, IConnectionSource, IConnectionHttpClientProvider, IConnectionRedactor, IConnectionRedaction
{
	public const string BASE_ADDRESS = "https://api.example.test/base/";

	// The example secret of the Standard Webhooks specification.
	public const string STANDARD_SECRET = "whsec_MfKQ9r8GKYqrTwjUPD8ILPZIo2LaLaSw";

	// The example secret of GitHub's guide to validating deliveries.
	public const string GITHUB_SECRET = "It's a Secret to Everybody";

	public const string STEP_NAME = "Webhook/Send";

	private readonly ServiceProvider _services;
	private readonly HttpClient _client;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client disposes its handler.")]
	public WebhookStepsHost(string secret = STANDARD_SECRET)
	{
		_client = new HttpClient(new Handler(this)) { BaseAddress = new Uri(BASE_ADDRESS) };
		ServiceCollection services = new();
		services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Keys:signing"] = secret }).Build());
		services.AddConnectionSecrets();
		services.AddSingleton<IConnectionSource>(this);
		services.AddSingleton<IConnectionHttpClientProvider>(this);
		services.AddSingleton<IConnectionRedactor>(this);
		new RecordingStepWorkerBuilder(services).AddWebhookSteps();
		_services = services.BuildServiceProvider();
	}

	/// <summary>Gets the requests that reached the service.</summary>
	public List<SentWebhook> Sent { get; } = [];

	/// <summary>Gets the settings of the connection.</summary>
	public Dictionary<string, string> Settings { get; } = new(StringComparer.OrdinalIgnoreCase) { ["SigningSecret"] = "secret:config:Keys:signing" };

	/// <summary>Gets or sets the step prefixes that own the type of the connection, which makes the type guarded.</summary>
	public IReadOnlyList<string> OwnerStepPrefixes { get; set; } = [];

	/// <summary>Gets or sets the status that the service answers with.</summary>
	public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

	public static CancellationToken Cancel => TestContext.Current.CancellationToken;

	public static WebhookSendRequestV1 Request(WebhookSigning signing = WebhookSigning.StandardWebhooks, string path = "hooks/orders", string messageId = "msg_p5jXN8AQM9LWM0D4loKWxJek")
		// A character outside ASCII shows a body that is signed in another encoding than it is sent in.
		=> new("crm", path, new JsonObject { ["customer"] = "Zoë", ["total"] = 12.5 }, messageId, Signing: signing);

	/// <summary>Asserts that the step failed with an exception of a type, and returns it.</summary>
	public static async Task<T> FailsWithAsync<T>(Func<Task> action)
		where T : Exception
	{
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(action).ConfigureAwait(true);
		return Assert.IsType<T>(failure.InnerException);
	}

	public Task<WebhookSendResultV1> SendAsync(WebhookSendRequestV1 request)
		=> _services.GetRequiredService<IWebhookSteps>().SendV1Async(
			request,
			new StepRunContext { Instance = new WorkflowInstanceId { InstanceId = "test" }, StepName = STEP_NAME },
			Cancel);

	public ValueTask<ConnectionDefinition?> GetAsync(string name, CancellationToken cancellationToken)
		=> ValueTask.FromResult<ConnectionDefinition?>(new ConnectionDefinition { Name = name, Type = "http", Settings = Settings, OwnerStepPrefixes = OwnerStepPrefixes });

	public ValueTask<HttpClient> GetClientAsync(string connectionName, string? stepName, CancellationToken cancellationToken)
		=> ValueTask.FromResult(_client);

	public ValueTask<IConnectionRedaction> CreateAsync(ConnectionDefinition connection, HttpRequestMessage? sentRequest, CancellationToken cancellationToken)
		=> ValueTask.FromResult<IConnectionRedaction>(this);

	public string Redact(string text) => text;

	public void Dispose()
	{
		_client.Dispose();
		_services.Dispose();
	}

	private sealed class Handler(WebhookStepsHost host) : HttpMessageHandler
	{
		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			byte[] body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
			Dictionary<string, string> headers = request.Headers
				.Concat(request.Content?.Headers.AsEnumerable() ?? [])
				.ToDictionary(static header => header.Key, static header => string.Join(",", header.Value), StringComparer.OrdinalIgnoreCase);
			_ = request.Options.TryGetValue(ConnectionRequestOptions.IdempotencyKey, out string? key);
			host.Sent.Add(new SentWebhook(request.Method, request.RequestUri!, body, headers, key));
			return new HttpResponseMessage(host.Status) { Content = new StringContent("received") };
		}
	}
}
