// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

global using System.Collections.Generic;
global using System.Collections.Immutable;
global using System.Data.Common;
global using System.Diagnostics.CodeAnalysis;
global using System.Linq;
global using System.Threading.Tasks;

global using Dapper;

global using GoldBull.Berth.Modules.PostgreSql;
global using GoldBull.Berth.Modules.Redis;
global using GoldBull.Berth.Testing;
global using GoldBull.Berth.Xunit;

global using JetBrains.Annotations;

global using Npgsql;

global using StackExchange.Redis;

global using Xunit;
global using Xunit.Sdk;
global using Xunit.v3;
