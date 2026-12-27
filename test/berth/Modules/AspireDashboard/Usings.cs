// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

global using System;
global using System.Diagnostics;
global using System.Net;
global using System.Net.Http;
global using System.Text.Json;
global using System.Threading.Tasks;

global using GoldBull.Berth.Testing;

global using OpenTelemetry;
global using OpenTelemetry.Exporter;
global using OpenTelemetry.Resources;
global using OpenTelemetry.Trace;

global using Xunit;
