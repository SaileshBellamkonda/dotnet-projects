// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The answer to a RESTCONF call.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 8040 sections 3.5 and 4, and RFC 8072 section 2.3.</para>
/// </remarks>
public sealed record RestConfResponse
{
	/// <summary>Gets the HTTP status code.</summary>
	/// <value>Zero when nothing was sent.</value>
	public int StatusCode { get; init; }

	/// <summary>Gets a value indicating whether the resource exists.</summary>
	/// <value><see langword="false"/> when a read found no such resource.</value>
	public bool Found { get; init; }

	/// <summary>Gets the entity tag of the resource.</summary>
	/// <value>The <c>ETag</c>, or <see langword="null"/> when the device sent none.</value>
	public string? ETag { get; init; }

	/// <summary>Gets when the resource last changed.</summary>
	/// <value>The <c>Last-Modified</c> time, or <see langword="null"/> when the device sent none.</value>
	public DateTimeOffset? LastModified { get; init; }

	/// <summary>Gets the address of a created resource.</summary>
	/// <value>The <c>Location</c> header as text; it is never followed.</value>
	public string? Location { get; init; }

	/// <summary>Gets the data of the answer.</summary>
	/// <value><see langword="null"/> when there is none.</value>
	public RestConfPayload? Payload { get; init; }

	/// <summary>Gets a value indicating whether <see cref="Payload"/> was cut.</summary>
	/// <value><see langword="true"/> when the payload is not whole.</value>
	public bool Truncated { get; init; }

	/// <summary>Gets what a dry run would send.</summary>
	/// <value><see langword="null"/> for a call that was not a dry run.</value>
	public string? PlannedText { get; init; }

	/// <summary>Gets the outcome of the edits of a YANG Patch.</summary>
	/// <value>Empty for every other call, and when the device reported none.</value>
	public IReadOnlyList<RestConfEditStatus> EditStatuses { get; init; } = [];

	/// <summary>Returns the status and the sizes of the answer, never the planned text, which holds what would be sent.</summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture,
		$"RestConfResponse {{ StatusCode = {StatusCode}, Found = {Found}, Truncated = {Truncated}, PlannedTextLength = {PlannedText?.Length ?? 0}, EditStatuses = {EditStatuses.Count}, Payload = {Payload} }}");
}
