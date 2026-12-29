// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// A new acknowledge token.
/// </summary>
public sealed record AcknowledgeTokenCreateRequest
{
	/// <summary>Gets the SHA-256 hash of the token.</summary>
	/// <value>The hash, <see cref="IOpsRotaPlusAcknowledgeTokenStore.TokenHashLength"/> bytes.</value>
	public required ReadOnlyMemory<byte> TokenHash { get; init; }

	/// <summary>Gets the alert that the token acknowledges.</summary>
	/// <value>The <see cref="Alert.Id"/>.</value>
	public required Guid AlertId { get; init; }

	/// <summary>Gets the user that the token acknowledges for.</summary>
	/// <value>The <see cref="User.Id"/>.</value>
	public required Guid UserId { get; init; }

	/// <summary>Gets when the token stops being valid.</summary>
	/// <value>The time in UTC.</value>
	public required DateTime ExpiresAt { get; init; }
}
