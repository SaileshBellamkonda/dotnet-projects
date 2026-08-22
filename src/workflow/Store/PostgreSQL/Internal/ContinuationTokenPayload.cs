// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// The decoded shape of an opaque <see cref="IWorkflowStateStore.QueryAsync"/> continuation token: a keyset
/// pagination cursor on <c>(EXECUTION_CREATED_AT, INSTANCE_ID, EXECUTION_ID)</c>, and the direction it was walking.
/// </summary>
/// <param name="ExecutionCreatedAt">The last returned row's execution creation time.</param>
/// <param name="InstanceId">The last returned row's instance ID.</param>
/// <param name="Descending">Whether the page was read newest first. A token without this member was read oldest first.</param>
/// <param name="ExecutionId">The last returned row's execution ID, or <see langword="null"/> in a token without it: the next page then starts after the instance.</param>
internal readonly record struct ContinuationTokenPayload(DateTime ExecutionCreatedAt, string InstanceId, bool Descending = false, string? ExecutionId = null);
