// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;

namespace GoldBull.Workflow.Api;

/// <summary>
/// An API host with webhooks, a fake store and client, and a clock a test moves. Deliveries are sent over HTTPS unless a
/// test asks for plain HTTP.
/// </summary>
internal sealed class WebhookTestHost : IDisposable
{
	/// <summary>The secret of every signed hook, and the token of every token hook.</summary>
	public const string SECRET = "a-test-secret-of-at-least-32-characters";

	private readonly WorkflowApiFactory _factory;
	private readonly WebApplicationFactory<Program> _host;

	/// <summary>Initializes a new instance of the <see cref="WebhookTestHost"/> class.</summary>
	/// <param name="hooks">The settings of the hooks, as <c>name:Setting</c> and value; each hook gets the hub <c>default</c>, the secret and the workflow <c>Order</c>.</param>
	/// <param name="settings">Further settings, in <c>Section:Key</c> form.</param>
	/// <param name="secured">Whether callers of the API need a token.</param>
	/// <param name="services">Further service registrations, which win over the fakes.</param>
	public WebhookTestHost(
		IReadOnlyDictionary<string, string?> hooks,
		IReadOnlyDictionary<string, string?>? settings = null,
		bool secured = false,
		Action<IServiceCollection>? services = null)
	{
		Dictionary<string, string?> all = secured ? WorkflowApiFactory.SecuredSettings() : WorkflowApiFactory.UnsecuredSettings();
		_ = WorkflowApiFactory.WithTaskHubs(all, "other");
		all["Test:HookSecret"] = SECRET;

		foreach (string name in hooks.Keys.Select(static key => key.Split(':')[0]).Distinct(StringComparer.Ordinal))
		{
			all[$"WorkflowApi:Webhooks:{name}:TaskHub"] = "default";
			all[$"WorkflowApi:Webhooks:{name}:Secret"] = "secret:config:Test:HookSecret";
			all[$"WorkflowApi:Webhooks:{name}:WorkflowName"] = "Order";
		}

		foreach ((string key, string? value) in hooks)
		{
			all[$"WorkflowApi:Webhooks:{key}"] = value;
		}

		foreach ((string key, string? value) in settings ?? new Dictionary<string, string?>())
		{
			all[key] = value;
		}

		_factory = new WorkflowApiFactory(all);
		_host = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(collection =>
		{
			foreach (string hub in (string[])["default", "other"])
			{
				collection.AddKeyedSingleton<IWorkflowStore>(hub, (_, _) => Store);
				collection.AddKeyedSingleton<IWorkflowClient>(hub, (_, _) => Client);
			}

			collection.AddSingleton<TimeProvider>(Time);
			services?.Invoke(collection);
		}));
	}

	/// <summary>Gets the fake store.</summary>
	public FakeWorkflowStore Store { get; } = new();

	/// <summary>Gets the fake client, which records the starts.</summary>
	public FakeWorkflowClient Client { get; } = new();

	/// <summary>Gets the clock.</summary>
	public ManualTimeProvider Time { get; } = new();

	/// <summary>Gets the services of the host.</summary>
	public IServiceProvider Services => _host.Services;

	/// <summary>Gets the starts the client was asked for.</summary>
	public int Starts => Client.Calls.Count(static call => call.StartsWith("start:", StringComparison.Ordinal));

	/// <summary>Signs a body as GitHub does.</summary>
	/// <param name="body">The body.</param>
	/// <returns>The value of <c>X-Hub-Signature-256</c>.</returns>
	public static string GitHubSignature(string body)
		=> "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(SECRET), Encoding.UTF8.GetBytes(body)));

	/// <summary>Sends a delivery signed as GitHub does.</summary>
	/// <param name="hook">The hook.</param>
	/// <param name="body">The body.</param>
	/// <param name="hub">The hub of the route.</param>
	/// <param name="headers">Extra request headers.</param>
	/// <returns>The response; the caller disposes it.</returns>
	public Task<HttpResponseMessage> SendGitHubAsync(string hook, string body, string hub = "default", params (string Name, string Value)[] headers)
		=> SendAsync(hook, new StringContent(body, Encoding.UTF8, "application/json"), hub, [("X-Hub-Signature-256", GitHubSignature(body)), .. headers]);

	/// <summary>Sends a delivery.</summary>
	/// <param name="hook">The hook.</param>
	/// <param name="content">The body.</param>
	/// <param name="hub">The hub of the route.</param>
	/// <param name="headers">The request headers.</param>
	/// <param name="scheme">The URL scheme.</param>
	/// <returns>The response; the caller disposes it.</returns>
	public async Task<HttpResponseMessage> SendAsync(string hook, HttpContent content, string hub = "default", IReadOnlyList<(string Name, string Value)>? headers = null, string scheme = "https")
	{
		using HttpClient client = _host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri($"{scheme}://localhost") });
		using HttpRequestMessage request = new(HttpMethod.Post, new Uri($"/v1/api/{hub}/webhooks/{hook}", UriKind.Relative)) { Content = content };
		foreach ((string name, string value) in headers ?? [])
		{
			Assert.True(request.Headers.TryAddWithoutValidation(name, value));
		}

		return await client.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <summary>Reads a route of the API as a caller, with or without a token.</summary>
	/// <param name="path">The absolute path.</param>
	/// <param name="token">The bearer token, or <see langword="null"/> for none.</param>
	/// <returns>The response; the caller disposes it.</returns>
	public async Task<HttpResponseMessage> GetAsync(Uri path, string? token = null)
	{
		using HttpClient client = _host.CreateClient();
		if (token is not null)
		{
			client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
		}

		return await client.GetAsync(path, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		_host.Dispose();
		_factory.Dispose();
	}
}
