// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>
/// What the produce step refuses before it opens a connection: an incomplete request, and a topic that the options do not list, as
/// <see cref="KafkaStepOptions.AllowedDestinations"/> documents.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KafkaProduceValidationTests
{
	[Theory]
	[InlineData("", "orders", "id-1")]
	[InlineData("events", "", "id-1")]
	[InlineData("events", "orders", "")]
	[InlineData("events", "orders", "  ")]
	public async Task ProduceV1Async_IncompleteRequest_FailsBeforeAnyConnection(string connection, string topic, string messageId)
	{
		FakeKafka kafka = new();
		await using ServiceProvider provider = KafkaStepsHost.Services(kafka, static options => options.AllowedDestinations.Add("*"));

		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.ProduceAsync(new KafkaProduceRequestV1(connection, topic, "{}", messageId))).ConfigureAwait(true);

		Assert.Empty(kafka.Connections);
	}

	[Theory]
	[InlineData(null, "orders")]
	[InlineData("billing", "orders")]
	[InlineData("orders", "orders-audit")]
	[InlineData("billing*", "orders")]
	public async Task ProduceV1Async_TopicNotAllowed_FailsBeforeAnyConnection(string? allowed, string topic)
	{
		FakeKafka kafka = new();
		await using ServiceProvider provider = KafkaStepsHost.Services(kafka, options =>
		{
			if (allowed is not null)
			{
				options.AllowedDestinations.Add(allowed);
			}
		});

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.ProduceAsync(new KafkaProduceRequestV1(KafkaStepsHost.NAME, topic, "{}", "id-1"))).ConfigureAwait(true);

		Assert.Contains(topic, failure.Message, StringComparison.Ordinal);
		Assert.Empty(kafka.Connections);
	}

	[Theory]
	[InlineData("orders")]
	[InlineData("ord*")]
	public async Task ProduceV1Async_AllowedTopic_ProducesTheRequest(string allowed)
	{
		FakeKafka kafka = new();
		await using ServiceProvider provider = KafkaStepsHost.Services(kafka, options => options.AllowedDestinations.Add(allowed));
		KafkaProduceRequestV1 request = new(KafkaStepsHost.NAME, "orders", "{}", "id-1");

		KafkaProduceResultV1 result = await provider.ProduceAsync(request).ConfigureAwait(true);

		Assert.Equal(("orders", "id-1"), (result.Topic, result.MessageId));
		Assert.Same(request, Assert.Single(kafka.Produced));
	}
}
