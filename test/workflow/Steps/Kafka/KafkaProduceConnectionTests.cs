// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Confluent.Kafka;

using GoldBull.Workflow.Steps.Kafka.Internal;

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>How the settings of a <c>kafka</c> connection are read, as <see cref="IKafkaSteps"/> documents them.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KafkaProduceConnectionTests
{
	private static readonly KafkaProduceRequestV1 _request = new(KafkaStepsHost.NAME, "orders", "{}", "id-1");

	[Fact]
	public async Task ProduceV1Async_SaslConnection_GivesItsSettingsToTheClient()
	{
		FakeKafka kafka = new();
		await using ServiceProvider provider = KafkaStepsHost.Services(kafka, static options => options.AllowedDestinations.Add("*"));

		_ = await provider.ProduceAsync(_request).ConfigureAwait(true);

		KafkaConnectionSettings settings = Assert.Single(kafka.Connections);
		Assert.Equal(
			("broker.example.test:9093", SecurityProtocol.SaslSsl, SaslMechanism.ScramSha512, "producer", KafkaStepsHost.PASSWORD),
			(settings.BootstrapServers, settings.SecurityProtocol, settings.SaslMechanism, settings.User, settings.Password));
	}

	// A broker on its own cannot show the wait for every replica, so this reads what the client is told
	[Fact]
	public void ProduceConfiguration_WaitsForEveryInSyncReplicaAndProducesOnce()
	{
		ProducerConfig config = KafkaClientLink.Configure(new KafkaConnectionSettings { BootstrapServers = "broker:9092" });

		Assert.Equal((Acks.All, true), (config.Acks, config.EnableIdempotence));
	}

	[Theory]
	[InlineData("Plaintext")]
	[InlineData("SaslPlaintext")]
	public async Task ProduceV1Async_ProtocolWithoutTls_IsRefusedUnlessAllowed(string protocol)
	{
		Dictionary<string, string?> settings = KafkaStepsHost.Connection();
		settings[$"Connections:{KafkaStepsHost.NAME}:SecurityProtocol"] = protocol;
		FakeKafka kafka = new();
		await using ServiceProvider provider = KafkaStepsHost.Services(kafka, static options => options.AllowedDestinations.Add("*"), settings);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.ProduceAsync(_request)).ConfigureAwait(true);

		Assert.Contains("AllowPlaintext", failure.Message, StringComparison.Ordinal);
		Assert.Empty(kafka.Connections);
	}

	[Theory]
	[InlineData("BootstrapServers", "")]
	[InlineData("SecurityProtocol", "none")]
	[InlineData("SaslMechanism", "")]
	[InlineData("SaslMechanism", "GSSAPI")]
	[InlineData("User", "")]
	[InlineData("Password", "")]
	public async Task ProduceV1Async_UnusableSetting_FailsBeforeAnyConnection(string setting, string value)
	{
		Dictionary<string, string?> settings = KafkaStepsHost.Connection();
		settings[$"Connections:{KafkaStepsHost.NAME}:{setting}"] = value;
		FakeKafka kafka = new();
		await using ServiceProvider provider = KafkaStepsHost.Services(kafka, static options => options.AllowedDestinations.Add("*"), settings);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.ProduceAsync(_request)).ConfigureAwait(true);

		Assert.Contains(setting, failure.Message, StringComparison.Ordinal);
		Assert.Empty(kafka.Connections);
	}
}
