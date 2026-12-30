# GoldBull.Berth.Modules.Kafka

A throwaway Apache Kafka container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of
the Kafka module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
KafkaContainer kafka = new KafkaBuilder("apache/kafka:4.1.1@sha256:0bc1bb2478f45b6cea78864df86acdc11e8df2c5172477819a4d12942cbe5d40").Build();

await kafka.StartAsync(cancellationToken);

string bootstrapAddress = kafka.GetBootstrapAddress();
```

The module takes Apache Kafka and Confluent Platform images. The broker accepts connections without authentication, so
use the container for tests only. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

**Licence:** the images are not covered by the licence of this package.

- `apache/kafka` and `apache/kafka-native` hold Apache Kafka under the Apache License, Version 2.0.
- `confluentinc` images are published by Confluent. Some of their content is under the
  [Confluent Community License](https://www.confluent.io/confluent-community-license/): by downloading or using it you
  agree to that agreement, which does not allow offering an online service that competes with Confluent's. Other content,
  for example in `cp-schema-registry`, is under the Confluent Enterprise License and needs a subscription. Read the terms
  of each image before you use it.

The tests of this module run these images: `apache/kafka:4.1.1`, `apache/kafka-native:4.4.0`,
`confluentinc/cp-kafka` 6.1.9, 7.5.12 and 8.2.4, and `confluentinc/cp-kcat:8.2.5`. The one test that needs
`confluentinc/cp-schema-registry` does not run unless you ask for it.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
