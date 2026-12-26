// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

global using System;
global using System.Collections.Generic;
global using System.Diagnostics;
global using System.Diagnostics.CodeAnalysis;
global using System.Net;
global using System.Net.Http;
global using System.Net.Http.Headers;
global using System.Security.Cryptography.X509Certificates;
global using System.Text;
global using System.Threading;
global using System.Threading.Tasks;

global using Elastic.Clients.Elasticsearch;
global using Elastic.Transport;

global using GoldBull.Berth.Builders;
global using GoldBull.Berth.Configurations;
global using GoldBull.Berth.Testing;

global using JetBrains.Annotations;

global using Microsoft.Extensions.Configuration;
global using Microsoft.Extensions.DependencyInjection;

global using OpenTelemetry;
global using OpenTelemetry.Resources;
global using OpenTelemetry.Trace;

global using Xunit;
