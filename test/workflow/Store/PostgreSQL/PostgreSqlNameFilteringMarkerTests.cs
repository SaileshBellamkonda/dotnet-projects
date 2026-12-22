// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Pins that the PostgreSQL stores declare that they apply name patterns.
/// </summary>
/// <remarks>
/// The marker is on the state store the full store extends, so both carry it and whichever one the API asks answers for
/// the facets it exposes. The conformance kit runs its restricted cases only for a store that declares it, so without
/// the marker those cases would skip rather than fail; this test is what makes the loss visible.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PostgreSqlNameFilteringMarkerTests
{
	[Theory]
	[InlineData(typeof(PostgreSqlWorkflowStateStore))]
	[InlineData(typeof(PostgreSqlWorkflowStore))]
	public void PostgreSqlStores_DeclareNameFiltering(Type store)
		=> Assert.True(typeof(IWorkflowNameFilteringStore).IsAssignableFrom(store));
}
