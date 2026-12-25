// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

using RawSocket = System.Net.WebSockets.WebSocket;

namespace GoldBull.Ssh.Carriers.WebSocket.Doubles;

/// <summary>
/// A server of one connection that answers the upgrade request as a test wants it, with or without TLS
/// (RFC 6455 section 4.2). The listener of the platform serves no TLS on every system.
/// </summary>
internal sealed class UpgradingServer : IDisposable
{
	private const string KEY_SUFFIX = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";

	private readonly Socket _listener = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
	private readonly List<IDisposable> _owned = [];

	public UpgradingServer()
	{
		_listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
		_listener.Listen();
	}

	public int Port => ((IPEndPoint)_listener.LocalEndPoint!).Port;

	/// <summary>Gets or sets what TLS is served with; <see langword="null"/> serves none.</summary>
	public X509Certificate2? Certificate { get; init; }

	public bool RequireClientCertificate { get; init; }

	/// <summary>Gets the head of the request that was received.</summary>
	public string Request { get; private set; } = string.Empty;

	public Uri Address(string host = "127.0.0.1") =>
		new($"{(Certificate is null ? "ws" : "wss")}://{host}:{Port}/ssh?token=secret-token");

	/// <summary>Takes one connection and its request, and leaves the answer to the caller.</summary>
	[SuppressMessage("Security", "CA5359:Do Not Disable Certificate Validation", Justification = "The test server takes any client certificate; the test reads which one came.")]
	public async Task<Stream> ReadRequestAsync(CancellationToken cancellationToken)
	{
		Socket accepted = await _listener.AcceptAsync(cancellationToken);
		Stream stream = new NetworkStream(accepted, ownsSocket: true);
		_owned.Add(stream);

		if (Certificate is not null)
		{
			SslStream tls = new(stream, leaveInnerStreamOpen: false);
			_owned.Add(tls);
			await tls.AuthenticateAsServerAsync(
				new SslServerAuthenticationOptions
				{
					ServerCertificate = Certificate,
					ClientCertificateRequired = RequireClientCertificate,
					RemoteCertificateValidationCallback = (_, certificate, _, _) => !RequireClientCertificate || certificate is not null,
				},
				cancellationToken);
			stream = tls;
		}

		StringBuilder request = new();
		byte[] octet = new byte[1];

		while (!request.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal) && await stream.ReadAsync(octet, cancellationToken) > 0)
		{
			request.Append((char)octet[0]);
		}

		Request = request.ToString();

		return stream;
	}

	/// <summary>Upgrades the connection, naming the subprotocol when there is one.</summary>
	[SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "RFC 6455 section 4.2.2 derives the accept value with SHA-1.")]
	public async Task<RawSocket> UpgradeAsync(CancellationToken cancellationToken, string? subProtocol = SshWebSocketCarrier.SUB_PROTOCOL)
	{
		Stream stream = await ReadRequestAsync(cancellationToken);
		string key = Request.Split("\r\n").Single(static line => line.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase))
			.Split(':', 2)[1].Trim();
		string accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + KEY_SUFFIX)));
		string chosen = subProtocol is null ? string.Empty : $"Sec-WebSocket-Protocol: {subProtocol}\r\n";

		await AnswerAsync(
			stream,
			$"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n{chosen}\r\n",
			cancellationToken);
		RawSocket socket = WebSocketRelay.Create(stream, isServer: true, subProtocol);
		_owned.Add(socket);

		return socket;
	}

	public static async Task AnswerAsync(Stream stream, string response, CancellationToken cancellationToken)
	{
		await stream.WriteAsync(Encoding.ASCII.GetBytes(response), cancellationToken);
		await stream.FlushAsync(cancellationToken);
	}

	public void Dispose()
	{
		for (int i = _owned.Count - 1; i >= 0; i--)
		{
			_owned[i].Dispose();
		}

		_listener.Dispose();
	}
}
