// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api.Contracts;

/// <summary>The release of a legal hold.</summary>
public sealed record LogHoldReleaseRequest
{
	/// <summary>Gets why the hold ends. Required, at most 1000 characters.</summary>
	public string? Reason { get; init; }
}
