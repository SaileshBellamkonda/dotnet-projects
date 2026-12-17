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
	#region Legacy methods

	/// <summary>
	/// Verifies <c>GetRecordsAsync</c> still sees the envelope: <see cref="ServiceNowTableQueryResult.Result"/> holds the rows.
	/// </summary>
	[Fact]
	public async Task LegacyGetRecordsAsync_StillSeesTheEnvelope()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json(INCIDENT_LIST_ENVELOPE, "2"));
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<ServiceNowTableQueryResult> response = await client.GetRecordsAsync("incident", "active=true", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.NotNull(response.Content);
		Assert.Equal(2, response.Content.Result.Count());
		Assert.Equal("/api/now/v2/table/incident", RequestPath(handler));
	}

	/// <summary>
	/// Verifies <c>CreateRecordAsync</c> still sees the envelope: <see cref="ServiceNowTableRecordResult.Result"/> holds the record.
	/// </summary>
	[Fact]
	public async Task LegacyCreateRecordAsync_StillSeesTheEnvelope()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<ServiceNowTableRecordResult> response = await client.CreateRecordAsync("incident", new Dictionary<string, object> { ["short_description"] = "printer on fire" }, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.NotNull(response.Content);
		Assert.True(response.Content.Result.ContainsKey("sys_id"));
	}

	/// <summary>
	/// Verifies <c>GetRecordByIdAsync</c> still sees the envelope: <see cref="ServiceNowTableRecordResult.Result"/> holds the record.
	/// </summary>
	[Fact]
	public async Task LegacyGetRecordByIdAsync_StillSeesTheEnvelope()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<ServiceNowTableRecordResult> response = await client.GetRecordByIdAsync("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.NotNull(response.Content);
		Assert.True(response.Content.Result.ContainsKey("sys_id"));
		Assert.Empty(response.Content.AdditionalProperties);
	}

	/// <summary>
	/// Verifies <c>UpdateRecordAsync</c> still sees the envelope: <see cref="ServiceNowTableRecordResult.Result"/> holds the record.
	/// </summary>
	[Fact]
	public async Task LegacyUpdateRecordAsync_StillSeesTheEnvelope()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<ServiceNowTableRecordResult> response = await client.UpdateRecordAsync("incident", "abc", new Dictionary<string, object> { ["state"] = "7" }, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.NotNull(response.Content);
		Assert.True(response.Content.Result.ContainsKey("sys_id"));
	}

	/// <summary>
	/// Verifies <c>ReplaceRecordAsync</c> still sees the envelope: <see cref="ServiceNowTableRecordResult.Result"/> holds the record.
	/// </summary>
	[Fact]
	public async Task LegacyReplaceRecordAsync_StillSeesTheEnvelope()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<ServiceNowTableRecordResult> response = await client.ReplaceRecordAsync("incident", "abc", new Dictionary<string, object> { ["state"] = "7" }, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.NotNull(response.Content);
		Assert.True(response.Content.Result.ContainsKey("sys_id"));
	}

	/// <summary>
	/// Verifies <c>DeleteRecordAsync</c> still sees the envelope when ServiceNow answers with one.
	/// </summary>
	[Fact]
	public async Task LegacyDeleteRecordAsync_StillSeesTheEnvelope()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<ServiceNowTableRecordResult> response = await client.DeleteRecordAsync("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.NotNull(response.Content);
		Assert.True(response.Content.Result.ContainsKey("sys_id"));
	}

	/// <summary>
	/// Verifies a legacy method and its generic twin, which share one URL template, are told apart by the method name: only the generic one is unwrapped.
	/// </summary>
	[Fact]
	public async Task SameUrl_UnwrapsTheGenericMethodOnly()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> generic = await client.GetAsync<IncidentRecord>("incident", "abc", "v2", cancellationToken: TestContext.Current.CancellationToken);
		using ApiResponse<ServiceNowTableRecordResult> legacy = await client.GetRecordByIdAsync("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(RequestPath(handler, 0), RequestPath(handler, 1));
		AssertIncident(generic.Content);
		Assert.NotNull(legacy.Content);
		Assert.True(legacy.Content.Result.ContainsKey("sys_id"));
	}

	#endregion
}
