// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>How many instances a purge removed.</summary>
public sealed record PurgeResponse
{
	/// <summary>Gets the number of instances deleted.</summary>
	public required int DeletedInstanceCount { get; init; }
}
