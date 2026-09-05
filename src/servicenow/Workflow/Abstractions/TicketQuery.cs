// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Describes one read of the tickets of a single assignment group, as the product-independent part of the find step hands it to the product-specific part.
/// </summary>
/// <param name="TicketType">The kind of ticket to read (<see cref="TicketDedupInputV1.TicketType"/>).</param>
/// <param name="AssignmentGroup">The assignment group to read, as it was named in the input.</param>
/// <param name="Fields">
/// The fields to fetch for every ticket: the requested, comparison, exact-match, derived-source, number, record-identifier and order fields, already combined and
/// without duplicates.
/// </param>
/// <param name="Limit">
/// The most tickets to return. The caller asks for one more than it will use, so that a group that holds more can be recognized as truncated.
/// </param>
/// <remarks>
/// <para>
/// This type is used inside one step and is never serialized into the workflow history, so it is sealed and carries no version suffix. A product returns the tickets in the
/// requested order and returns no more than <see cref="Limit"/> of them.
/// </para>
/// </remarks>
public sealed record TicketQuery(string TicketType, string AssignmentGroup, IReadOnlyList<string> Fields, int Limit)
{
	/// <summary>
	/// Gets or sets a filter on the tickets, in the product's own syntax.
	/// </summary>
	/// <value>A filter, or <see langword="null"/> for none.</value>
	public string? Filter { get; init; }

	/// <summary>
	/// Gets or sets the field that orders the tickets.
	/// </summary>
	/// <value>A field name, or <see langword="null"/> for the product's creation time.</value>
	public string? OrderBy { get; init; }

	/// <summary>
	/// Gets or sets whether <see cref="OrderBy"/> sorts from the highest value down.
	/// </summary>
	/// <value><see langword="false"/> (the default) sorts ascending.</value>
	public bool OrderDescending { get; init; }

	/// <summary>
	/// Gets or sets whether field values are read as display values.
	/// </summary>
	/// <value><see langword="false"/> (the default) reads the stored values.</value>
	public bool UseDisplayValues { get; init; }

	/// <summary>
	/// Gets or sets additional data from the request for the product-specific part to use.
	/// </summary>
	/// <value>The <see cref="BaseInput.AdditionalData"/> of the request. Empty by default.</value>
	public IReadOnlyDictionary<string, object> AdditionalData { get; init; } = new Dictionary<string, object>();
}
