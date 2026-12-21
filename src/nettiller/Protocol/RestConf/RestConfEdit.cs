// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// One edit of a YANG Patch.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 8072 sections 2.4 and 2.5.</para>
/// </remarks>
public sealed record RestConfEdit
{
	/// <summary>Gets the identifier of the edit, unique in the patch.</summary>
	/// <value>The <c>edit-id</c>.</value>
	public required string EditId { get; init; }

	/// <summary>Gets what the edit does.</summary>
	/// <value>The <c>operation</c>.</value>
	public required RestConfEditOperation Operation { get; init; }

	/// <summary>Gets the data node the edit applies to, relative to the resource of the request.</summary>
	/// <value>The <c>target</c>; <c>/</c> is the resource itself.</value>
	public required string Target { get; init; }

	/// <summary>Gets the entry that <see cref="Where"/> refers to.</summary>
	/// <value>The <c>point</c>.</value>
	public string? Point { get; init; }

	/// <summary>Gets where an inserted or moved entry goes.</summary>
	/// <value>The <c>where</c> member.</value>
	public RestConfInsertPosition? Where { get; init; }

	/// <summary>Gets the data of the edit, for a create, insert, merge or replace.</summary>
	/// <value>The <c>value</c>.</value>
	public RestConfPayload? Value { get; init; }
}
