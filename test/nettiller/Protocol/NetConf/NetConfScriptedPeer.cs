// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// A base 1.0 peer that answers each request with the text a test gives it, so that replies which the loopback server cannot make are sent.
/// </summary>
internal sealed class NetConfScriptedPeer : IAsyncDisposable
{
	private const string MARKER = "]]>]]>";

	private const string HELLO = "<hello xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><capabilities><capability>urn:ietf:params:netconf:base:1.0</capability></capabilities><session-id>4</session-id></hello>";

	private readonly InMemoryChannelPair _pair = new(DeviceChannelKind.Service);

	private readonly Task _serving;

	private NetConfScriptedPeer(Func<string, string?> reply) => _serving = ServeAsync(reply);

	/// <summary>Opens a session with a peer whose reply to a request with an id is <paramref name="reply"/> of that id; <see langword="null"/> for silence.</summary>
	public static async Task<(NetConfScriptedPeer Peer, NetConfSession Session)> OpenAsync(Func<string, string?> reply, NetConfOptions? options = null, TimeProvider? time = null)
	{
		NetConfScriptedPeer peer = new(reply);
		return (peer, await NetConfSession.OpenAsync(peer._pair.Channel.Stream, options ?? new(), time ?? TimeProvider.System, TestContext.Current.CancellationToken));
	}

	public static string Reply(string id, string content) => $"<rpc-reply message-id=\"{id}\" xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\">{content}</rpc-reply>";

	public async ValueTask DisposeAsync()
	{
		await _pair.DisposeAsync();
		await _serving;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The peer ends with its stream; the test sees the client's side.")]
	private async Task ServeAsync(Func<string, string?> reply)
	{
		try
		{
			await SendAsync(HELLO);
			StringBuilder held = new();
			byte[] buffer = new byte[4096];
			bool hello = true;
			int read;
			while ((read = await _pair.ServerStream.ReadAsync(buffer)) > 0)
			{
				_ = held.Append(Encoding.UTF8.GetString(buffer, 0, read));
				int at;
				while ((at = held.ToString().IndexOf(MARKER, StringComparison.Ordinal)) >= 0)
				{
					string message = held.ToString(0, at);
					_ = held.Remove(0, at + MARKER.Length);
					if (!hello && reply(XElement.Parse(message).Attribute("message-id")!.Value) is { } answer)
					{
						await SendAsync(answer);
					}

					hello = false;
				}
			}
		}
		catch (Exception ex)
		{
			_ = ex;
		}
	}

	private async Task SendAsync(string message) => await _pair.ServerStream.WriteAsync(Encoding.UTF8.GetBytes(message + MARKER));
}
