// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

global using System;
global using System.Data.Common;
global using System.Diagnostics;
global using System.Diagnostics.CodeAnalysis;
global using System.Runtime.ExceptionServices;
global using System.Threading;
global using System.Threading.Tasks;

global using GoldBull.Berth.Builders;
global using GoldBull.Berth.Configurations;
global using GoldBull.Berth.Containers;

global using JetBrains.Annotations;

global using Microsoft.Extensions.Logging;

global using Xunit;
global using Xunit.Sdk;
#if XUNIT_V3
global using Xunit.v3;

global using LifetimeTask = System.Threading.Tasks.ValueTask;
#else
global using Xunit.Abstractions;

global using LifetimeTask = System.Threading.Tasks.Task;
#endif
