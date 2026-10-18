// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Groups every test class that shares one <see cref="PostgreSqlContainerFixture"/> container for this project's
/// own run — a distinct instance from <c>Workflow.Store.PostgreSQL.Tests</c>'s own <c>PostgreSqlCollection</c>,
/// since xUnit collections (and the fixtures they own) do not cross test-assembly boundaries.
/// </summary>
/// <remarks>
/// Parallelization disabled for the same reason <c>RealStoreWorkerRoundTripTests</c>' own
/// <c>RoundTripPostgreSqlCollection</c> disables it: every test here drives a real admin-issued API key and, for
/// the long-poll timing test, real wall-clock assertions — both are sensitive to contention from sibling tests
/// racing the same container.
/// </remarks>
[CollectionDefinition(nameof(HttpStorePostgreSqlCollection), DisableParallelization = true)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit collection-definition marker type; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix",
	Justification = "xUnit's own convention for a collection-definition marker type is an '*Collection' suffix.")]
public sealed class HttpStorePostgreSqlCollection : ICollectionFixture<PostgreSqlContainerFixture>;
