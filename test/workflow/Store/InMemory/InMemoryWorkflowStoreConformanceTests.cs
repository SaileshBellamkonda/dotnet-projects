// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Runs the store suites of the conformance kit (<see cref="WorkflowStoreConformanceTests"/>) against the in-memory store.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class InMemoryWorkflowStoreConformanceTests()
	: WorkflowStoreConformanceTests(new InMemoryWorkflowStoreFactory());
