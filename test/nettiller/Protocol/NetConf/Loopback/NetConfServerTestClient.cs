// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary>
/// The other end of a session in the tests of the server. It frames messages by hand, so that the server is judged by the text of RFC 6242 section 4 and not by its own codec.
/// </summary>
internal sealed class NetConfServerTestClient : IAsyncDisposable
{
	private const string MARKER = "]]>]]>";

	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(10);

	private readonly InMemoryChannelPair _pair;

	private readonly Task _serving;

	private readonly List<byte> _pending = [];

	private int _id;

	private NetConfServerTestClient(NetConfLoopbackServer server)
	{
		_pair = new InMemoryChannelPair(DeviceChannelKind.Service, faults: server.ChannelFaults);
		_serving = server.ServeAsync(_pair.ServerStream, CancellationToken.None);
	}

	public bool Chunked { get; private set; }

	public XElement ServerHello { get; private set; } = new("none");

	public uint SessionId => uint.Parse(ServerHello.Element(Base + "session-id")!.Value, CultureInfo.InvariantCulture);

	public static XNamespace Base => "urn:ietf:params:xml:ns:netconf:base:1.0";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>Opens a session and exchanges hellos with the base versions given.</summary>
	public static async Task<NetConfServerTestClient> OpenAsync(NetConfLoopbackServer server, params string[] bases)
	{
		NetConfServerTestClient client = new(server);
		client.ServerHello = XElement.Parse(await client.ReadAsync());
		string[] offered = bases.Length == 0 ? ["1.0", "1.1"] : bases;
		await client.SendRawAsync("<hello xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><capabilities>"
			+ string.Concat(offered.Select(static version => $"<capability>urn:ietf:params:netconf:base:{version}</capability>"))
			+ "</capabilities></hello>" + MARKER);
		client.Chunked = offered.Contains("1.1") && client.ServerHello.Descendants(Base + "capability").Any(static capability => capability.Value == "urn:ietf:params:netconf:base:1.1");
		return client;
	}

	public async Task SendRawAsync(string text) => await _pair.Channel.Stream.WriteAsync(Encoding.UTF8.GetBytes(text), Token);

	public Task SendAsync(string message) => SendRawAsync(Chunked ? $"\n#{Encoding.UTF8.GetByteCount(message)}\n{message}\n##\n" : message + MARKER);

	/// <summary>Sends an rpc and returns its message-id.</summary>
	public async Task<string> SendRpcAsync(string operation)
	{
		string id = (++_id).ToString(CultureInfo.InvariantCulture);
		await SendAsync($"<rpc message-id=\"{id}\" xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\" xmlns:nc=\"urn:ietf:params:xml:ns:netconf:base:1.0\">{operation}</rpc>");
		return id;
	}

	/// <summary>Sends an rpc and returns the reply.</summary>
	public async Task<XElement> RpcAsync(string operation)
	{
		_ = await SendRpcAsync(operation);
		return XElement.Parse(await ReadAsync());
	}

	/// <summary>Reads one message in the framing of the session.</summary>
	public async Task<string> ReadAsync()
	{
		string end = Chunked ? "\n##\n" : MARKER;
		byte[] buffer = new byte[4096];
		while (true)
		{
			string held = Encoding.UTF8.GetString([.. _pending]);
			int at = held.IndexOf(end, StringComparison.Ordinal);
			if (at >= 0)
			{
				string message = held[..at];
				_pending.RemoveRange(0, Encoding.UTF8.GetByteCount(message) + end.Length);
				return Chunked ? message[(message.IndexOf('\n', 2) + 1)..] : message;
			}

			int read = await ReadRawAsync(buffer);
			if (read == 0)
			{
				throw new EndOfStreamException("The server closed the stream.");
			}

			_pending.AddRange(buffer.AsSpan(0, read));
		}
	}

	public async Task<int> ReadRawAsync(byte[] buffer) => await _pair.Channel.Stream.ReadAsync(buffer, Token).AsTask().WaitAsync(_bound, Token);

	public async Task<bool> IsClosedAsync() => _pending.Count == 0 && await ReadRawAsync(new byte[1]) == 0;

	public async ValueTask DisposeAsync()
	{
		await _pair.DisposeAsync();
		await _serving.WaitAsync(_bound);
	}
}
