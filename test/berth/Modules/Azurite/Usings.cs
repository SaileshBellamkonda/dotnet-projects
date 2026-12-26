// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

global using System;
global using System.Diagnostics.CodeAnalysis;
global using System.Globalization;
global using System.Linq;
global using System.Net.Http;
global using System.Security.Cryptography.X509Certificates;
global using System.Threading.Tasks;

global using Azure;
global using Azure.Core.Pipeline;
global using Azure.Data.Tables;
global using Azure.Storage.Blobs;
global using Azure.Storage.Queues;

global using GoldBull.Berth.Configurations;
global using GoldBull.Berth.Testing;

global using JetBrains.Annotations;

global using Xunit;
