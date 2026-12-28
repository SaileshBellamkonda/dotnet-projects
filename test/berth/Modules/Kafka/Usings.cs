// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

global using System;
global using System.Diagnostics.CodeAnalysis;
global using System.Text;
global using System.Threading.Tasks;

global using Confluent.Kafka;
global using Confluent.Kafka.SyncOverAsync;
global using Confluent.SchemaRegistry;
global using Confluent.SchemaRegistry.Serdes;

global using GoldBull.Berth.Builders;
global using GoldBull.Berth.Containers;
global using GoldBull.Berth.Networks;
global using GoldBull.Berth.Testing;

global using JetBrains.Annotations;

global using Xunit;
