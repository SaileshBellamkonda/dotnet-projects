// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Text;
using System.Xml.Linq;

using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Writes the rpcs and replies of one operation to the transcript of its lease, with the message id as correlation (RFC 6241 section 4.1).
/// </summary>
/// <remarks>
/// <para>
/// The redactor of the protocol and the masker of the call work on what is recorded here, so the leaves and attributes with a redacted name are hidden by Core. What Core cannot know is the persist token of a confirmed commit (RFC 6241
/// section 8.4), which lets whoever holds it confirm or cancel: the content of <c>persist</c> and <c>persist-id</c> is replaced, and so is the token wherever a later message of the session repeats it.
/// </para>
/// <para>
/// A message that cannot be read, or one over the longest text a transcript takes, is recorded as its length only. The first request that a lease records follows an entry with the capability URNs of the hello.
/// </para>
/// </remarks>
internal sealed class NetConfTranscriptRecorder
{
	// The longest body that the redactor of Core takes.
	private const int MAX_SHAPED_BYTES = 1024 * 1024;

	private const string HELLO_CORRELATION = "hello";

	private static readonly AsyncLocal<NetConfTranscriptRecorder?> _current = new();

	private readonly IOperationTranscript _transcript;

	private readonly StrongBox<bool> _helloRecorded;

	private NetConfTranscriptRecorder(IOperationTranscript transcript, StrongBox<bool> helloRecorded)
	{
		_transcript = transcript;
		_helloRecorded = helloRecorded;
	}

	/// <summary>Gets the recorder of the operation that is running in this flow of execution, or <see langword="null"/>.</summary>
	internal static NetConfTranscriptRecorder? Current => _current.Value;

	/// <summary>Records what the sessions used by this flow of execution exchange, until the result is disposed.</summary>
	/// <param name="scope">The scope of the operation.</param>
	/// <param name="helloRecorded">Whether the lease already has the entry of the hello; a lease of one operation needs none of its own.</param>
	/// <returns>What ends the recording.</returns>
	internal static Recording Use(DeviceOperationScope scope, StrongBox<bool>? helloRecorded = null)
	{
		NetConfTranscriptRecorder? previous = _current.Value;
		_current.Value = scope.Transcript.IsRecording ? new(scope.Transcript, helloRecorded ?? new StrongBox<bool>()) : null;
		return new Recording(previous);
	}

	/// <summary>Makes the form of a message that may be handed to the transcript, without the persist tokens.</summary>
	/// <param name="message">The message.</param>
	/// <param name="tokens">The tokens of the session; those that the message holds are added.</param>
	/// <param name="maxBytes">The longest message that is read.</param>
	/// <returns>The XML, or the length of the message when it cannot be read.</returns>
	internal static OperationPayload Shape(ReadOnlyMemory<byte> message, ISet<string> tokens, int maxBytes)
	{
		if (message.Length > MAX_SHAPED_BYTES)
		{
			return OperationPayload.Withheld(message.Length);
		}

		XDocument document;
		try
		{
			document = NetConfXml.Read(message, maxBytes, static reader => XDocument.Load(reader, LoadOptions.PreserveWhitespace));
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			// The exception is dropped: its message can quote the body.
			return OperationPayload.Withheld(message.Length);
		}

		Mask(document.Root!, tokens);
		return new OperationPayload(PayloadFormat.Xml, document.Root!.ToString(SaveOptions.DisableFormatting));
	}

	internal void Request(string messageId, ReadOnlyMemory<byte> request, NetConfCapabilities capabilities, ISet<string> tokens, int maxBytes)
	{
		if (!_helloRecorded.Value)
		{
			_transcript.Record(TranscriptDirection.Read, Hello(capabilities), HELLO_CORRELATION);
			_helloRecorded.Value = true;
		}

		_transcript.Record(TranscriptDirection.Write, Shape(request, tokens, maxBytes), messageId);
	}

	internal void Reply(string messageId, ReadOnlyMemory<byte> reply, ISet<string> tokens, int maxBytes) =>
		_transcript.Record(TranscriptDirection.Read, Shape(reply, tokens, maxBytes), messageId);

	/// <summary>Records that a request got no reply. A transcript that cannot be kept does not replace the failure of the request.</summary>
	/// <param name="messageId">The correlation.</param>
	/// <param name="kind">The kind of the failure.</param>
	internal void Failed(string messageId, NetTillerFailureKind kind)
	{
		try
		{
			_transcript.RecordError(messageId, kind);
		}
		catch (NetTillerException ex)
		{
			_ = ex;
		}
	}

	// The capability URIs without their parameters; nothing else of the hello.
	private static OperationPayload Hello(NetConfCapabilities capabilities)
	{
		XNamespace space = NetConfNamespaces.BASE;
		XElement hello = new(
			space + "hello",
			new XElement(
				space + "capabilities",
				capabilities.Capabilities.Select(static uri => uri.Split('?')[0].Trim()).Distinct(StringComparer.Ordinal).Select(uri => new XElement(space + "capability", uri))));
		return new OperationPayload(PayloadFormat.Xml, hello.ToString(SaveOptions.DisableFormatting));
	}

	// Comments and processing instructions are removed and adjacent text joined first, so that none of them can split a token.
	private static void Mask(XElement root, ISet<string> tokens)
	{
		root.DescendantNodes().Where(static node => node is XComment or XProcessingInstruction).ToList().ForEach(static node => node.Remove());

		foreach (XElement element in root.DescendantsAndSelf().ToList())
		{
			foreach (XText first in element.Nodes().OfType<XText>().Where(static text => text.PreviousNode is not XText).ToList())
			{
				StringBuilder joined = new(first.Value);
				while (first.NextNode is XText next)
				{
					_ = joined.Append(next.Value);
					next.Remove();
				}

				first.ReplaceWith(new XText(joined.ToString()));
			}

			if (element.Name.NamespaceName == NetConfNamespaces.BASE && element.Name.LocalName is "persist" or "persist-id" && element.Value.Trim() is { Length: > 0 } token)
			{
				_ = tokens.Add(token);
				element.Value = SecretMasker.MASK;
			}
		}

		if (tokens.Count == 0)
		{
			return;
		}

		foreach (XText text in root.DescendantNodes().OfType<XText>())
		{
			text.Value = Hide(text.Value, tokens);
		}

		foreach (XAttribute attribute in root.DescendantsAndSelf().Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration))
		{
			attribute.Value = Hide(attribute.Value, tokens);
		}
	}

	private static string Hide(string value, ISet<string> tokens) =>
		tokens.Aggregate(value, static (current, token) => current.Replace(token, SecretMasker.MASK, StringComparison.Ordinal));

	/// <summary>Gives the flow of execution its earlier recorder back.</summary>
	/// <param name="previous">The earlier recorder.</param>
	internal readonly struct Recording(NetConfTranscriptRecorder? previous) : IDisposable
	{
		public void Dispose() => _current.Value = previous;
	}
}
