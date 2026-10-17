// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Runs the query/purge conformance kit (<see cref="WorkflowStateStoreConformanceTests"/>) against the full
/// <see cref="PostgreSqlWorkflowStore"/> aggregate — the baseline run, matching how every other conformance test in
/// this project already exercises the provider.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class PostgreSqlWorkflowStoreStateStoreConformanceTests(PostgreSqlContainerFixture fixture)
	: WorkflowStateStoreConformanceTests(new PostgreSqlWorkflowStateStoreFactory(fixture.DataSource));

/// <summary>
/// Runs the same query/purge conformance kit a second time, against a bare, directly-constructed
/// <see cref="PostgreSqlWorkflowStateStore"/> — the concrete proof that the store SPI's state/transport split is a
/// real implementation seam, not just an interface split on paper: every assertion in this run passes with no
/// claim/lease/queue machinery anywhere in reach of the store under test.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class PostgreSqlWorkflowStateStoreOnlyConformanceTests(PostgreSqlContainerFixture fixture)
	: WorkflowStateStoreConformanceTests(new PostgreSqlWorkflowStateStoreOnlyFactory(fixture.DataSource));
