// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Xml;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <content>The <c>hello</c> exchange that opens a session.</content>
internal sealed partial class NetConfSession
{
	// Base 1.1 is mandatory to offer (RFC 6241 section 8.1); 1.0 reaches a server that has nothing newer.
	private static readonly string[] _clientCapabilities = [NetConfCapabilityUri.BASE_11, NetConfCapabilityUri.BASE_10];

	/// <summary>Opens a session: sends the <c>hello</c>, reads that of the server and settles the framing.</summary>
	/// <param name="stream">The duplex stream of a connector. The session owns it from here on, also when the call fails.</param>
	/// <param name="options">The limits of the credential domain.</param>
	/// <param name="timeProvider">The clock of <see cref="NetConfOptions.HelloTimeout"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the open session.</returns>
	/// <exception cref="DeviceConnectTimeoutException">No <c>hello</c> was exchanged in time.</exception>
	/// <exception cref="DeviceConnectionException">The stream failed or ended.</exception>
	/// <exception cref="DeviceUnsupportedException">The server speaks no base version that the client speaks.</exception>
	/// <exception cref="DeviceProtocolException">The <c>hello</c> of the server breaks the protocol or a limit.</exception>
	internal static async Task<NetConfSession> OpenAsync(Stream stream, NetConfOptions options, TimeProvider timeProvider, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(stream);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(timeProvider);

		bool open = false;
		using CancellationTokenSource timeout = new(options.HelloTimeout, timeProvider);
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
		try
		{
			NetConfFrameReader reader = new(stream, options.MaxMessageBytes);
			byte[] hello = await ExchangeAsync(stream, reader, limit.Token).ConfigureAwait(false);
			(uint sessionId, NetConfCapabilities capabilities) = ReadHello(hello, options.MaxMessageBytes);

			// A server has nothing to say before the first request, so data behind its hello, a second hello for one, is not taken for a reply.
			if (reader.HasBufferedContent)
			{
				throw new DeviceProtocolException("The NETCONF server sent data behind its hello.");
			}

			reader.Framing = capabilities.SupportsBase11 ? NetConfFraming.Chunked : NetConfFraming.EndOfMessage;
			(stream as NetConfTlsConnection)?.CompleteOpen();
			open = true;
			return new NetConfSession(stream, reader, sessionId, capabilities, options, timeProvider);
		}
		catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			throw new DeviceConnectTimeoutException("The NETCONF hello exchange did not finish in time.");
		}
		catch (DeviceOutputLimitExceededException)
		{
			throw new DeviceProtocolException("The hello of the NETCONF server is longer than the message limit.");
		}
		catch (Exception ex) when (ex is IOException or ObjectDisposedException)
		{
			throw new DeviceConnectionException("The NETCONF stream failed during the hello exchange.");
		}
		finally
		{
			if (!open)
			{
				await stream.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	// Neither peer waits for the other (RFC 6241 section 8.1), so the write and the read run side by side; a peer that does not read holds neither up. Both ends of the exchange are in end-of-message framing.
	private static async Task<byte[]> ExchangeAsync(Stream stream, NetConfFrameReader reader, CancellationToken cancellationToken)
	{
		Task write = NetConfFrameWriter.WriteAsync(stream, NetConfXmlWriterFactory.Hello(_clientCapabilities), NetConfFraming.EndOfMessage, cancellationToken).AsTask();
		Task<byte[]?> read = reader.ReadMessageAsync(cancellationToken).AsTask();

		// The first of the two to fail ends the exchange; the other one ends when the stream is disposed.
		Task first = await Task.WhenAny(write, read).WaitAsync(cancellationToken).ConfigureAwait(false);

		// A server that refuses the client closes: the write then fails with a broken pipe, while the read holds the alert that says why. The read's failure is the one reported.
		if (write.IsFaulted && !read.IsFaulted)
		{
			await ((Task)read).WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}

		if (read.IsFaulted)
		{
			_ = await read.ConfigureAwait(false);
		}

		await first.ConfigureAwait(false);
		await write.WaitAsync(cancellationToken).ConfigureAwait(false);
		return await read.WaitAsync(cancellationToken).ConfigureAwait(false)
			?? throw new DeviceConnectionException("The NETCONF server closed the stream before its hello.");
	}

	private static (uint SessionId, NetConfCapabilities Capabilities) ReadHello(byte[] message, int maxBytes)
	{
		(List<string> uris, List<string> sessionIds) = NetConfXml.Read(message, maxBytes, ParseHello);

		if (sessionIds is not [var text] || !uint.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out uint sessionId) || sessionId == 0)
		{
			throw new DeviceProtocolException("The hello of the NETCONF server holds no single valid session id.");
		}

		NetConfCapabilities capabilities = NetConfCapabilities.From(uris, sessionId);
		if (!capabilities.SupportsBase11 && !capabilities.Has(NetConfCapabilityUri.BASE_10))
		{
			throw uris.Any(static uri => uri.Trim().StartsWith(NetConfCapabilityUri.BASE_PREFIX, StringComparison.Ordinal))
				? new DeviceUnsupportedException("The NETCONF server speaks neither base 1.0 nor base 1.1.")
				: new DeviceProtocolException("The hello of the NETCONF server holds no base capability.");
		}

		return (sessionId, capabilities);
	}

	// Forward only: the capability URIs and every session id; what else a hello holds is ignored (RFC 6241 section 8.1).
	private static (List<string> Uris, List<string> SessionIds) ParseHello(XmlReader reader)
	{
		if (reader.MoveToContent() != XmlNodeType.Element || !Is(reader, "hello"))
		{
			throw new DeviceProtocolException("The first message of the NETCONF server is no hello.");
		}

		List<string> uris = [];
		List<string> sessionIds = [];
		bool inCapabilities = false;
		_ = reader.Read();
		while (!reader.EOF)
		{
			if (reader.NodeType == XmlNodeType.Element)
			{
				if (reader.Depth == 1)
				{
					inCapabilities = Is(reader, "capabilities");
					if (Is(reader, "session-id"))
					{
						sessionIds.Add(reader.ReadElementContentAsString());
						continue;
					}
				}
				else if (reader.Depth == 2 && inCapabilities && Is(reader, "capability"))
				{
					uris.Add(reader.ReadElementContentAsString());
					continue;
				}
			}

			_ = reader.Read();
		}

		return (uris, sessionIds);
	}

	private static bool Is(XmlReader reader, string name) => reader.LocalName == name && reader.NamespaceURI == NetConfNamespaces.BASE;
}
