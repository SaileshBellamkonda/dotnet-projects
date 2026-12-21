// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The outcome of one edit of a YANG Patch.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 8072 section 2.3.</para>
/// </remarks>
public sealed record RestConfEditStatus
{
	/// <summary>Gets the identifier of the edit.</summary>
	/// <value>The <c>edit-id</c>.</value>
	public required string EditId { get; init; }

	/// <summary>Gets a value indicating whether the device reported the edit as done.</summary>
	/// <value><see langword="true"/> for <c>ok</c>.</value>
	public bool Succeeded { get; init; }

	/// <summary>Gets the error tags of the edit.</summary>
	/// <value>Empty when the edit succeeded.</value>
	public IReadOnlyList<string> ErrorTags { get; init; } = [];
}
