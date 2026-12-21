// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The YANG data of a RESTCONF message, as text in one encoding.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 8040 section 5.2.</para>
/// <para>The content can hold secrets of the device, so the text of the record does not show it. The client bounds the content it returns by <see cref="RestConfOptions.MaxResponseBytes"/>.</para>
/// </remarks>
public sealed record RestConfPayload
{
	/// <summary>Gets the encoding of <see cref="Content"/>.</summary>
	/// <value>JSON or XML.</value>
	public required RestConfEncoding Encoding { get; init; }

	/// <summary>Gets the data.</summary>
	/// <value>A JSON or XML document.</value>
	public required string Content { get; init; }

	/// <summary>Returns the encoding and the length of the payload, never its content.</summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"RestConfPayload {{ Encoding = {Encoding}, Length = {Content?.Length ?? 0} }}");
}
