// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;

using Refit;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the entity signal endpoint: what reaches the client, what is refused, and who may call it.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class EntitySignalEndpointTests
{
	private const string ISSUER = "https://issuer.test";
	private const string AUDIENCE = "workflow-api-tests";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Signal_ForwardsTheEntityIdThePayloadTextAndTheDeliveryTimeInUtc()
	{
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithClient(client);
		using HttpClient http = host.CreateClient();

		// A key keeps its colon and its further '@'.
		using StringContent body = new(
			"""{"operation":"add","input":{"n":123456789012345678901234567890},"deliverAt":"2027-01-02T03:04:05+05:30"}""",
			System.Text.Encoding.UTF8,
			"application/json");
		using HttpResponseMessage response = await http
			.PostAsync(new Uri("/v1/api/default/entities/counter/signal/tenant:4@2", UriKind.Relative), body, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.Equal(
			"""signal:add:@counter@tenant:4@2:{"n":123456789012345678901234567890}:2027-01-01T21:34:05.0000000Z""",
			Assert.Single(client.Calls));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Signal_ThroughTheClient_IsAccepted()
	{
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithClient(client);
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		ApiResponse<string> response = await api
			.SignalEntityAsync(
				"default",
				"counter",
				"a",
				new SignalEntityRequest { Operation = "add", Input = JsonSerializer.SerializeToElement(1) },
				TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.Equal("signal:add:@counter@a:1:<null>", Assert.Single(client.Calls));
	}

	[Theory]
	[InlineData("counter", "{}")]
	[InlineData("counter", """{"operation":" "}""")]
	[InlineData("bad@name", """{"operation":"add"}""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Signal_WithoutAnOperationOrWithABadName_Is400(string entityName, string json)
	{
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithClient(client);
		using HttpClient http = host.CreateClient();

		using StringContent body = new(json, System.Text.Encoding.UTF8, "application/json");
		using HttpResponseMessage response = await http
			.PostAsync(new Uri($"/v1/api/default/entities/{entityName}/signal/a", UriKind.Relative), body, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Signal_ThroughAClientThatCannotSignal_Is501()
	{
		FakeWorkflowClient client = new() { SignalFailure = new NotSupportedException("This client cannot signal entities.") };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithClient(client);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/counter/signal/a", UriKind.Relative), new { operation = "add" }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
	}

	[Theory]
	[InlineData(WorkflowApiPolicies.ENTITIES_CONTROL, HttpStatusCode.Forbidden)]
	[InlineData(WorkflowApiPolicies.ENTITIES_SIGNAL, HttpStatusCode.Accepted)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Signal_NeedsItsOwnScope(string scope, HttpStatusCode expected)
	{
		FakeWorkflowClient client = new();
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(
			signingKey,
			ISSUER,
			AUDIENCE,
			services => services.AddKeyedSingleton<IWorkflowClient>("default", (_, _) => client));
		using HttpClient http = host.CreateClient();
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
			"Bearer",
			JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, [scope]));

		using HttpResponseMessage response = await http
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/counter/signal/a", UriKind.Relative), new { operation = "add" }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
	}
}
