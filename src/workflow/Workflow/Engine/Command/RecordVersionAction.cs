// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Command;

/// <summary>
/// Requests that a <c>GetVersion</c> call's first-evaluation value be pinned in history for this version key.
/// </summary>
public sealed class RecordVersionAction : WorkflowAction
{
	/// <summary>Gets the version key this action pins a value for.</summary>
	public required string VersionKey { get; init; }

	/// <summary>Gets the value being pinned.</summary>
	public required string Value { get; init; }
}
