// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Runs the entire provider-agnostic conformance kit (<see cref="WorkflowStoreConformanceTests"/>)
/// against <see cref="HttpWorkflowStore"/> — the concrete, end-to-end proof that claim/lease/checkpoint/crash
/// recovery survive the HTTP hop, at zero additional test-writing cost beyond supplying
/// <see cref="HttpWorkflowStoreFactory"/>, the same way <c>PostgreSqlWorkflowStoreConformanceTests</c> proves the
/// PostgreSQL provider.
/// </summary>
/// <remarks>
/// The HTTP store only reads connectors, so the cases publish into the store the API serves the hub with and read them
/// back over HTTP.
/// </remarks>
[Collection(nameof(HttpStorePostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class HttpWorkflowStoreConformanceTests : WorkflowStoreConformanceTests
{
	private readonly HttpWorkflowStoreFactory _factory;

	/// <summary>Initializes a new instance of the <see cref="HttpWorkflowStoreConformanceTests"/> class.</summary>
	/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="HttpStorePostgreSqlCollection"/>.</param>
	public HttpWorkflowStoreConformanceTests(PostgreSqlContainerFixture fixture)
		: this(new HttpWorkflowStoreFactory(fixture))
	{
	}

	private HttpWorkflowStoreConformanceTests(HttpWorkflowStoreFactory factory)
		: base(factory) => _factory = factory;

	/// <inheritdoc/>
	protected override IWorkflowConnectorPublishingStore? ConnectorPublisher => _factory.GetServedStore(Store.HubName) as IWorkflowConnectorPublishingStore;
}

/// <summary>
/// Runs the query/purge conformance kit (<see cref="WorkflowStateStoreConformanceTests"/>) against
/// <see cref="HttpWorkflowStore"/> — proving <c>WorkflowQuery</c>/<c>WorkflowPurgeFilter</c> round-trip correctly
/// as SPI-native wire types on the store plane, not just the narrower control-plane read shape.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="HttpStorePostgreSqlCollection"/>.</param>
[Collection(nameof(HttpStorePostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class HttpWorkflowStateStoreConformanceTests(PostgreSqlContainerFixture fixture)
	: WorkflowStateStoreConformanceTests(new HttpWorkflowStateStoreFactory(fixture));
