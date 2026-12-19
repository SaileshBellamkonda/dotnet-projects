// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// Records the messages of an operation in the transcript of its lease (<see cref="DeviceOperationScope.Transcript"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>One transcript per lease.</b> A lease that the operation runner opens has one transcript of typed messages (<see cref="TranscriptKind.Rpc"/>) whose identifier is that of the lease, written to every transcript sink of the
/// credential domain, and the files of <see cref="NetTillerOptions.SessionLogDirectory"/> where it is set. Without a sink, nothing is recorded and <see cref="IsRecording"/> is <see langword="false"/>.
/// </para>
/// <para>
/// <b>What is recorded.</b> A payload passes the redactor of the protocol (<see cref="IPayloadRedactor"/>) and is then masked for the secrets of the credential domain and of the credentials of the call, value by value, so a secret
/// that the format escapes is found too. Only the envelope is recorded, the operation, the correlation, the direction and the length of the body in bytes, when the protocol does not set
/// <see cref="DeviceEndpointDescriptor.PayloadRedaction"/> or the body cannot be redacted. A text above 1,048,576 characters is cut, and a sink can cut more. A binary message is given in the text form that the package produces
/// (for example the JSON form of a protocol buffer message), never as base64 of the wire bytes, because redaction works on the structure.
/// </para>
/// <para>
/// <b>Failures.</b> As a command-line session, a lease does not go on without its transcript: when a sink fails or does not answer within <see cref="NetTillerOptions.SessionCloseTimeout"/>, the operation fails with a
/// <see cref="NetTillerException"/> of fixed text, every later call of <see cref="Record"/> or <see cref="RecordError"/> throws it at once, and every later operation on the lease fails with it. A failure while the lease ends is only logged.
/// </para>
/// </remarks>
[Experimental("GBNP0003", Message = "Typed message transcripts are experimental: no protocol package writes them yet and the format may change in a minor release.")]
public interface IOperationTranscript
{
	/// <summary>Gets whether the messages are recorded, so that a package can leave out the work of producing a payload that nothing keeps.</summary>
	/// <value><see langword="true"/> when the lease has a transcript.</value>
	bool IsRecording { get; }

	/// <summary>Records a message that was sent or received.</summary>
	/// <param name="direction"><see cref="TranscriptDirection.Write"/> for a request and <see cref="TranscriptDirection.Read"/> for a reply.</param>
	/// <param name="payload">The body as it was sent or received, before any redaction.</param>
	/// <param name="correlation">What ties a request to its reply, for example a message identifier, or <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="payload"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="direction"/> is not a write or a read.</exception>
	/// <exception cref="NetTillerException">The transcript could not be kept.</exception>
	void Record(TranscriptDirection direction, OperationPayload payload, string? correlation = null);

	/// <summary>Records that a request failed, as its correlation and the kind of the failure.</summary>
	/// <param name="correlation">What ties the failure to its request.</param>
	/// <param name="kind">The kind of the failure.</param>
	/// <exception cref="ArgumentNullException"><paramref name="correlation"/> is <see langword="null"/>.</exception>
	/// <exception cref="NetTillerException">The transcript could not be kept.</exception>
	void RecordError(string correlation, NetTillerFailureKind kind);
}
