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
	#region Record lists

	/// <summary>
	/// Verifies a list GET fills the records from the <c>result</c> array.
	/// </summary>
	[Fact]
	public async Task GetList_UnwrapsTheResultArray()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json(INCIDENT_LIST_ENVELOPE));
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IEnumerable<IncidentRecord>> response = await client.GetAsync<IncidentRecord>("incident", new ServiceNowParmsExtended("active=true"), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.NotNull(response.Content);
		Assert.Equal("INC1,INC2", string.Join(',', response.Content.Select(record => record.Number)));
		Assert.Equal("/api/now/table/incident", RequestPath(handler));
	}

	/// <summary>
	/// Verifies the versioned list GET unwraps the result array.
	/// </summary>
	[Fact]
	public async Task GetList_Versioned_UnwrapsTheResultArray()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json(INCIDENT_LIST_ENVELOPE));
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IEnumerable<IncidentRecord>> response = await client.GetAsync<IncidentRecord>("incident", "v2", new ServiceNowParmsExtended("active=true"), TestContext.Current.CancellationToken);

		// Assert
		Assert.NotNull(response.Content);
		Assert.Equal(2, response.Content.Count());
		Assert.Equal("/api/now/v2/table/incident", RequestPath(handler));
	}

	/// <summary>
	/// Verifies <see cref="IServiceNowTableApiClient.QueryAsync{TResp}"/> streams the records of every page, unwrapped, and follows <c>X-Total-Count</c>.
	/// </summary>
	[Fact]
	public async Task QueryAsync_UnwrapsEveryPage()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(
			ScriptedStep.Json("""{"result":[{"sys_id":"a","number":"INC1"},{"sys_id":"b","number":"INC2"}]}""", "3"),
			ScriptedStep.Json("""{"result":[{"sys_id":"c","number":"INC3"}]}""", "3"));
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);
		List<IncidentRecord> records = [];

		// Act
		await foreach (IncidentRecord record in client.QueryAsync<IncidentRecord>("incident", new ServiceNowParmsExtended("active=true"), cancellationToken: TestContext.Current.CancellationToken))
		{
			records.Add(record);
		}

		// Assert
		Assert.Equal("INC1,INC2,INC3", string.Join(',', records.Select(record => record.Number)));
		Assert.Equal(2, handler.CallCount);
		Assert.Contains("sysparm_offset=0", handler.Requests[0].Uri!.Query, StringComparison.Ordinal);
		Assert.Contains("sysparm_offset=2", handler.Requests[1].Uri!.Query, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the versioned <see cref="IServiceNowTableApiClient.QueryAsync{TResp}"/> unwraps its pages too.
	/// </summary>
	[Fact]
	public async Task QueryAsync_Versioned_UnwrapsEveryPage()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(
			ScriptedStep.Json("""{"result":[{"sys_id":"a","number":"INC1"}]}""", "2"),
			ScriptedStep.Json("""{"result":[{"sys_id":"b","number":"INC2"}]}""", "2"));
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);
		List<IncidentRecord> records = [];

		// Act
		await foreach (IncidentRecord record in client.QueryAsync<IncidentRecord>("incident", new ServiceNowParmsExtended("active=true"), "v1", TestContext.Current.CancellationToken))
		{
			records.Add(record);
		}

		// Assert
		Assert.Equal("INC1,INC2", string.Join(',', records.Select(record => record.Number)));
		Assert.All(handler.Requests, request => Assert.Equal("/api/now/v1/table/incident", request.Uri!.AbsolutePath));
	}

	/// <summary>
	/// Verifies <see cref="ServiceNowTableApiClientExtensions.GetFieldsNamesAlternateAsync"/> reads the field names from the unwrapped record.
	/// </summary>
	[Fact]
	public async Task GetFieldsNamesAlternateAsync_ReadsTheFieldNames_FromTheUnwrappedRecord()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json("""{"result":[{"sys_id":"1","number":"INC1","short_description":"x"}]}"""));
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);
		string table = $"x_alt_{Guid.NewGuid():N}";

		// Act
		IEnumerable<string> names = await client.GetFieldsNamesAlternateAsync(table, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("sys_id,number,short_description", string.Join(',', names));
	}

	/// <summary>
	/// Verifies <see cref="ServiceNowTableApiClientExtensions.GetFieldsNamesAsync"/> walks sys_db_object and sys_dictionary through unwrapped results.
	/// </summary>
	[Fact]
	public async Task GetFieldsNamesAsync_ReadsTheFieldNames_FromUnwrappedResults()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(
			ScriptedStep.Json("""{"result":[{"sys_id":"S1"}]}"""),
			ScriptedStep.Json("""{"result":{"name":"x_table","super_class":""}}"""),
			ScriptedStep.Json("""{"result":[{"element":"alpha"},{"element":"beta"}]}"""));
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);
		string table = $"x_full_{Guid.NewGuid():N}";

		// Act
		IEnumerable<string> names = await client.GetFieldsNamesAsync(table, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("alpha,beta", string.Join(',', names));
		Assert.Equal(3, handler.CallCount);
	}

	#endregion
}
