// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>The steps of <see cref="IHttpSteps"/> over a connection whose service is a handler of the test.</summary>
internal sealed class HttpStepsHost : IDisposable, IConnectionSource, IConnectionHttpClientProvider, IConnectionRedactor, IConnectionRedaction
{
	public const string BASE_ADDRESS = "https://api.example.test/base/";

	private readonly ServiceProvider _services;
	private readonly HttpClient _client;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client disposes its handler.")]
	public HttpStepsHost(Action<HttpStepOptions>? configure = null)
	{
		_client = new HttpClient(new Handler(this)) { BaseAddress = new Uri(BASE_ADDRESS) };
		ServiceCollection services = new();
		services.AddSingleton<IConnectionSource>(this);
		services.AddSingleton<IConnectionHttpClientProvider>(this);
		services.AddSingleton<IConnectionRedactor>(this);
		new RecordingStepWorkerBuilder(services).AddHttpSteps("api");
		if (configure is not null)
		{
			services.Configure("api", configure);
		}

		_services = services.BuildServiceProvider();
	}

	/// <summary>Gets the requests that reached the service, each with its body read.</summary>
	public List<(HttpRequestMessage Request, string? Body)> Sent { get; } = [];

	public Func<HttpResponseMessage> Respond { get; set; } = static () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("done") };

	/// <summary>Asserts that the step failed with an exception of a type, and returns it.</summary>
	public static async Task<T> FailsWithAsync<T>(Func<Task> action)
		where T : Exception
	{
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(action).ConfigureAwait(true);
		return Assert.IsType<T>(failure.InnerException);
	}

	public Task<HttpResultV1> SendAsync(HttpSendRequestV1 request, CancellationToken cancellationToken = default)
		=> _services.GetRequiredKeyedService<IHttpSteps>("api").SendV1Async(
			request,
			new StepRunContext { Instance = new WorkflowInstanceId { InstanceId = "test" }, StepName = "api/Http/Send" },
			cancellationToken);

	public Task<HttpDownloadResultV1> DownloadAsync(HttpDownloadRequestV1 request, CancellationToken cancellationToken = default)
		=> _services.GetRequiredKeyedService<IHttpSteps>("api").DownloadV1Async(
			request,
			new StepRunContext { Instance = new WorkflowInstanceId { InstanceId = "test" }, StepName = "api/Http/Download" },
			cancellationToken);

	public Task<HttpResultV1> UploadAsync(HttpUploadRequestV1 request, CancellationToken cancellationToken = default)
		=> _services.GetRequiredKeyedService<IHttpSteps>("api").UploadV1Async(
			request,
			new StepRunContext { Instance = new WorkflowInstanceId { InstanceId = "test" }, StepName = "api/Http/Upload" },
			cancellationToken);

	public Task<HttpGraphQLResultV1> GraphQLAsync(HttpGraphQLRequestV1 request, CancellationToken cancellationToken = default)
		=> _services.GetRequiredKeyedService<IHttpSteps>("api").GraphQLV1Async(
			request,
			new StepRunContext { Instance = new WorkflowInstanceId { InstanceId = "test" }, StepName = "api/Http/GraphQL" },
			cancellationToken);

	public Task<HttpSoapResultV1> SoapAsync(HttpSoapRequestV1 request, CancellationToken cancellationToken = default)
		=> _services.GetRequiredKeyedService<IHttpSteps>("api").SoapV1Async(
			request,
			new StepRunContext { Instance = new WorkflowInstanceId { InstanceId = "test" }, StepName = "api/Http/Soap" },
			cancellationToken);

	public ValueTask<ConnectionDefinition?> GetAsync(string name, CancellationToken cancellationToken)
		=> ValueTask.FromResult<ConnectionDefinition?>(new ConnectionDefinition { Name = name, Type = "http" });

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

	private sealed class Handler(HttpStepsHost host) : HttpMessageHandler
	{
		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			string? body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
			host.Sent.Add((request, body));
			return host.Respond();
		}
	}
}
