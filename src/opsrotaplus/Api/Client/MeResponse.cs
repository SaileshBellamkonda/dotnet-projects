// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// Who the caller is and what they may do.
/// </summary>
public sealed record MeResponse
{
	/// <summary>Gets the identifier of the active user the caller is, or nothing when there is none.</summary>
	/// <value>The identifier of the active user the caller is, or nothing when there is none.</value>
	public Guid? UserId { get; init; }

	/// <summary>Gets the names of the policies granted to the caller.</summary>
	/// <value>The names of the policies granted to the caller.</value>
	public required IReadOnlyList<string> Policies { get; init; }
}
