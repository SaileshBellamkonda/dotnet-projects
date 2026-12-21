// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.NetTiller.Core.Operations;
using GoldBull.NetTiller.Testing;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// An exchange that answers from a recorded transcript instead of a device: the stand-in for the HTTP exchange of a client under test. A request is written the way the recorder writes it, handed to
/// <see cref="ReplayMessageTransport"/> under the operation that the test names for it, and the recorded answer is read back into a message.
/// </summary>
/// <remarks>
/// The exchange does not know which operation of the client a request belongs to, because the operation is what the runner states, so the test gives a function that tells it. The recorder is the one
/// that writes the text of a request in a recording, so the text that is asked for is the text that was kept.
/// </remarks>
/// <param name="replay">The recording.</param>
/// <param name="recorder">Writes the text of a request as a recording holds it.</param>
/// <param name="operationOf">Tells the operation that a request belongs to.</param>
/// <param name="authentication">What authenticates the requests; it is disposed with the exchange.</param>
internal sealed class RestConfReplayExchange(ReplayMessageTransport replay, RestConfTranscriptRecorder recorder, Func<RestConfMessage, string> operationOf, IDisposable authentication) : IRestConfExchange
{
	/// <inheritdoc/>
	public async Task<RestConfMessage> SendAsync(RestConfMessage request, CancellationToken cancellationToken)
	{
		OperationPayload asked = recorder.RequestPayload(request.Method!, request.Address!.PathAndQuery, request.Headers, request.Body);
		OperationPayload reply = await replay.ReplyAsync(operationOf(request), correlation: null, asked, cancellationToken).ConfigureAwait(false);
		return Parse(reply.Content);
	}

	/// <inheritdoc/>
	public void Dispose() => authentication.Dispose();

	/// <summary>Reads the text of a recorded answer: a status line, the headers, an empty line and the body.</summary>
	/// <param name="text">The recorded text.</param>
	/// <returns>The answer.</returns>
	internal static RestConfMessage Parse(string text)
	{
		int split = text.IndexOf("\n\n", StringComparison.Ordinal);
		string head = split < 0 ? text : text[..split];
		string[] lines = head.Split('\n');
		Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase);
		foreach (string line in lines.Skip(1))
		{
			int colon = line.IndexOf(": ", StringComparison.Ordinal);
			headers[line[..colon]] = line[(colon + 2)..];
		}

		return new()
		{
			StatusCode = int.Parse(lines[0]["HTTP ".Length..], System.Globalization.CultureInfo.InvariantCulture),
			Headers = headers,
			Body = split < 0 ? ReadOnlyMemory<byte>.Empty : Encoding.UTF8.GetBytes(text[(split + 2)..]),
		};
	}
}
