// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// One entry in the history of an alert.
/// </summary>
/// <remarks>
/// The store sets the time. An event holds no contact detail and no name of a person.
/// </remarks>
public sealed record AlertEvent
{
	/// <summary>Gets the alert.</summary>
	/// <value>The <see cref="Alert.Id"/>.</value>
	public required Guid AlertId { get; init; }

	/// <summary>Gets the run of the alert when this happened.</summary>
	/// <value>The run number.</value>
	public required int RunNumber { get; init; }

	/// <summary>Gets what happened.</summary>
	/// <value>The kind.</value>
	public required AlertEventKind Kind { get; init; }

	/// <summary>Gets the user who caused the event.</summary>
	/// <value>The <see cref="User.Id"/>, or <see langword="null"/>.</value>
	public Guid? ActorUserId { get; init; }

	/// <summary>Gets more about the event.</summary>
	/// <value>Fixed text and identifiers, or <see langword="null"/>.</value>
	/// <remarks>Never put a provider's error text, a name, an address or alert data here.</remarks>
	public string? Detail { get; init; }
}
