// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.RabbitMq;

/// <summary>
/// What the publish step refuses before it opens a connection: an incomplete request, and a destination that the options do not list.
/// The destination is <c>{exchange}/{routingKey}</c>, as <see cref="RabbitMqStepOptions.AllowedDestinations"/> documents.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RabbitMqPublishValidationTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData("", "created", "id-1")]
	[InlineData("broker", "created", "")]
	[InlineData("broker", "created", "  ")]
	[InlineData("broker", "", "id-1")]
	public async Task PublishAsync_IncompleteRequest_FailsBeforeAnyConnection(string connection, string routingKey, string messageId)
	{
		// An empty routing key on the default exchange names no queue.
		FakeRabbitMqBroker broker = new();
		using ServiceProvider provider = RabbitMqStepsHost.Services(broker, static options => options.AllowedDestinations.Add("*"));

		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().PublishAsync(
			new RabbitMqPublishRequestV1(connection, "", routingKey, "{}", messageId), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Empty(broker.Connections);
	}

	[Theory]
	[InlineData(null, "orders", "created")]
	[InlineData("orders/cancelled", "orders", "created")]
	[InlineData("orders/created", "Orders", "created")]
	[InlineData("/orders", "orders", "")]
	[InlineData("billing/*", "orders", "created")]
	public async Task PublishAsync_DestinationNotAllowed_FailsBeforeAnyConnection(string? allowed, string exchange, string routingKey)
	{
		FakeRabbitMqBroker broker = new();
		using ServiceProvider provider = RabbitMqStepsHost.Services(broker, options =>
		{
			if (allowed is not null)
			{
				options.AllowedDestinations.Add(allowed);
			}
		});

		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().PublishAsync(
			new RabbitMqPublishRequestV1(RabbitMqStepsHost.NAME, exchange, routingKey, "{}", "id-1"), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Empty(broker.Connections);
	}

	[Theory]
	[InlineData("orders/created", "orders", "created")]
	[InlineData("orders/*", "orders", "created")]
	[InlineData("/orders.in", "", "orders.in")]
	public async Task PublishAsync_AllowedDestination_PublishesTheRequest(string allowed, string exchange, string routingKey)
	{
		FakeRabbitMqBroker broker = new();
		using ServiceProvider provider = RabbitMqStepsHost.Services(broker, options => options.AllowedDestinations.Add(allowed));
		RabbitMqPublishRequestV1 request = new(RabbitMqStepsHost.NAME, exchange, routingKey, "{}", "id-1");

		RabbitMqPublishResultV1 result = await provider.Steps().PublishAsync(request, cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal((exchange, routingKey, "id-1"), (result.Exchange, result.RoutingKey, result.MessageId));
		Assert.Same(request, Assert.Single(broker.Published));
	}
}
