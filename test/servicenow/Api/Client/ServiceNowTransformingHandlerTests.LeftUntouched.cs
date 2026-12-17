// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using GoldBull.ServiceNow.Api.Client.TestFixtures;

using Microsoft.Extensions.Http.Resilience;

namespace GoldBull.ServiceNow.Api.Client;

public sealed partial class ServiceNowTransformingHandlerTests
{
	#region Left untouched

	/// <summary>
	/// Verifies an error response is passed on as it came: the <c>error</c> body is the exception content and nothing is rewritten.
	/// </summary>
	[Fact]
	public async Task Error_IsLeftUntouched()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Of(HttpStatusCode.NotFound, NOT_FOUND, "application/json"));
		using ResponseSpy spy = new();
		using ServiceProvider provider = BuildTable(handler, spy);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.GetAsync<IncidentRecord>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Null(response.Content);
		Assert.Equal(NOT_FOUND, Assert.IsType<ApiException>(response.Error).Content);
		Assert.Equal(NOT_FOUND, spy.Body);
	}

	/// <summary>
	/// Verifies a 200 with an empty body is passed on as it came: there is no JSON to read, so the body and its headers are not replaced.
	/// </summary>
	[Fact]
	public async Task EmptyBody_IsLeftUntouched()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Of(HttpStatusCode.OK, string.Empty, "application/json"));
		using ResponseSpy spy = new();
		using ServiceProvider provider = BuildTable(handler, spy);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.GetAsync<IncidentRecord>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(string.Empty, spy.Body);
		Assert.Equal(0L, spy.ContentLength);
		Assert.Equal("application/json", spy.ContentType?.MediaType);
	}

	/// <summary>
	/// Verifies a body that is not JSON by its media type is passed on as it came, even when its text happens to be an envelope.
	/// </summary>
	[Fact]
	public async Task NonJsonMediaType_IsLeftUntouched()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Of(HttpStatusCode.OK, INCIDENT_ENVELOPE, "text/html"));
		using ResponseSpy spy = new();
		using ServiceProvider provider = BuildTable(handler, spy);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.GetAsync<IncidentRecord>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(INCIDENT_ENVELOPE, spy.Body);
		Assert.Equal("text/html", spy.ContentType?.MediaType);
	}

	/// <summary>
	/// Verifies a JSON body without a <c>result</c> property is passed on byte for byte and still fills the DTO.
	/// </summary>
	[Fact]
	public async Task JsonWithoutResult_IsLeftUntouched()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json(INCIDENT));
		using ResponseSpy spy = new();
		using ServiceProvider provider = BuildTable(handler, spy);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.GetAsync<IncidentRecord>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		AssertIncident(response.Content);
		Assert.Equal(INCIDENT, spy.Body);
		Assert.Equal(Encoding.UTF8.GetByteCount(INCIDENT), spy.ContentLength);
	}

	/// <summary>
	/// Verifies a JSON array at the root is passed on untouched and still fills the list: only an object can carry a <c>result</c>.
	/// </summary>
	[Fact]
	public async Task JsonArrayRoot_IsLeftUntouched()
	{
		// Arrange
		const string Body = """[{"sys_id":"a","number":"INC1"},{"sys_id":"b","number":"INC2"}]""";
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json(Body));
		using ResponseSpy spy = new();
		using ServiceProvider provider = BuildTable(handler, spy);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IEnumerable<IncidentRecord>> response = await client.GetAsync<IncidentRecord>("incident", new ServiceNowParmsExtended("active=true"), TestContext.Current.CancellationToken);

		// Assert
		Assert.NotNull(response.Content);
		Assert.Equal(2, response.Content.Count());
		Assert.Equal(Body, spy.Body);
	}

	/// <summary>
	/// Verifies a body that is not valid JSON is passed on as it came: the transformer never turns a parse failure into an exception.
	/// </summary>
	[Fact]
	public async Task MalformedJson_IsLeftUntouched()
	{
		// Arrange
		const string Body = """{"result":{"sys_id":""";
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json(Body));
		using ResponseSpy spy = new();
		using ServiceProvider provider = BuildTable(handler, spy);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.GetAsync<IncidentRecord>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(Body, spy.Body);
		Assert.NotNull(response.Error);
	}

	/// <summary>
	/// Verifies a structured-syntax JSON media type (<c>+json</c>) is unwrapped like <c>application/json</c>.
	/// </summary>
	[Fact]
	public async Task PlusJsonMediaType_IsUnwrapped()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Of(HttpStatusCode.OK, INCIDENT_ENVELOPE, "application/hal+json"));
		using ResponseSpy spy = new();
		using ServiceProvider provider = BuildTable(handler, spy);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.GetAsync<IncidentRecord>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		AssertIncident(response.Content);
		Assert.Equal(INCIDENT, spy.Body);
		Assert.Equal("application/hal+json", spy.ContentType?.MediaType);
	}

	/// <summary>
	/// Verifies an unwrapped body keeps the original content headers, with a content length that describes the new body.
	/// </summary>
	[Fact]
	public async Task Unwrapping_KeepsTheContentType_AndRecomputesTheLength()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ResponseSpy spy = new();
		using ServiceProvider provider = BuildTable(handler, spy);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.GetAsync<IncidentRecord>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		AssertIncident(response.Content);
		Assert.Equal(INCIDENT, spy.Body);
		Assert.Equal("application/json", spy.ContentType?.MediaType);
		Assert.Equal("utf-8", spy.ContentType?.CharSet);
		Assert.Equal(Encoding.UTF8.GetByteCount(INCIDENT), spy.ContentLength);
	}

	#endregion
}
