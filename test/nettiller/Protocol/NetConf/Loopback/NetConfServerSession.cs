// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

using static GoldBull.NetTiller.Protocol.NetConf.Loopback.NetConfServerElements;

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary>One session of the server: the hello exchange and then one request after the other (RFC 6241 sections 4, 7 and 8).</summary>
internal sealed class NetConfServerSession(NetConfLoopbackServer server, uint id, Stream stream) : IDisposable
{
	private const string BASE_11 = "urn:ietf:params:netconf:base:1.1";

	private readonly CancellationTokenSource _abort = new();

	private readonly NetConfServerFraming _framing = new(stream);

	private bool _closing;

	private string? _lastId;

	public uint Id { get; } = id;

	/// <summary>Stops the session from outside, as <c>kill-session</c> does.</summary>
	public void Abort()
	{
		_closing = true;
		_abort.Cancel();
	}

	public async Task RunAsync(CancellationToken cancellationToken)
	{
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _abort.Token);
		try
		{
			await HelloAsync(stop.Token).ConfigureAwait(false);
			while (!_closing && await _framing.ReadAsync(stop.Token).ConfigureAwait(false) is { } request)
			{
				await AnswerAsync(request, stop.Token).ConfigureAwait(false);
			}
		}
		catch (Exception ex) when (ex is OperationCanceledException or IOException or ObjectDisposedException or DeviceConnectionException)
		{
			// The session was killed, or the client closed or lost the stream.
			_ = ex;
		}
	}

	public void Dispose() => _abort.Dispose();

	private async Task HelloAsync(CancellationToken cancellationToken)
	{
		IEnumerable<string> offered = server.Faults.Has(NetConfServerFault.HelloWithoutBase11) ? server.Capabilities.Where(static uri => uri != BASE_11) : server.Capabilities;
		XElement hello = new(Base + "hello",
			new XElement(Base + "capabilities", offered.Select(static uri => new XElement(Base + "capability", uri))),
			server.Faults.Has(NetConfServerFault.HelloWithoutSessionId) ? null : new XElement(Base + "session-id", Id));
		await WriteAsync(hello.ToString(SaveOptions.DisableFormatting), chunked: false, cancellationToken).ConfigureAwait(false);

		if (await _framing.ReadAsync(cancellationToken).ConfigureAwait(false) is not { } answer)
		{
			_closing = true;
			return;
		}

		server.Received(Id, answer, request: false);
		_framing.Chunked = offered.Contains(BASE_11) && XElement.Parse(answer).Descendants(Base + "capability").Any(static capability => capability.Value.Trim() == BASE_11);
	}

	private async Task AnswerAsync(string request, CancellationToken cancellationToken)
	{
		server.Received(Id, request, request: true);

		XElement? rpc = null;
		try
		{
			rpc = XElement.Parse(request);
		}
		catch (XmlException)
		{
			// Appendix A: malformed-message is new in base 1.1 and is not sent to a 1.0 peer.
		}

		XElement reply = new(Base + "rpc-reply");
		string? operation = null;
		if (rpc is null)
		{
			reply.Add(Error(_framing.Chunked ? "malformed-message" : "bad-element", "rpc"));
		}
		else
		{
			reply.Add(rpc.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration));
			_lastId = (string?)rpc.Attribute("message-id");
			XElement? element = rpc.Elements().FirstOrDefault();
			operation = element?.Name.LocalName;
			if (_lastId is null)
			{
				reply.Add(Error("missing-attribute", "rpc", info: [new XElement(Base + "bad-attribute", "message-id"), new XElement(Base + "bad-element", "rpc")]));
			}
			else if (element is null)
			{
				reply.Add(Error("missing-element", "rpc", info: new XElement(Base + "bad-element", "rpc")));
			}
			else
			{
				lock (server.Gate)
				{
					reply.Add(server.Faults.Replies.TryGetValue(operation!, out XElement? scripted) ? [new XElement(scripted)] : Execute(element));
				}
			}
		}

		await SendReplyAsync(reply, cancellationToken).ConfigureAwait(false);
		_closing |= operation == "close-session";
	}

	private XElement[] Execute(XElement operation) => operation.Name.LocalName switch
	{
		"get" => server.Datastores.Get(server, operation),
		"get-config" => server.Datastores.GetConfig(server, operation),
		"copy-config" => server.Datastores.Copy(server, Id, operation),
		"delete-config" => server.Datastores.Delete(server, Id, operation),
		"edit-config" => NetConfServerEdit.Edit(server, Id, operation),
		"validate" => NetConfServerEdit.Validate(server, operation),
		"discard-changes" => NetConfServerEdit.Discard(server, Id),
		"lock" => server.Locks.Lock(server, Id, operation),
		"unlock" => server.Locks.Unlock(server, Id, operation),
		"commit" => server.ConfirmedCommit.Commit(Id, operation),
		"cancel-commit" => server.ConfirmedCommit.Cancel(Id, operation),
		"close-session" => [Ok()],
		"kill-session" => Kill(operation),
		_ => [Error("operation-not-supported")],
	};

	// Section 7.9: the own session and one that does not exist are invalid values.
	private XElement[] Kill(XElement operation) =>
		uint.TryParse(Text(operation, "session-id"), NumberStyles.None, CultureInfo.InvariantCulture, out uint other) && other != Id && server.End(other)
			? [Ok()]
			: [Error("invalid-value")];

	private async Task SendReplyAsync(XElement reply, CancellationToken cancellationToken)
	{
		NetConfServerFaults faults = server.Faults;
		if (faults.Take(NetConfServerFault.NoReply))
		{
			return;
		}

		if (faults.Take(NetConfServerFault.WrongMessageId))
		{
			reply.SetAttributeValue("message-id", "wrong-" + _lastId);
		}

		if (faults.Take(NetConfServerFault.MissingMessageId))
		{
			reply.SetAttributeValue("message-id", null);
		}

		if (faults.Take(NetConfServerFault.AnotherSessionReply))
		{
			reply.SetAttributeValue("message-id", server.Log.LastOrDefault(entry => entry.FromClient && entry.Session != Id && entry.Text.Contains("message-id=", StringComparison.Ordinal)) is { } foreign
				? (string?)XElement.Parse(foreign.Text).Attribute("message-id")
				: "0");
		}

		faults.ChangeContent(reply, server.OversizedReplyBytes);

		if (faults.Take(NetConfServerFault.UnsolicitedReply))
		{
			XElement unsolicited = new(Base + "rpc-reply", new XAttribute("message-id", "unsolicited"), Ok());
			await WriteAsync(unsolicited.ToString(SaveOptions.DisableFormatting), _framing.Chunked, cancellationToken).ConfigureAwait(false);
		}

		string text = reply.ToString(SaveOptions.DisableFormatting);
		bool chunked = _framing.Chunked ^ faults.Take(NetConfServerFault.WrongFraming);
		int copies = faults.Take(NetConfServerFault.DuplicateReply) ? 2 : 1;
		for (; copies > 0; copies--)
		{
			await WriteAsync(text, chunked, cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task WriteAsync(string message, bool chunked, CancellationToken cancellationToken)
	{
		byte[] frame = NetConfServerFraming.Encode(message, chunked);
		bool cut = server.Faults.Take(NetConfServerFault.CloseMidReply, onlyReply: message.StartsWith("<rpc-reply", StringComparison.Ordinal));
		if (cut)
		{
			frame = frame[..(frame.Length / 2)];
			_closing = true;
		}

		server.Record(new(Id, FromClient: false, Encoding.UTF8.GetString(frame)));
		if (server.Faults.Take(NetConfServerFault.ByteByByte, onlyReply: message.StartsWith("<rpc-reply", StringComparison.Ordinal)))
		{
			for (int i = 0; i < frame.Length; i++)
			{
				await stream.WriteAsync(frame.AsMemory(i, 1), cancellationToken).ConfigureAwait(false);
			}
		}
		else
		{
			await stream.WriteAsync(frame, cancellationToken).ConfigureAwait(false);
		}
	}
}
