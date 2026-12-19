// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Mvc.Testing;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the API-key failure throttle end to end: a caller that guesses keys is answered 401 up to the limit and 429 with <c>Retry-After</c> after it, the store lookup stays bounded, and a key that matched is never counted.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ApiKeyFailureThrottleEndpointTests
{
	private const string STATIC_KEY = "static-key-for-the-throttle-tests";

	private static readonly Uri Route = new("/v1/api/default", UriKind.Relative);

	private static string WrongKey(int index) => $"{index:D4}" + new string('k', 28);

	private static Dictionary<string, string?> SettingsWithStaticKey()
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
		settings["WorkflowApi:Authentication:ApiKeys:0:Key"] = STATIC_KEY;
		settings["WorkflowApi:Authentication:ApiKeys:0:Scopes"] = WorkflowApiPolicies.DISCOVERY_READ;
		return settings;
	}

	private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string key)
	{
		using HttpRequestMessage request = new(HttpMethod.Get, Route);
		request.Headers.Add("X-API-Key", key);
		return await client.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	[Fact]
	public async Task TenWrongKeys_AreUnauthorized_AndTheEleventhIsTooManyRequestsWithRetryAfter_WithTenLookups()
	{
		FakeApiKeyStore apiKeyStore = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithApiKeyStore(apiKeyStore, new ManualTimeProvider());
		using HttpClient client = host.CreateClient();

		for (int index = 0; index < 10; index++)
		{
			using HttpResponseMessage response = await SendAsync(client, WrongKey(index)).ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
		}

		using HttpResponseMessage blocked = await SendAsync(client, WrongKey(10)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
		Assert.Equal("60", Assert.Single(blocked.Headers.GetValues("Retry-After")));
		Assert.Equal(10, apiKeyStore.ValidatedKeys.Count);
		string body = await blocked.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Contains("429", body, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AfterTheClockMovesPastTheWindow_TheNextWrongKeyIsUnauthorizedAgain()
	{
		ManualTimeProvider clock = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithApiKeyStore(new FakeApiKeyStore(), clock);
		using HttpClient client = host.CreateClient();
		for (int index = 0; index < 11; index++)
		{
			using HttpResponseMessage response = await SendAsync(client, WrongKey(index)).ConfigureAwait(true);
			Assert.Equal(index < 10 ? HttpStatusCode.Unauthorized : HttpStatusCode.TooManyRequests, response.StatusCode);
		}

		clock.Advance(TimeSpan.FromSeconds(61));
		using HttpResponseMessage again = await SendAsync(client, WrongKey(50)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Unauthorized, again.StatusCode);
	}

	[Fact]
	public async Task ACorrectStaticKey_IsNeverCounted_AndWorksBeforeTheBlock()
	{
		using WorkflowApiFactory factory = new(SettingsWithStaticKey());
		using WebApplicationFactory<Program> host = factory.WithApiKeyStore(new FakeApiKeyStore(), new ManualTimeProvider());
		using HttpClient client = host.CreateClient();

		for (int index = 0; index < 12; index++)
		{
			using HttpResponseMessage ok = await SendAsync(client, STATIC_KEY).ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
		}

		using HttpResponseMessage wrong = await SendAsync(client, WrongKey(1)).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
	}

	[Fact]
	public async Task ACorrectDynamicKey_IsNeverCounted()
	{
		FakeApiKeyStore apiKeyStore = new() { ValidateScopesResult = WorkflowApiPolicies.DISCOVERY_READ };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithApiKeyStore(apiKeyStore, new ManualTimeProvider());
		using HttpClient client = host.CreateClient();
		for (int index = 0; index < 12; index++)
		{
			using HttpResponseMessage ok = await SendAsync(client, WrongKey(index)).ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
		}

		apiKeyStore.ValidateScopesResult = null;
		using HttpResponseMessage wrong = await SendAsync(client, WrongKey(99)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
	}

	[Fact]
	public async Task AThrottledCaller_IsRefusedBeforeAnyComparison_AValidKeyIncluded()
	{
		using WorkflowApiFactory factory = new(SettingsWithStaticKey());
		using WebApplicationFactory<Program> host = factory.WithApiKeyStore(new FakeApiKeyStore(), new ManualTimeProvider());
		using HttpClient client = host.CreateClient();
		for (int index = 0; index < 10; index++)
		{
			using HttpResponseMessage response = await SendAsync(client, WrongKey(index)).ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
		}

		using HttpResponseMessage valid = await SendAsync(client, STATIC_KEY).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.TooManyRequests, valid.StatusCode);
	}

	[Fact]
	public async Task ABearerCallerWithoutAnApiKeyHeader_IsNeverThrottled()
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithApiKeyStore(new FakeApiKeyStore(), new ManualTimeProvider());
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-valid-token");

		for (int index = 0; index < 30; index++)
		{
			using HttpResponseMessage response = await client.GetAsync(Route, TestContext.Current.CancellationToken).ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
		}
	}

	[Fact]
	public async Task WhenDisabledByConfiguration_TheHundredthWrongKeyIsStillUnauthorized()
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
		settings["WorkflowApi:Authentication:ApiKeyFailureThrottle:Enabled"] = "false";
		using WorkflowApiFactory factory = new(settings);
		using WebApplicationFactory<Program> host = factory.WithApiKeyStore(new FakeApiKeyStore(), new ManualTimeProvider());
		using HttpClient client = host.CreateClient();

		for (int index = 0; index < 100; index++)
		{
			using HttpResponseMessage response = await SendAsync(client, WrongKey(index)).ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
		}
	}

	[Theory]
	[InlineData("MaxFailuresPerAddress", "0")]
	[InlineData("MaxFailuresPerAddress", "-3")]
	[InlineData("MaxFailuresPerKeyPrefix", "0")]
	[InlineData("MaxTrackedEntries", "0")]
	[InlineData("KeyPrefixLength", "0")]
	[InlineData("Window", "00:00:00")]
	[InlineData("Window", "-00:01:00")]
	[InlineData("Window", "01:00:01")]
	public async Task AnInvalidThrottleSetting_FailsToStart_NamingTheKey(string name, string value)
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
		settings[$"WorkflowApi:Authentication:ApiKeyFailureThrottle:{name}"] = value;
		using WorkflowApiFactory factory = new(settings);

		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
			() =>
			{
				using HttpClient client = factory.CreateClient();
				return Task.CompletedTask;
			}).ConfigureAwait(true);

		Assert.Contains($"ApiKeyFailureThrottle:{name}", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AnInvalidThrottleSetting_IsIgnored_WhenTheThrottleIsDisabled()
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
		settings["WorkflowApi:Authentication:ApiKeyFailureThrottle:Enabled"] = "false";
		settings["WorkflowApi:Authentication:ApiKeyFailureThrottle:MaxFailuresPerAddress"] = "0";
		using WorkflowApiFactory factory = new(settings);
		using HttpClient client = factory.CreateClient();

		using HttpResponseMessage response = await SendAsync(client, WrongKey(1)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
	}

	[Fact]
	public async Task AValidThrottleConfiguration_Starts()
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
		settings["WorkflowApi:Authentication:ApiKeyFailureThrottle:MaxFailuresPerAddress"] = "3";
		settings["WorkflowApi:Authentication:ApiKeyFailureThrottle:Window"] = "01:00:00";
		using WorkflowApiFactory factory = new(settings);
		using WebApplicationFactory<Program> host = factory.WithApiKeyStore(new FakeApiKeyStore(), new ManualTimeProvider());
		using HttpClient client = host.CreateClient();

		HttpStatusCode last = HttpStatusCode.OK;
		for (int index = 0; index < 4; index++)
		{
			using HttpResponseMessage response = await SendAsync(client, WrongKey(index)).ConfigureAwait(true);
			last = response.StatusCode;
		}

		Assert.Equal(HttpStatusCode.TooManyRequests, last);
	}
}
