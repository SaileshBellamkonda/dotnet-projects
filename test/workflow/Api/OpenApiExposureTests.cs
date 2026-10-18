// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves who may read the OpenAPI document: anybody by default, and only a caller of the hub list's policy once a host asks
/// for that.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OpenApiExposureTests
{
	private const string ISSUER = "https://issuer.test";
	private const string AUDIENCE = "workflow-api-tests";

	private static readonly Uri _document = new("/openapi/v1.json", UriKind.Relative);

	/// <summary>Verifies that a secured host serves the document without a credential unless told otherwise.</summary>
	[Fact]
	public async Task ByDefault_TheDocumentIsServedWithoutACredential()
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using HttpClient client = factory.CreateClient();

		using HttpResponseMessage response = await client.GetAsync(_document, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	/// <summary>Verifies that a host that requires authorization refuses an anonymous reader.</summary>
	[Fact]
	public async Task WhenRequired_AnAnonymousReaderIsUnauthorized()
	{
		using WorkflowApiFactory factory = new(RequiringSettings());
		using HttpClient client = factory.CreateClient();

		using HttpResponseMessage response = await client.GetAsync(_document, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
	}

	/// <summary>Verifies that the policy of the hub list decides: its scope reads the document, another does not.</summary>
	/// <param name="scope">The scope of the caller's token.</param>
	/// <param name="expected">The expected status.</param>
	[Theory]
	[InlineData(WorkflowApiPolicies.HUBS_LIST, HttpStatusCode.OK)]
	[InlineData(WorkflowApiPolicies.DISCOVERY_READ, HttpStatusCode.Forbidden)]
	public async Task WhenRequired_TheHubListPolicyDecides(string scope, HttpStatusCode expected)
	{
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, [scope]);
		using WorkflowApiFactory factory = new(RequiringSettings());
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, ISSUER, AUDIENCE);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		using HttpResponseMessage response = await client.GetAsync(_document, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
	}

	private static Dictionary<string, string?> RequiringSettings()
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
		settings["WorkflowApi:Authentication:RequireAuthorizationForOpenApi"] = "true";
		return settings;
	}
}
