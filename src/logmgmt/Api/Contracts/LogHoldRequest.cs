// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api.Contracts;

/// <summary>A legal hold to place.</summary>
public sealed record LogHoldRequest
{
	/// <summary>Gets the application, absent for all applications.</summary>
	public Guid? ApplicationId { get; init; }

	/// <summary>Gets the start of the held range, inclusive. Required.</summary>
	public DateTimeOffset? From { get; init; }

	/// <summary>Gets the end of the held range, exclusive. Required.</summary>
	public DateTimeOffset? To { get; init; }

	/// <summary>Gets why the data is held. Required, at most 1000 characters.</summary>
	public string? Reason { get; init; }
}
