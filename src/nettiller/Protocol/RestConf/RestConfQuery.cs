// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The query parameters of a RESTCONF request. A member that is <see langword="null"/> is not sent.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 8040 section 4.8.</para>
/// </remarks>
public sealed record RestConfQuery
{
	/// <summary>Gets which nodes a read returns.</summary>
	/// <value>The <c>content</c> parameter.</value>
	public RestConfContent? Content { get; init; }

	/// <summary>Gets how many levels of the tree a read returns.</summary>
	/// <value>The <c>depth</c> parameter, 1 to 65535; <see langword="null"/> for every level.</value>
	public int? Depth { get; init; }

	/// <summary>Gets the nodes that a read is limited to.</summary>
	/// <value>The <c>fields</c> expression.</value>
	/// <remarks>Its node identifiers have the form of a request URI and are already percent-encoded (RFC 8040 section 3.5.3).</remarks>
	public string? Fields { get; init; }

	/// <summary>Gets how a read reports default values.</summary>
	/// <value>The <c>with-defaults</c> parameter.</value>
	public RestConfDefaultsMode? WithDefaults { get; init; }

	/// <summary>Gets where a created entry of a list that the user orders goes.</summary>
	/// <value>The <c>insert</c> parameter of a <c>POST</c> or <c>PUT</c>.</value>
	public RestConfInsertPosition? Insert { get; init; }

	/// <summary>Gets the entry that <see cref="Insert"/> refers to.</summary>
	/// <value>The <c>point</c> parameter: the path of a list entry below the datastore; used with <see cref="RestConfInsertPosition.Before"/> and <see cref="RestConfInsertPosition.After"/>.</value>
	/// <remarks>The text has the form of a resource path (RFC 8040 section 3.5.3) and is already percent-encoded, for example <c>/ietf-interfaces:interfaces/interface=ge-0%2F0</c>.</remarks>
	public string? Point { get; init; }
}
