// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>Whom to tell that an override was added or cancelled.</summary>
/// <remarks>It holds identifiers only, so that nothing a notice starts records a name or an address.</remarks>
public sealed record HandOverNotice
{
	/// <summary>Gets the override.</summary>
	/// <value>The <see cref="OnCallOverride.Id"/>.</value>
	public required Guid OverrideId { get; init; }

	/// <summary>Gets the people to tell.</summary>
	/// <value>The user identifiers.</value>
	public required IReadOnlyList<Guid> RecipientIds { get; init; }

	/// <summary>Gets a value indicating whether the override was cancelled.</summary>
	/// <value><see langword="false"/> for an override that was added.</value>
	public bool Cancelled { get; init; }
}
