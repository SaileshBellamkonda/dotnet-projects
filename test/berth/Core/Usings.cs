// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

global using System;
global using System.Collections.Generic;
global using System.Globalization;
global using System.IO;
global using System.Linq;
global using System.Net;
global using System.Net.Http;
global using System.Net.Sockets;
global using System.Runtime.CompilerServices;
global using System.Text;
global using System.Threading;
global using System.Threading.Tasks;

global using GoldBull.Berth;
global using GoldBull.Berth.Builders;
global using GoldBull.Berth.Clients;
global using GoldBull.Berth.Configurations;
global using GoldBull.Berth.Containers;
global using GoldBull.Berth.Models;
global using GoldBull.Berth.Networks;
global using GoldBull.Berth.Runtimes.Cli;
global using GoldBull.Berth.Testing;

global using ICSharpCode.SharpZipLib.Tar;

global using JetBrains.Annotations;

global using Microsoft.Extensions.Logging.Abstractions;
global using Microsoft.Extensions.Logging.Testing;

global using Moq;

global using ReflectionMagic;

global using Xunit;
global using Xunit.Sdk;
