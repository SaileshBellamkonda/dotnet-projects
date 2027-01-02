// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text;

using GoldBull.DataSources;

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui.Dashboards;

/// <summary>The API client over a handler that records each request and answers from a table of paths.</summary>
internal sealed class FakeApi : HttpMessageHandler
{
	private readonly Dictionary<string, (HttpStatusCode Status, string Body, string? RetryAfter)> _answers = new(StringComparer.Ordinal);

	public List<string> Requests { get; } = [];

	private HttpClient? _client;

	private ServiceProvider? _provider;

	private HttpClient Client => _client ??= new HttpClient(this, disposeHandler: false) { BaseAddress = new Uri("https://workflow.example") };

	/// <summary>Gets or sets what a request fails with instead of being answered.</summary>
	public Exception? Failure { get; set; }

	public FakeApi Answer(string path, string body, HttpStatusCode status = HttpStatusCode.OK, string? retryAfter = null)
	{
		_answers[path] = (status, body, retryAfter);

		return this;
	}

	/// <summary>Answers the discovery document of a hub.</summary>
	public FakeApi Hub(string hub, IEnumerable<string>? features = null, IEnumerable<string>? policies = null)
		=> Answer($"/v1/api/{hub}", $$$"""{"taskHub":"{{{hub}}}","features":{{{{Flags(features ?? AllFeatures)}}}},"authorized":{{{{Flags(policies ?? WorkflowApiPolicyNames.All)}}}}}""");

	public static string[] AllFeatures { get; } =
		[WorkflowApiFeatureNames.WORKFLOW_QUERY, WorkflowApiFeatureNames.WORKFLOW_TREND, WorkflowApiFeatureNames.WORKFLOW_RUNS, WorkflowApiFeatureNames.WORKER_LIST];

	/// <summary>Builds the data source of one user over this API.</summary>
	public IDataSource CreateSource(bool signedIn = true, bool screens = true)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton(_ => WorkflowApiClientFactory.Create(Client));
		_ = services.AddSingleton<AuthenticationStateProvider>(new Authentication(signedIn));
		_ = services.AddSingleton<TimeProvider>(new FixedTime());
		if (screens)
		{
			_ = services.AddSingleton(new WorkflowUiUrls("workflow", "default"));
		}

		_ = services.AddWorkflowDashboards();

		_provider = services.BuildServiceProvider();

		return _provider.GetRequiredService<IEnumerable<IDataSource>>().Single();
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_provider?.Dispose();
			_client?.Dispose();
		}

		base.Dispose(disposing);
	}

	protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		Requests.Add(request.RequestUri!.PathAndQuery);
		cancellationToken.ThrowIfCancellationRequested();
		if (Failure is not null)
		{
			return Task.FromException<HttpResponseMessage>(Failure);
		}

		(HttpStatusCode status, string body, string? retryAfter) = _answers.TryGetValue(request.RequestUri.AbsolutePath, out (HttpStatusCode, string, string?) answer)
			? answer
			: (HttpStatusCode.NotFound, "{}", null);
		// The client disposes what it is answered with.
#pragma warning disable CA2000
		HttpResponseMessage response = new(status) { RequestMessage = request, Content = new StringContent(body, Encoding.UTF8, "application/json") };
		if (retryAfter is not null)
		{
			response.Headers.Add("Retry-After", retryAfter);
		}

#pragma warning restore CA2000

		return Task.FromResult(response);
	}

	private static string Flags(IEnumerable<string> names) => string.Join(',', names.Select(static name => $"\"{name}\":true"));

	private sealed class Authentication(bool signedIn) : AuthenticationStateProvider
	{
		public override Task<AuthenticationState> GetAuthenticationStateAsync()
			=> Task.FromResult(new AuthenticationState(new(new System.Security.Claims.ClaimsIdentity(signedIn ? "test" : null))));
	}

	private sealed class FixedTime : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => Queries.Now;
	}
}
