// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;
using System.Security.Claims;

using GoldBull.Workflow.Steps.Rest;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

/// <summary>What a store was asked by one call of a route that lists, counts or trends instances.</summary>
/// <param name="Operation">The store member: <c>Query</c>, <c>Count</c> or <c>Trend</c>.</param>
/// <param name="Patterns">The <c>AllowedNamePatterns</c> of the query; <see langword="null"/> when the query was not restricted.</param>
/// <param name="NamePrefix">The name filter the client asked for, or <see langword="null"/> for none.</param>
internal sealed record RecordedNameCall(string Operation, IReadOnlyList<string>? Patterns, string? NamePrefix);

/// <summary>
/// A fake store that records, for every list, count and trend call, the name patterns it was handed, and does not declare
/// that it applies them.
/// </summary>
/// <remarks>Reused by the tests of the routes that push the caller's names to the store.</remarks>
internal class RecordingWorkflowStore : FakeWorkflowStore
{
	private readonly Lock _gate = new();
	private readonly List<RecordedNameCall> _calls = [];

	/// <summary>Gets the calls the store received, in order.</summary>
	public IReadOnlyList<RecordedNameCall> Calls
	{
		get
		{
			lock (_gate)
			{
				return [.. _calls];
			}
		}
	}

	/// <inheritdoc/>
	public override Task<WorkflowQueryResult> QueryAsync(WorkflowQuery query, CancellationToken cancellationToken = default)
	{
		Record("Query", query.AllowedNamePatterns, query.NamePrefix);
		return base.QueryAsync(query, cancellationToken);
	}

	/// <inheritdoc/>
	public override Task<WorkflowCountResult> CountAsync(WorkflowQuery query, CancellationToken cancellationToken = default)
	{
		Record("Count", query.AllowedNamePatterns, query.NamePrefix);
		return base.CountAsync(query, cancellationToken);
	}

	/// <inheritdoc/>
	public override Task<IReadOnlyList<WorkflowTrendBucket>> GetTrendAsync(WorkflowTrendQuery query, CancellationToken cancellationToken = default)
	{
		Record("Trend", query.AllowedNamePatterns, query.NamePrefix);
		return base.GetTrendAsync(query, cancellationToken);
	}

	private void Record(string operation, IReadOnlyList<string>? patterns, string? namePrefix)
	{
		lock (_gate)
		{
			_calls.Add(new RecordedNameCall(operation, patterns is null ? null : [.. patterns], namePrefix));
		}
	}
}

/// <summary>A <see cref="RecordingWorkflowStore"/> that declares it applies the name patterns of its queries.</summary>
internal sealed class NameFilteringWorkflowStore : RecordingWorkflowStore, IWorkflowNameFilteringStore;

/// <summary>A <see cref="FakeApprovalWorkflowStore"/> that declares it applies the name patterns of its queries.</summary>
internal sealed class NameFilteringApprovalWorkflowStore : FakeApprovalWorkflowStore, IWorkflowNameFilteringStore;

/// <summary>An authorizer that answers with the patterns a test sets, whoever the caller is.</summary>
internal sealed class FakeWorkflowNameAuthorizer : IWorkflowNameAuthorizer
{
	private int _calls;

	/// <summary>Initializes a new instance of the <see cref="FakeWorkflowNameAuthorizer"/> class.</summary>
	/// <param name="patterns">The patterns every caller gets.</param>
	public FakeWorkflowNameAuthorizer(params string[] patterns) => Patterns = patterns;

	/// <summary>Gets or sets the patterns every caller gets.</summary>
	public IReadOnlyList<string> Patterns { get; set; }

	/// <summary>Gets how many times the authorizer was asked.</summary>
	public int Calls => Volatile.Read(ref _calls);

	/// <inheritdoc/>
	public Task<IReadOnlyList<string>> GetNamePatternsAsync(ClaimsPrincipal caller, string taskHub, CancellationToken cancellationToken = default)
	{
		Interlocked.Increment(ref _calls);
		return Task.FromResult(Patterns);
	}
}

/// <summary>
/// A secured API host whose callers present a bearer token, with a fake store and, optionally, a fake authorizer.
/// </summary>
/// <remarks>
/// The token carries only scopes. The patterns of the caller come from the authorizer, so a test that wants a caller to
/// get other patterns changes the authorizer, never the token.
/// </remarks>
internal sealed class WorkflowNameTestHost : IDisposable
{
	private const string ISSUER = "https://issuer.test";
	private const string AUDIENCE = "workflow-api-tests";

