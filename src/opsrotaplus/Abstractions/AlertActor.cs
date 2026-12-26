// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Who acknowledged, resolved, reassigned or changed an alert.
/// </summary>
/// <remarks>
/// The name can be an e-mail address. It is kept on the alert only; an alert event carries <see cref="UserId"/> and never the name.
/// </remarks>
public sealed record AlertActor
{
	/// <summary>Gets the user, when the actor is a known one.</summary>
	/// <value>The <see cref="User.Id"/> of the actor, or <see langword="null"/>.</value>
	public Guid? UserId { get; init; }

	/// <summary>Gets the name of the actor.</summary>
	/// <value>A display name or the name of the calling system.</value>
	public required string Name { get; init; }
}
