// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Web.WorkflowDemo.Orders;
using GoldBull.Web.WorkflowDemo.Support;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>
/// What a person types into the screens, or what the start form sends, goes to the API as text: no .NET type is there to
/// write it the way the workflows read it.
/// </summary>
[Trait("Category", "Docker")]
[Collection(DemoCollection.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DemoTypedByHandTests(DemoFixture fixture)
{
	[Fact]
	public async Task TheStartFormOfANewCustomer_IsAcceptedAsItSendsIt()
	{
		using DemoHubDriver support = new(fixture.Demo, DemoHubs.SUPPORT);

		string id = await StartAsync(support, OnboardCustomerWorkflow.NAME, """{"name":"Ada","email":"ada@example.com","plan":"Business","seats":3,"sendWelcome":false}""");

		await support.UntilAsync(id, static state => state.Status.IsTerminal());
		CustomerAccount account = await support.ResultAsync<CustomerAccount>(id);
		Assert.False(account.Welcomed);
	}

	[Fact]
	public async Task AnOrderTypedByHand_TakesTheCarriersEventAndSaysHowItEndedInWords()
	{
		using DemoHubDriver orders = new(fixture.Demo, DemoHubs.ORDERS);
		string id = DemoHubDriver.NewId();
		await StartAsync(orders, OrderFulfilmentWorkflow.NAME, $$"""{"orderId":"{{id}}"}""", id);
		WorkflowInstanceResponse parcel = Assert.Single(await orders.ChildrenAsync(id, 1));

		using ApiResponse<string> raised = await orders.Api.RaiseWorkflowEventAsync(
			DemoHubs.ORDERS, parcel.InstanceId, ShipmentWorkflow.PICKED_UP_EVENT, Json("""{"carrier":"post"}"""), TestContext.Current.CancellationToken);
		Assert.True(raised.IsSuccessStatusCode, raised.Error?.Message);

		WorkflowSnapshot state = await orders.UntilStatusAsync(id, WorkflowStatus.Completed);
		Assert.Contains("\"Shipped\"", state.Output, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ARestockTypedByHand_ChangesTheStock()
	{
		using DemoHubDriver orders = new(fixture.Demo, DemoHubs.ORDERS);
		string sku = DemoHubDriver.NewId();

		using ApiResponse<string> signalled = await orders.Api.SignalEntityAsync(
			DemoHubs.ORDERS, InventoryEntity.NAME, sku, new SignalEntityRequest { Operation = InventoryEntity.RESTOCK, Input = Json("""{"quantity":5}""") }, TestContext.Current.CancellationToken);
		Assert.True(signalled.IsSuccessStatusCode, signalled.Error?.Message);

		string? state = null;
		for (int attempt = 0; attempt < 300 && state?.Contains("105", StringComparison.Ordinal) != true; attempt++)
		{
			await Task.Delay(100, TestContext.Current.CancellationToken);
			using ApiResponse<EntityResponse> entity = await orders.Api.GetEntityAsync(DemoHubs.ORDERS, InventoryEntity.NAME, sku, includeState: true, TestContext.Current.CancellationToken);
			state = entity.Content?.State;
		}

		Assert.Contains("105", state, StringComparison.Ordinal);
	}

	private static JsonElement Json(string text)
	{
		using JsonDocument document = JsonDocument.Parse(text);
		return document.RootElement.Clone();
	}

	private static async Task<string> StartAsync(DemoHubDriver hub, string name, string input, string? instanceId = null)
	{
		string id = instanceId ?? DemoHubDriver.NewId();
		using ApiResponse<StartWorkflowResponse> started = await hub.Api
			.StartWorkflowAsync(hub.Hub, new StartWorkflowRequest { Name = name, Version = "V1", InstanceId = id, Input = Json(input) }, TestContext.Current.CancellationToken)
			.ConfigureAwait(false);
		Assert.True(started.IsSuccessStatusCode, started.Error?.Message);

		return id;
	}
}
