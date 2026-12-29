// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Xml.Linq;

using GoldBull.NetTiller.Core.Operations;
using GoldBull.NetTiller.Testing;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Answers the requests of a session from a recording instead of a device. A request is shaped as the recorder shapes it and redacted as a transcript redacts it; the message id, which each session counts for itself, is not compared.
/// </summary>
internal sealed class NetConfReplayExchange(ReplayMessageTransport replay, Func<XElement, string> operationOf) : INetConfExchange
{
	internal static IPayloadMatcher Matcher { get; } = new WithoutMessageId();

	public async Task<byte[]> SendAsync(ReadOnlyMemory<byte> request, CancellationToken cancellationToken = default)
	{
		XElement rpc = XElement.Parse(Encoding.UTF8.GetString(request.Span));
		string operation = operationOf(rpc);
		PayloadRedactionContext context = new(NetConfOptions.PROTOCOL_KEY, operation, IsRequest: true);
		OperationPayload asked = new NameBasedPayloadRedactor(new PayloadRedactionOptions(), SecretMasker.Empty)
			.Redact(NetConfTranscriptRecorder.Shape(request, new HashSet<string>(StringComparer.Ordinal), int.MaxValue), context);
		OperationPayload reply = await replay.ReplyAsync(operation, correlation: null, asked, cancellationToken).ConfigureAwait(false);

		XElement answer = XElement.Parse(reply.Content);
		answer.SetAttributeValue("message-id", (string?)rpc.Attribute("message-id"));
		return Encoding.UTF8.GetBytes(answer.ToString(SaveOptions.DisableFormatting));
	}

	private sealed class WithoutMessageId : IPayloadMatcher
	{
		private readonly CanonicalPayloadMatcher _canonical = new();

		public bool Matches(OperationPayload recorded, OperationPayload actual) => _canonical.Matches(Strip(recorded), Strip(actual));

		private static OperationPayload Strip(OperationPayload payload)
		{
			XElement element = XElement.Parse(payload.Content);
			element.Attribute("message-id")?.Remove();
			return new(PayloadFormat.Xml, element.ToString(SaveOptions.DisableFormatting));
		}
	}
}
