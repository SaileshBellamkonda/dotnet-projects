// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// What a store knows about an acknowledge token and about its alert.
/// </summary>
public sealed record AcknowledgeToken
{
	/// <summary>Gets the alert that the token acknowledges.</summary>
	/// <value>The <see cref="Alert.Id"/>.</value>
	public required Guid AlertId { get; init; }

	/// <summary>Gets the user that the token acknowledges for.</summary>
	/// <value>The <see cref="User.Id"/>.</value>
	public required Guid UserId { get; init; }

	/// <summary>Gets whether the token can still be used.</summary>
	/// <value>The state.</value>
	public required AcknowledgeTokenState State { get; init; }

	/// <summary>Gets the state of the alert.</summary>
	/// <value>The state.</value>
	public required AlertStatus AlertStatus { get; init; }

	/// <summary>Gets when the alert was acknowledged.</summary>
	/// <value>The time in UTC, or <see langword="null"/> when the alert holds no acknowledgement.</value>
	public DateTime? AlertAcknowledgedAt { get; init; }
}
