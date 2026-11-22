// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Server;

/// <summary>
/// Serializes every test that hosts the app.
/// </summary>
/// <remarks>
/// <see cref="WorkflowServerFactory"/> configures the host through environment variables, which are process-global
/// — see that type's remarks. Running these classes in parallel would let one test's settings decide another's
/// host.
/// </remarks>
[CollectionDefinition(nameof(WorkflowServerCollection), DisableParallelization = true)]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix",
	Justification = "xUnit collection-definition types are named for the collection they define; this is not a collection type.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit collection definition; must be public for test discovery.")]
public sealed class WorkflowServerCollection;
