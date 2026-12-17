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
	#region Single record

	/// <summary>
	/// Verifies a GET by id fills the DTO from the <c>result</c> object, not from the envelope around it.
	/// </summary>
	[Fact]
	public async Task GetById_UnwrapsTheResultObject()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.GetAsync<IncidentRecord>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		AssertIncident(response.Content);
		Assert.Equal("/api/now/table/incident/abc", RequestPath(handler));
	}

	/// <summary>
	/// Verifies the versioned GET by id unwraps the result as well.
	/// </summary>
	[Fact]
	public async Task GetById_Versioned_UnwrapsTheResultObject()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.GetAsync<IncidentRecord>("incident", "abc", "v1", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		AssertIncident(response.Content);
		Assert.Equal("/api/now/v1/table/incident/abc", RequestPath(handler));
	}

	/// <summary>
	/// Verifies a created record comes back as a <see cref="ServiceNowResultStringValue"/> holding the record's fields.
	/// </summary>
	[Fact]
	public async Task Create_UnwrapsTheResult_IntoAServiceNowResultStringValue()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<ServiceNowResultStringValue> response = await client.CreateAsync<IncidentRecord, ServiceNowResultStringValue>("incident", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.NotNull(response.Content);
		Assert.Equal("abc", response.Content["sys_id"]);
		Assert.Equal("INC0010001", response.Content["number"]);
		Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
		Assert.Equal("/api/now/table/incident", RequestPath(handler));
	}

	/// <summary>
	/// Verifies a created record fills a plain DTO.
	/// </summary>
	[Fact]
	public async Task Create_UnwrapsTheResult_IntoADto()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.CreateAsync<IncidentRecord, IncidentRecord>("incident", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		AssertIncident(response.Content);
		Assert.Contains("printer on fire", handler.Requests[0].Body, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the versioned create unwraps the result.
	/// </summary>
	[Fact]
	public async Task Create_Versioned_UnwrapsTheResult()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.CreateAsync<IncidentRecord, IncidentRecord>("incident", "v2", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		AssertIncident(response.Content);
		Assert.Equal("/api/now/v2/table/incident", RequestPath(handler));
	}

	/// <summary>
	/// Verifies an updated record comes back as a <see cref="ServiceNowResultStringValue"/> holding the record's fields.
	/// </summary>
	[Fact]
	public async Task Update_UnwrapsTheResult_IntoAServiceNowResultStringValue()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<ServiceNowResultStringValue> response = await client.UpdateAsync<IncidentRecord, ServiceNowResultStringValue>("incident", "abc", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.NotNull(response.Content);
		Assert.Equal("abc", response.Content["sys_id"]);
		Assert.Equal(HttpMethod.Patch, handler.Requests[0].Method);
		Assert.Equal("/api/now/table/incident/abc", RequestPath(handler));
	}

	/// <summary>
	/// Verifies an updated record fills a plain DTO.
	/// </summary>
	[Fact]
	public async Task Update_UnwrapsTheResult_IntoADto()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.UpdateAsync<IncidentRecord, IncidentRecord>("incident", "abc", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		AssertIncident(response.Content);
	}

	/// <summary>
	/// Verifies the versioned update unwraps the result.
	/// </summary>
	[Fact]
	public async Task Update_Versioned_UnwrapsTheResult()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.UpdateAsync<IncidentRecord, IncidentRecord>("incident", "abc", "v2", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		AssertIncident(response.Content);
		Assert.Equal("/api/now/v2/table/incident/abc", RequestPath(handler));
	}

	/// <summary>
	/// Verifies a replaced record comes back as a <see cref="ServiceNowResultStringValue"/> holding the record's fields.
	/// </summary>
	[Fact]
	public async Task Replace_UnwrapsTheResult_IntoAServiceNowResultStringValue()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<ServiceNowResultStringValue> response = await client.ReplaceAsync<IncidentRecord, ServiceNowResultStringValue>("incident", "abc", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.NotNull(response.Content);
		Assert.Equal("abc", response.Content["sys_id"]);
		Assert.Equal(HttpMethod.Put, handler.Requests[0].Method);
		Assert.Equal("/api/now/table/incident/abc", RequestPath(handler));
	}

	/// <summary>
	/// Verifies a replaced record fills a plain DTO.
	/// </summary>
	[Fact]
	public async Task Replace_UnwrapsTheResult_IntoADto()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.ReplaceAsync<IncidentRecord, IncidentRecord>("incident", "abc", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		AssertIncident(response.Content);
	}

	/// <summary>
	/// Verifies the versioned replace unwraps the result.
	/// </summary>
	[Fact]
	public async Task Replace_Versioned_UnwrapsTheResult()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.ReplaceAsync<IncidentRecord, IncidentRecord>("incident", "abc", "v2", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		AssertIncident(response.Content);
		Assert.Equal("/api/now/v2/table/incident/abc", RequestPath(handler));
	}

	#endregion
}
