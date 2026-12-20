// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo;

/// <summary>
/// One message of the <c>RETURN</c> parameter of a BAPI (<c>BAPIRET2</c> or <c>BAPIRETURN</c>).
/// </summary>
public sealed record BapiMessage
{
	/// <summary>Gets the message type: <c>S</c>, <c>I</c>, <c>W</c>, <c>E</c> or <c>A</c>.</summary>
	/// <value>The <c>TYPE</c> field.</value>
	public required string MessageType { get; init; }

	/// <summary>Gets the message class.</summary>
	/// <value>The <c>ID</c> field, or an empty string when the structure has none.</value>
	public string Id { get; init; } = string.Empty;

	/// <summary>Gets the message number.</summary>
	/// <value>The <c>NUMBER</c> field, the <c>CODE</c> field of <c>BAPIRETURN</c>, or an empty string.</value>
	public string Number { get; init; } = string.Empty;

	/// <summary>Gets the message text.</summary>
	/// <value>The <c>MESSAGE</c> field.</value>
	public string Message { get; init; } = string.Empty;

	/// <summary>Gets a value indicating whether the message says that the BAPI failed.</summary>
	/// <value><see langword="true"/> for an error (<c>E</c>) or an abort (<c>A</c>).</value>
	public bool IsError => MessageType is "E" or "A";
}
