// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

global using System;
global using System.Diagnostics;
global using System.Threading.Tasks;

global using GoldBull.Berth.Builders;
global using GoldBull.Berth.Modules.Redis;
global using GoldBull.Berth.Networks;
global using GoldBull.Berth.Testing;

global using StackExchange.Redis;

global using Toxiproxy.Net;
global using Toxiproxy.Net.Toxics;

global using Xunit;

global using Proxy = Toxiproxy.Net.Proxy;
