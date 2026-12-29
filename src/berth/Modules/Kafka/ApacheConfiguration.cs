// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Kafka;

/// <inheritdoc cref="IKafkaVendorConfiguration" />
internal sealed class ApacheConfiguration : IKafkaVendorConfiguration
{
	static ApacheConfiguration()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ApacheConfiguration" /> class.
	/// </summary>
	private ApacheConfiguration()
	{
	}

	/// <summary>
	/// Gets the singleton instance of the Apache vendor configuration.
	/// </summary>
	public static IKafkaVendorConfiguration Instance { get; }
		= new ApacheConfiguration();

	/// <inheritdoc />
	public KafkaVendor Vendor
		=> KafkaVendor.ApacheSoftwareFoundation;

	/// <inheritdoc />
	public ConsensusProtocol GetConsensusProtocol(IImage image) => ConsensusProtocol.KRaft;

	/// <inheritdoc />
	public bool IsImageFromVendor(IImage image) => image.Repository.Contains("apache", StringComparison.Ordinal) || image.Repository.Contains("bitnami", StringComparison.Ordinal);

	/// <inheritdoc />
	public void Validate(KafkaConfiguration resourceConfiguration)
	{
		const string message = "Local ZooKeeper is not supported for Apache Kafka images. Configure an external ZooKeeper.";

		bool isZooKeeperConsensus = resourceConfiguration.ConsensusProtocol == ConsensusProtocol.ZooKeeper;

		bool hasLocalZooKeeper = isZooKeeperConsensus && resourceConfiguration.Environments.TryGetValue("KAFKA_ZOOKEEPER_CONNECT", out string? connectionString) && connectionString.StartsWith("localhost", StringComparison.Ordinal);

		_ = Guard.Argument(resourceConfiguration, nameof(IContainerConfiguration.Image))
			.ThrowIf(_ => hasLocalZooKeeper, argument => new ArgumentException(message, argument.Name));
	}

	/// <inheritdoc />
	public string CreateStartupScript(KafkaConfiguration resourceConfiguration, KafkaContainer container)
	{
		var advertisedListeners = new List<string>
		{
			"PLAINTEXT://" + container.Hostname + ":" + container.GetMappedPublicPort(KafkaBuilder.KAFKA_PORT),
			"BROKER://" + container.IpAddress + ":" + KafkaBuilder.BROKER_PORT
		};
		advertisedListeners.AddRange(container.AdvertisedListeners ?? []);

		using var startupScript = new StringWriter();
		startupScript.NewLine = "\n";
		startupScript.WriteLine("#!/bin/bash");
		startupScript.WriteLine("export KAFKA_ADVERTISED_LISTENERS=" + string.Join(",", advertisedListeners));
		startupScript.WriteLine("exec /etc/kafka/docker/run");
		return startupScript.ToString();
	}
}
