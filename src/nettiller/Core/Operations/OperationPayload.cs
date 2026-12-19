// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// The body of a request or a reply of a device operation, in the text form that the protocol package produced.
/// </summary>
/// <remarks>
/// <para>A payload that reaches a transcript sink has always been redacted: a redactor takes the raw payload and returns the one that may be recorded.</para>
/// <para>A binary message is given as text (for example the JSON form of a protocol buffer message), never as base64 of the wire bytes, because redaction works on the structure.</para>
/// <para><see cref="ToString"/> leaves the content out, because a payload can be printed before it is redacted.</para>
/// </remarks>
/// <param name="Format">The format of <paramref name="Content"/>.</param>
/// <param name="Content">The text of the payload.</param>
[Experimental("GBNP0003", Message = "Payload redaction is experimental: it has no protocol package yet and may change in a minor release.")]
public sealed record OperationPayload(PayloadFormat Format, string Content)
{
	/// <summary>
	/// Gets a value indicating whether the body was withheld: <see cref="Content"/> is a fixed text, and a recorder keeps the envelope only.
	/// </summary>
	public bool IsWithheld { get; private init; }

	/// <summary>
	/// Creates the payload that stands for a body that could not be redacted. A redactor returns it instead of its input.
	/// </summary>
	/// <param name="byteLength">The length of the body in UTF-8 bytes.</param>
	/// <returns>A <see cref="PayloadFormat.Text"/> payload that says only how long the body was.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="byteLength"/> is negative.</exception>
	public static OperationPayload Withheld(long byteLength)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(byteLength);

		return new OperationPayload(PayloadFormat.Text, string.Create(CultureInfo.InvariantCulture, $"[payload withheld: {byteLength} bytes]")) { IsWithheld = true };
	}

	/// <summary>Returns the format and the length of the payload, never its content.</summary>
	/// <returns>A text that is safe to print.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"OperationPayload {{ Format = {Format}, Length = {Content?.Length ?? 0}, IsWithheld = {IsWithheld} }}");
}
