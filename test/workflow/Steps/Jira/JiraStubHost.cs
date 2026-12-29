// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;

using GoldBull.Workflow.Steps.Jira.Internal;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>A request as the service of the stub received it.</summary>
internal sealed record SentRequest(
	HttpMethod Method, Uri Address, string? Body, string? ContentType, string Headers, ConnectionRetryMode RetryMode, string? IdempotencyKey);

/// <summary>An answer of the stub.</summary>
internal sealed record StubReply(string Body, HttpStatusCode Status = HttpStatusCode.OK, params (string Name, string Value)[] Headers);

/// <summary>
/// The Jira client and steps over a connection whose <see cref="HttpClient"/> ends in a handler of the test. The client has no pipeline, so what
/// reaches the handler is what the library itself sent. The answers are given in order, repeating the last one.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class JiraStubHost : IDisposable, IConnectionSource, IConnectionHttpClientProvider, IConnectionRedactor, IConnectionRedaction, IConnectionSecrets
{
	public const string BASE_ADDRESS = "https://your-domain.atlassian.net/";

	private readonly HttpClient _client;
	private readonly ServiceProvider _services;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client disposes its handler.")]
	public JiraStubHost(params StubReply[] replies)
	{
		Replies = replies.Length == 0 ? [new StubReply(JiraReplies.ISSUE)] : [.. replies];
		_client = new HttpClient(new Handler(this)) { BaseAddress = new Uri(BASE_ADDRESS) };
		Client = new JiraClient(this, this, this, TimeProvider.System, logger: null);

		ServiceCollection services = new();
		services.AddSingleton<IConnectionSource>(this);
		services.AddSingleton<IConnectionHttpClientProvider>(this);
		services.AddSingleton<IConnectionRedactor>(this);
		services.AddSingleton<IConnectionSecrets>(this);
		new RecordingStepWorkerBuilder(services).AddJiraSteps().AddJiraServiceDeskSteps();
		_services = services.BuildServiceProvider();
	}

	public JiraClient Client { get; }

	public IJiraSteps Steps => _services.GetRequiredService<IJiraSteps>();

	public IJiraServiceDeskSteps ServiceDesk => _services.GetRequiredService<IJiraServiceDeskSteps>();

	/// <summary>Sets the base address of the connection, before the first request.</summary>
	public string Address
	{
		set => _client.BaseAddress = new Uri(value);
	}

	public List<StubReply> Replies { get; }

	/// <summary>Gets the requests that reached the service.</summary>
	public List<SentRequest> Sent { get; } = [];

	/// <summary>Gets the step names that a client was asked for under.</summary>
	public List<string?> ClientSteps { get; } = [];

	/// <summary>Gets the settings of the connection.</summary>
	public Dictionary<string, string> Settings { get; } = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets or sets the steps that the connection admits; empty admits every one.</summary>
	public IReadOnlyList<string> AllowedSteps { get; set; } = [];

	/// <summary>Gets or sets what the transport throws instead of answering.</summary>
	public Exception? Failure { get; set; }

	public static CancellationToken Cancel => TestContext.Current.CancellationToken;

	public static StepRunContext Context(string stepName) => new() { Instance = new WorkflowInstanceId { InstanceId = "test" }, StepName = stepName };

	public ValueTask<string?> ReadAsync(ConnectionDefinition connection, string key, CancellationToken cancellationToken)
		=> ValueTask.FromResult(connection.GetOptional(key));

	public ValueTask<IReadOnlyList<string>> ReadRotatingAsync(ConnectionDefinition connection, string key, CancellationToken cancellationToken)
		=> throw new NotSupportedException("The Jira steps read no rotating secret.");

	public ValueTask<ConnectionDefinition?> GetAsync(string name, CancellationToken cancellationToken)
		=> ValueTask.FromResult<ConnectionDefinition?>(
			new ConnectionDefinition { Name = name, Type = "jira", Settings = Settings, AllowedSteps = AllowedSteps });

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
		_services.Dispose();
		_client.Dispose();
	}

	private sealed class Handler(JiraStubHost host) : HttpMessageHandler
	{
		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			cancellationToken.ThrowIfCancellationRequested();
			string? body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
			_ = request.Options.TryGetValue(ConnectionRequestOptions.RetryMode, out ConnectionRetryMode mode);
			_ = request.Options.TryGetValue(ConnectionRequestOptions.IdempotencyKey, out string? key);
			host.Sent.Add(new SentRequest(
				request.Method, request.RequestUri!, body, request.Content?.Headers.ContentType?.MediaType, request.Headers.ToString(), mode, key));

			if (host.Failure is { } failure)
			{
				throw failure;
			}

			StubReply reply = host.Replies[Math.Min(host.Sent.Count, host.Replies.Count) - 1];
			HttpResponseMessage response = new(reply.Status) { Content = new StringContent(reply.Body, Encoding.UTF8, "application/json") };
			foreach ((string name, string value) in reply.Headers)
			{
				_ = response.Headers.TryAddWithoutValidation(name, value);
			}

			return response;
		}
	}
}
