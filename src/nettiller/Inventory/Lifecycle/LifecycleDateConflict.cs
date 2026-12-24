// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// Two lifecycle sources that state different dates for one model. The date of the earlier source counts.
/// </summary>
/// <remarks>
/// <para>A conflict is listed once per model and kind of date, however many devices have the model.</para>
/// </remarks>
public sealed record LifecycleDateConflict
{
	/// <summary>Gets the manufacturer.</summary>
	/// <value>The manufacturer of the record that counts.</value>
	public required string Manufacturer { get; init; }

	/// <summary>Gets the model.</summary>
	/// <value>The model of the record that counts.</value>
	public required string Model { get; init; }

	/// <summary>Gets which date differs.</summary>
	/// <value>One of the kinds of <see cref="LifecycleDateKind"/>.</value>
	public required LifecycleDateKind Kind { get; init; }

	/// <summary>Gets the source whose date counts.</summary>
	/// <value>The name of the earlier source.</value>
	public required string KeptSource { get; init; }

	/// <summary>Gets the date that counts.</summary>
	/// <value>The date of the earlier source.</value>
	public required DateOnly KeptDate { get; init; }

	/// <summary>Gets the other source.</summary>
	/// <value>The name of the later source.</value>
	public required string OtherSource { get; init; }

	/// <summary>Gets the date that does not count.</summary>
	/// <value>The date of the later source.</value>
	public required DateOnly OtherDate { get; init; }
}
