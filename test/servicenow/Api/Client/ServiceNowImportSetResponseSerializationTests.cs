// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.ServiceNow.Api.Client.TestFixtures;

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Verifies that <see cref="ServiceNowImportSetResponse"/>, whose <see cref="ServiceNowImportSetResponse.Result"/> list is populated in place,
/// round-trips through <see cref="ServiceNowJsonSerializerContext"/>, and how a body that breaks its shape fails.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceNowImportSetResponseSerializationTests
{
	private const string NULL_RESULT = """{"import_set":"ISET0001","staging_table":"u_staging","result":null}""";

	/// <summary>
	/// Verifies that a response with result rows comes back with the same values.
	/// </summary>
	[Fact]
	public void RoundTrip_WithResultRows_KeepsEveryValue()
	{
		// Arrange
		ServiceNowImportSetResponse response = new() { ImportSet = "ISET0001", StagingTable = "u_staging" };
		response.Result.Add(new ServiceNowImportSetResultItem
		{
			TransformMap = "map",
			Table = "incident",
			DisplayName = "number",
			DisplayValue = "INC0000001",
			RecordLink = "https://example.service-now.com/api/now/table/incident/abc123",
			Status = "inserted",
			SysId = "abc123",
		});
		response.Result.Add(new ServiceNowImportSetResultItem { Status = "error", ErrorMessage = "no match" });

		// Act
		string json = JsonSerializer.Serialize(response, ServiceNowJsonSerializerContext.Default.ServiceNowImportSetResponse);
		ServiceNowImportSetResponse? actual = JsonSerializer.Deserialize(json, ServiceNowJsonSerializerContext.Default.ServiceNowImportSetResponse);

		// Assert
		Assert.NotNull(actual);
		Assert.Equal("ISET0001", actual.ImportSet);
		Assert.Equal("u_staging", actual.StagingTable);
		Assert.Equal(2, actual.Result.Count);
		Assert.Equal("abc123", actual.Result[0].SysId);
		Assert.Equal("no match", actual.Result[1].ErrorMessage);
		Assert.Equal(json, JsonSerializer.Serialize(actual, ServiceNowJsonSerializerContext.Default.ServiceNowImportSetResponse));
	}

	/// <summary>
	/// Verifies that a body without the <c>result</c> member reads back with an empty list.
	/// </summary>
	[Fact]
	public void Deserialize_WithoutAResultMember_GivesAnEmptyList()
	{
		// Act
		ServiceNowImportSetResponse? actual = JsonSerializer.Deserialize("""{"import_set":"ISET0001","staging_table":"u_staging"}""", ServiceNowJsonSerializerContext.Default.ServiceNowImportSetResponse);

		// Assert
		Assert.NotNull(actual);
		Assert.Empty(actual.Result);
	}

	/// <summary>
	/// Verifies that a <c>null</c> result fails while the body is read, with an error that names the member.
	/// </summary>
	[Fact]
	public void Deserialize_WithANullResult_FailsAndNamesTheMember()
	{
		// Act and assert
		JsonException exception = Assert.Throws<JsonException>(
			() => JsonSerializer.Deserialize(NULL_RESULT, ServiceNowJsonSerializerContext.Default.ServiceNowImportSetResponse));
		Assert.Contains("\"result\"", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a body without the import set number or the staging table is still refused.
	/// </summary>
	[Fact]
	public void Deserialize_WithoutTheRequiredMembers_Fails()
	{
		// Act and assert
		JsonException exception = Assert.Throws<JsonException>(
			() => JsonSerializer.Deserialize("""{"result":[]}""", ServiceNowJsonSerializerContext.Default.ServiceNowImportSetResponse));
		Assert.Contains("import_set", exception.Message, StringComparison.Ordinal);
		Assert.Contains("staging_table", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the Refit client hands a <c>null</c> result to its caller as the error of the response, without content.
	/// </summary>
	[Fact]
	public async Task ImportClient_WithANullResult_ReportsTheErrorOnTheResponse()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json(NULL_RESULT));
		using ServiceProvider provider = RetryTestHost.Build("sn", handler, static services => services.AddServiceNowImportApiClient("sn-import", "sn"));
		IServiceNowImportApiClient client = provider.GetRequiredKeyedService<IServiceNowImportApiClient>("sn-import");

		// Act
		using ApiResponse<ServiceNowImportSetResponse> response = await client.GetAsync("u_import", "abc", TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(response.Content);
		Assert.NotNull(response.Error);
		Assert.Contains("\"result\"", response.Error.GetBaseException().Message, StringComparison.Ordinal);
	}
}
