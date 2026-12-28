// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Kafka;

/// <summary>
/// Represents the vendor or distribution source of Kafka.
/// </summary>
public enum KafkaVendor
{
	/// <summary>
	/// Apache Software Foundation, open-source, community-maintained Apache
	/// Kafka.
	/// </summary>
	ApacheSoftwareFoundation,

	/// <summary>
	/// Confluent, Inc., commercial Confluent Platform with Apache Kafka and
	/// extra features.
	/// </summary>
	Confluent,
}