	/// <summary>The static API key of the store plane, when planes are mapped.</summary>
	public const string STORE_KEY = "static-store-key-for-the-plane-tests";

	private readonly WorkflowApiFactory _factory;
	private readonly WebApplicationFactory<Program> _host;
	private readonly SecurityKey _signingKey;
	private readonly List<HttpClient> _streamClients = [];

	/// <summary>Initializes a new instance of the <see cref="WorkflowNameTestHost"/> class.</summary>
	/// <param name="store">The store resolved for the <c>default</c> hub.</param>
	/// <param name="authorizer">The authorizer to register, or <see langword="null"/> to register none.</param>
	/// <param name="approvalGroups">The approval groups every caller is in, which also maps the approval routes; <see langword="null"/> to map none. A store that keeps schedules has the schedule routes mapped.</param>
	/// <param name="client">The workflow client resolved for the <c>default</c> hub, or <see langword="null"/> for none.</param>
	/// <param name="mapPlanes">Whether to map the store and admin planes too.</param>
	/// <param name="storeKeyNames">The names a configured store API key is restricted to, or <see langword="null"/> for a key with none; the key is <see cref="STORE_KEY"/>.</param>
	public WorkflowNameTestHost(IWorkflowStore store, FakeWorkflowNameAuthorizer? authorizer, IReadOnlyList<string>? approvalGroups = null, IWorkflowClient? client = null, bool mapPlanes = false, IReadOnlyList<string>? storeKeyNames = null)
	{
		_signingKey = JwtTestTokenFactory.CreateSigningKey();
		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
		if (mapPlanes)
		{
			settings["WorkflowApi:EnableStore"] = "true";
			settings["WorkflowApi:EnableAdmin"] = "true";
			settings["WorkflowApi:Authentication:ApiKeys:0:Key"] = STORE_KEY;
			settings["WorkflowApi:Authentication:ApiKeys:0:Scopes"] = string.Join(' ', GoldBull.Workflow.Api.Security.WorkflowApiPolicies.All);
			for (int index = 0; index < (storeKeyNames?.Count ?? 0); index++)
			{
				settings[$"WorkflowApi:Authentication:ApiKeys:0:WorkflowNames:{index}"] = storeKeyNames![index];
			}
		}

		if (approvalGroups is not null)
		{
			settings["WorkflowApi:EnableApprovals"] = "true";
		}

		if (store is IWorkflowScheduleStore)
		{
			settings["WorkflowApi:EnableSchedules"] = "true";
		}

		if (store is IWorkflowConnectorStore)
		{
			settings["WorkflowApi:EnableConnectors"] = "true";
			settings["WorkflowApi:EnableConnectorPublishing"] = "true";
		}

		_factory = new WorkflowApiFactory(settings);
		_host = _factory.WithLocalJwtSigningKey(_signingKey, ISSUER, AUDIENCE, services =>
		{
			services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => store);
			if (store is IWorkflowConnectorStore)
			{
				services.AddRestConnectorPublishing();
			}

			if (authorizer is not null)
			{
				services.AddSingleton<IWorkflowNameAuthorizer>(authorizer);
			}

			if (client is not null)
			{
				services.AddKeyedSingleton("default", client);
			}

			if (approvalGroups is not null)
			{
				services.AddSingleton<IWorkflowApprovalAuthorizer>(new FakeApprovalAuthorizer { Groups = approvalGroups });
			}
		});
	}

	/// <summary>Gets the services of the host, to read what it mapped.</summary>
	public IServiceProvider Services => _host.Services;

	/// <summary>Sends a request with any method to a route as a caller holding several scopes.</summary>
	/// <param name="method">The HTTP method.</param>
	/// <param name="route">The route, relative to the API prefix.</param>
	/// <param name="scopes">The scopes of the token.</param>
	/// <param name="useStoreKey">Whether to present <see cref="STORE_KEY"/> instead of a bearer token.</param>
	/// <param name="alsoBearer">Whether to present the bearer token as well as the key.</param>
	/// <param name="body">The JSON body, or <see langword="null"/> for a default one on a method that carries a body and none on the others.</param>
	/// <returns>The response, read as far as its headers; the caller disposes it.</returns>
	public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string route, IReadOnlyList<string> scopes, bool useStoreKey = false, bool alsoBearer = false, string? body = null)
	{
		string token = JwtTestTokenFactory.CreateToken(_signingKey, ISSUER, AUDIENCE, scopes);
		HttpClient client = _host.CreateClient();
		_streamClients.Add(client);
		using HttpRequestMessage request = new(method, new Uri($"/v1/api/{route}", UriKind.Relative));
		if (useStoreKey)
		{
			request.Headers.Add("X-API-Key", STORE_KEY);
		}

		if (!useStoreKey || alsoBearer)
		{
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
		}

		if (body is not null || (method != HttpMethod.Get && method != HttpMethod.Delete))
		{
			request.Content = new StringContent(body ?? "{\"name\":\"k\",\"scopes\":\"workflow.store\"}", System.Text.Encoding.UTF8, "application/json");
		}

		return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <summary>Sends a GET to a route of the <c>default</c> hub as a caller holding one scope.</summary>
	/// <param name="route">The route and query string, relative to the API prefix.</param>
	/// <param name="scope">The scope of the token.</param>
	/// <param name="headers">Extra request headers, for a test that tries to widen the caller's names.</param>
	/// <returns>The response; the caller disposes it.</returns>
	public Task<HttpResponseMessage> GetAsync(string route, string scope, IReadOnlyDictionary<string, string>? headers = null)
		=> GetAsync(route, [scope], headers);

	/// <summary>Sends a GET to a route of the <c>default</c> hub as a caller holding several scopes.</summary>
	/// <param name="route">The route and query string, relative to the API prefix.</param>
	/// <param name="scopes">The scopes of the token.</param>
	/// <param name="headers">Extra request headers.</param>
	/// <returns>The response; the caller disposes it.</returns>
	public async Task<HttpResponseMessage> GetAsync(string route, IReadOnlyList<string> scopes, IReadOnlyDictionary<string, string>? headers = null)
	{
		string token = JwtTestTokenFactory.CreateToken(_signingKey, ISSUER, AUDIENCE, scopes);
		using HttpClient client = _host.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
		foreach ((string name, string value) in headers ?? new Dictionary<string, string>())
		{
			client.DefaultRequestHeaders.Add(name, value);
		}

		return await client.GetAsync(new Uri($"/v1/api/{route}", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <summary>Sends a POST with a JSON body to a route of the <c>default</c> hub as a caller holding one scope.</summary>
	/// <param name="route">The route, relative to the API prefix.</param>
	/// <param name="scope">The scope of the token.</param>
	/// <param name="json">The JSON body.</param>
	/// <returns>The response; the caller disposes it.</returns>
	public Task<HttpResponseMessage> PostAsync(string route, string scope, string json)
		=> PostAsync(route, [scope], json);

	/// <summary>Sends a POST with a JSON body to a route of the <c>default</c> hub as a caller holding several scopes.</summary>
	/// <param name="route">The route, relative to the API prefix.</param>
	/// <param name="scopes">The scopes of the token.</param>
	/// <param name="json">The JSON body.</param>
	/// <returns>The response; the caller disposes it.</returns>
	public async Task<HttpResponseMessage> PostAsync(string route, IReadOnlyList<string> scopes, string json)
	{
		string token = JwtTestTokenFactory.CreateToken(_signingKey, ISSUER, AUDIENCE, scopes);
		using HttpClient client = _host.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
		using StringContent content = new(json, System.Text.Encoding.UTF8, "application/json");

		return await client.PostAsync(new Uri($"/v1/api/{route}", UriKind.Relative), content, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <summary>Sends a DELETE to a route of the <c>default</c> hub as a caller holding one scope.</summary>
	/// <param name="route">The route, relative to the API prefix.</param>
	/// <param name="scope">The scope of the token.</param>
	/// <returns>The response; the caller disposes it.</returns>
	public async Task<HttpResponseMessage> DeleteAsync(string route, string scope)
	{
		string token = JwtTestTokenFactory.CreateToken(_signingKey, ISSUER, AUDIENCE, [scope]);
		using HttpClient client = _host.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		return await client.DeleteAsync(new Uri($"/v1/api/{route}", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <summary>Opens the events stream of a route of the <c>default</c> hub as a caller holding one scope.</summary>
	/// <param name="route">The route, relative to the API prefix.</param>
	/// <param name="scope">The scope of the token.</param>
	/// <returns>The open stream, which is let go with this host.</returns>
	public async Task<EventStream> OpenStreamAsync(string route, string scope)
	{
		string token = JwtTestTokenFactory.CreateToken(_signingKey, ISSUER, AUDIENCE, [scope]);
		HttpClient client = _host.CreateClient();
		_streamClients.Add(client);
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		return await EventStream.OpenAsync(client, $"/v1/api/{route}").ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (HttpClient client in _streamClients)
		{
			client.Dispose();
		}

		_host.Dispose();
		_factory.Dispose();
	}
}
