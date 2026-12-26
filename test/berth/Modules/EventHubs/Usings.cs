// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

global using System;
global using System.Text;
global using System.Text.RegularExpressions;
global using System.Threading.Tasks;

global using Azure.Messaging.EventHubs;
global using Azure.Messaging.EventHubs.Consumer;
global using Azure.Messaging.EventHubs.Producer;

global using GoldBull.Berth.Builders;
global using GoldBull.Berth.Configurations;
global using GoldBull.Berth.Modules.Azurite;
global using GoldBull.Berth.Networks;
global using GoldBull.Berth.Testing;

global using JetBrains.Annotations;

global using Xunit;
