// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

global using System;
global using System.Data;
global using System.Data.Common;
global using System.Diagnostics.CodeAnalysis;
global using System.Threading;
global using System.Threading.Tasks;

global using GoldBull.Berth.Builders;
global using GoldBull.Berth.Configurations;
global using GoldBull.Berth.Testing;
global using GoldBull.Berth.Xunit;

global using JetBrains.Annotations;

global using Npgsql;

global using QuestDB;

global using Xunit;
global using Xunit.Sdk;
