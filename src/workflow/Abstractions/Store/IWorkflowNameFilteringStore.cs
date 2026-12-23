// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Marks a store that applies the name patterns of its queries.
/// </summary>
/// <remarks>
/// The patterns are the <c>AllowedNamePatterns</c> of <see cref="WorkflowQuery"/>, <see cref="WorkflowTrendQuery"/>,
/// <see cref="WorkflowEntityQuery"/>, <see cref="WorkflowApprovalQuery"/>, <see cref="WorkflowPurgeFilter"/>,
/// <see cref="EntityCleanupRequest"/> and <see cref="EntityCleanupApplyRequest"/>. A store that does not know them
/// ignores them and answers with everything, so a caller that needs the restriction must refuse a store without this
/// marker.
/// <para>
/// A store that carries it applies the patterns of every one of those records it accepts, on each facet it implements:
/// <see langword="null"/> means no restriction, an empty list selects nothing, and anything else selects only what
/// <see cref="WorkflowNamePatterns.IsExecutionAllowed"/> allows. Rows, counts, trends and page boundaries are all
/// computed after the restriction.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1040:Avoid empty interfaces", Justification = "A marker that the server tests a store for; it adds no member, so an existing store needs no change.")]
public interface IWorkflowNameFilteringStore;
