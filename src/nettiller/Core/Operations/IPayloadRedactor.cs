// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// Removes the secrets of a payload before it is recorded.
/// </summary>
/// <remarks>
/// <para>
/// A protocol package that knows more than names, for example the paths of its secrets, registers its own implementation as an <see cref="IPayloadRedactor"/> in the container. The services are asked in the order of
/// registration and the first whose <see cref="Handles"/> returns <see langword="true"/> is used; <see cref="NameBasedPayloadRedactor"/> handles every protocol and is used when no other does, so it comes last.
/// The operation runner asks once for each lease it opens, before anything is claimed or connected, so an exception of <see cref="Handles"/> fails the call.
/// </para>
/// <para>An implementation must not return the input when it cannot redact it: it returns <see cref="OperationPayload.Withheld"/>. It is called from any thread.</para>
/// </remarks>
[Experimental("GBNP0003", Message = "Payload redaction is experimental: it has no protocol package yet and may change in a minor release.")]
public interface IPayloadRedactor
{
	/// <summary>Determines whether this redactor serves a protocol.</summary>
	/// <param name="protocol">The key of the protocol.</param>
	/// <returns><see langword="true"/> unless an implementation says otherwise.</returns>
	[SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "The name says what a redactor does for a protocol; only Visual Basic reserves the word.")]
	bool Handles(string protocol) => true;

	/// <summary>Returns the form of a payload that may be recorded.</summary>
	/// <param name="payload">The raw payload.</param>
	/// <param name="context">The protocol, the operation and the direction.</param>
	/// <returns>The redacted payload, or <see cref="OperationPayload.Withheld"/>.</returns>
	OperationPayload Redact(OperationPayload payload, PayloadRedactionContext context);
}
