// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

/// <summary>
/// Serializes every test that hosts the API.
/// </summary>
/// <remarks>
/// <see cref="WorkflowApiFactory"/> configures the host through environment variables, which are process-global —
/// see that type's remarks for why no other channel is available. Running these classes in parallel would let one
/// test's settings decide another's host, producing failures that depend on scheduling.
/// </remarks>
[CollectionDefinition(nameof(WorkflowApiCollection), DisableParallelization = true)]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix",
	Justification = "xUnit collection-definition types are named for the collection they define; this is not a collection type.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit collection definition; must be public for test discovery.")]
public sealed class WorkflowApiCollection;
