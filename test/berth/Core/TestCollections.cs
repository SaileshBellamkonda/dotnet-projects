// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

using Xunit.v3;

[assembly: TestCollectionOrderer(typeof(GoldBull.Berth.Tests.ResourceReaperRunsLast))]

namespace GoldBull.Berth.Tests;

// Upstream runs the platform and reaper tests in processes of their own. Here all tests share one, and some change what
// the whole process sees: an exposed host port adds the forwarding network to every later container, and a disposed
// resource reaper removes the containers of the session, the forwarding container among them. So those tests run alone,
// after the tests that run in parallel, and the reaper tests run after everything else.
[CollectionDefinition(nameof(PortForwardingCollection), DisableParallelization = true)]
public sealed class PortForwardingCollection;

[CollectionDefinition(nameof(ResourceReaperCollection), DisableParallelization = true)]
public sealed class ResourceReaperCollection;

public sealed class ResourceReaperRunsLast : ITestCollectionOrderer
{
	public IReadOnlyCollection<TTestCollection> OrderTestCollections<TTestCollection>(IReadOnlyCollection<TTestCollection> testCollections)
		where TTestCollection : ITestCollection
	{
		return testCollections.OrderBy(testCollection => testCollection.TestCollectionDisplayName == nameof(ResourceReaperCollection)).ToArray();
	}
}
