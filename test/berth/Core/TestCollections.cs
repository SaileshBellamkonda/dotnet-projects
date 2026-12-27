// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Berth.Tests;

// Upstream runs the platform tests in a process of their own. Here all tests share one, and an exposed host port adds the
// forwarding network to every later container, so those tests run alone, after the tests that run in parallel.
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public collection definitions and orderers.")]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "The name states what the type stands for in the tests.")]
[CollectionDefinition(nameof(PortForwardingCollection), DisableParallelization = true)]
public sealed class PortForwardingCollection;
