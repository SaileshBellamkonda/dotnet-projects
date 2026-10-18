// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Integration;

/// <summary>
/// Serializes every test that hosts the API through <see cref="WorkflowApiFactory"/>'s process-global environment
/// variables, and shares one real PostgreSQL container across them.
/// </summary>
[CollectionDefinition(nameof(RoundTripPostgreSqlCollection), DisableParallelization = true)]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix",
	Justification = "xUnit collection-definition types are named for the collection they define; this is not a collection type.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit collection definition; must be public for test discovery.")]
public sealed class RoundTripPostgreSqlCollection : ICollectionFixture<PostgreSqlContainerFixture>;
