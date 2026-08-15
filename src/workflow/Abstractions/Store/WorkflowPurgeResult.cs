// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// What a purge deleted.
/// </summary>
/// <param name="DeletedInstanceCount">The number of instances deleted, counting each instance once however many executions it had.</param>
public sealed record WorkflowPurgeResult(int DeletedInstanceCount);
