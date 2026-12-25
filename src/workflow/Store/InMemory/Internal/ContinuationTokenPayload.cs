// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// The place in a query's order a continuation token stands for: the last execution of the page before.
/// </summary>
/// <param name="ExecutionCreatedAt">When that execution was created.</param>
/// <param name="InstanceId">Its instance id.</param>
/// <param name="ExecutionId">Its execution id.</param>
/// <param name="Descending">Whether the page was read newest first.</param>
internal readonly record struct ContinuationTokenPayload(DateTime ExecutionCreatedAt, string InstanceId, string ExecutionId, bool Descending);
