// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// The alert and user of a token that was just used.
/// </summary>
public sealed record AcknowledgeTokenUse
{
	/// <summary>Gets the alert that the token acknowledges.</summary>
	/// <value>The <see cref="Alert.Id"/>.</value>
	public required Guid AlertId { get; init; }

	/// <summary>Gets the user that the token acknowledges for.</summary>
	/// <value>The <see cref="User.Id"/>.</value>
	public required Guid UserId { get; init; }
}
