// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary>What the fixture does instead of, or after, a normal session.</summary>
internal enum NetConfTlsBehaviour
{
	Serve = 0,

	// No TLS: the bytes of the client are read and nothing is answered but clear text.
	PlainText,

	// The TCP connection is accepted and the handshake is never answered.
	StallHandshake,
	CloseAfterHandshake,
	GarbageAfterHandshake,

	// A hello that never ends.
	HelloFlood,
}

/// <summary>What the server saw of one connection.</summary>
internal sealed class NetConfTlsConnectionRecord
{
	public string? ClientCertificate { get; set; }

	public SslProtocols Protocol { get; set; }

	// The application bytes of the client, decrypted.
	public StringBuilder Received { get; } = new();

	// The bytes that arrived on the socket after the last application byte: a close_notify is such a record.
	public long TrailingBytes { get; set; }

	public Exception? Failure { get; set; }

	public TaskCompletionSource Ended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

/// <summary>
/// A TLS listener on a free port of the loopback (RFC 7589 section 2: the server asks for a certificate) that serves <see cref="NetConfLoopbackServer"/> on the decrypted stream. Every wait is bounded.
/// </summary>
internal sealed class NetConfTlsLoopbackFixture : IAsyncDisposable
{
	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(30);

	private readonly TcpListener _listener;

	private readonly CancellationTokenSource _stop = new(TimeSpan.FromMinutes(5));

	private readonly ConcurrentQueue<NetConfTlsConnectionRecord> _records = new();

	private readonly ConcurrentQueue<Task> _serving = new();

	private readonly Task _accepting;

	internal NetConfTlsLoopbackFixture(X509Certificate2 certificate, IPAddress? address = null, params string[] capabilities)
	{
		Certificate = certificate;
		Server = new(TimeProvider.System, capabilities);
		_listener = new TcpListener(address ?? IPAddress.Loopback, 0);
		_listener.Start();
		Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
		_accepting = AcceptAsync();
	}

	internal int Port { get; }

	internal NetConfLoopbackServer Server { get; }

	internal X509Certificate2 Certificate { get; }

	internal X509Certificate2Collection Intermediates { get; } = [];

	internal NetConfTlsBehaviour Behaviour { get; init; }

	internal bool RequireClientCertificate { get; init; } = true;

	// Which certificate of a client is accepted; every one by default.
	internal Func<X509Certificate2, bool> AcceptsClient { get; init; } = static _ => true;

	internal SslProtocols Protocols { get; init; } = SslProtocols.None;

	// Names that the certificate request offers as acceptable issuers.
	internal X509Certificate2Collection? AcceptableIssuers { get; init; }

	internal IReadOnlyList<NetConfTlsConnectionRecord> Connections => [.. _records];

	/// <summary>Waits for the connection of the index to end.</summary>
	/// <param name="index">The index, from 0.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the record.</returns>
	internal async Task<NetConfTlsConnectionRecord> EndedAsync(int index = 0, CancellationToken cancellationToken = default)
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(_bound);
		while (_records.Count <= index)
		{
			await Task.Delay(10, limit.Token).ConfigureAwait(false);
		}

		NetConfTlsConnectionRecord record = _records.ElementAt(index);
		await record.Ended.Task.WaitAsync(limit.Token).ConfigureAwait(false);
		return record;
	}

	public async ValueTask DisposeAsync()
	{
		await _stop.CancelAsync().ConfigureAwait(false);
		_listener.Stop();
		await _accepting.WaitAsync(_bound).ConfigureAwait(false);
		await Task.WhenAll(_serving).WaitAsync(_bound).ConfigureAwait(false);
		_listener.Dispose();
		_stop.Dispose();
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The serving task owns and disposes the client.")]
	private async Task AcceptAsync()
	{
		try
		{
			while (true)
			{
				TcpClient client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
				NetConfTlsConnectionRecord record = new();
				_records.Enqueue(record);
				_serving.Enqueue(ServeAsync(client, record));
			}
		}
		catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException or InvalidOperationException)
		{
			// The fixture stops.
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposing the client closes the stream that is wrapped.")]
	private async Task ServeAsync(TcpClient client, NetConfTlsConnectionRecord record)
	{
		try
		{
			using (client)
			{
				CountingStream raw = new(client.GetStream());
				switch (Behaviour)
				{
					case NetConfTlsBehaviour.PlainText:
						await raw.WriteAsync("SSH-2.0-not-netconf\r\n"u8.ToArray(), _stop.Token).ConfigureAwait(false);
						await DrainAsync(raw, record).ConfigureAwait(false);
						break;
					case NetConfTlsBehaviour.StallHandshake:
						await DrainAsync(raw, record).ConfigureAwait(false);
						break;
					default:
						await SecuredAsync(raw, record).ConfigureAwait(false);
						break;
				}
			}
		}
		catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException or AuthenticationException or ObjectDisposedException)
		{
			record.Failure = ex;
		}
		finally
		{
			_ = record.Ended.TrySetResult();
		}
	}

	private async Task SecuredAsync(CountingStream raw, NetConfTlsConnectionRecord record)
	{
		using SslStream secured = new(raw, leaveInnerStreamOpen: true);
		await secured.AuthenticateAsServerAsync(Handshake(record), _stop.Token).ConfigureAwait(false);
		record.Protocol = secured.SslProtocol;

		switch (Behaviour)
		{
			case NetConfTlsBehaviour.CloseAfterHandshake:
				break;
			case NetConfTlsBehaviour.GarbageAfterHandshake:
				await secured.WriteAsync("this is not XML]]>]]>"u8.ToArray(), _stop.Token).ConfigureAwait(false);
				await DrainAsync(secured, record).ConfigureAwait(false);
				break;
			case NetConfTlsBehaviour.HelloFlood:
				byte[] flood = Encoding.ASCII.GetBytes("<hello xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><capabilities>" + new string(' ', 64 * 1024));
				while (true)
				{
					await secured.WriteAsync(flood, _stop.Token).ConfigureAwait(false);
				}

			default:
				long beforeLast = 0;
				await using (RecordingStream application = new(secured, record, () => beforeLast = raw.BytesRead))
				{
					await Server.ServeAsync(application, _stop.Token).ConfigureAwait(false);

					// What the client still sends after the server is done is its closure.
					using CancellationTokenSource closing = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
					closing.CancelAfter(TimeSpan.FromSeconds(5));
					await DrainAsync(raw, record: null, closing.Token).ConfigureAwait(false);
				}

				record.TrailingBytes = raw.BytesRead - beforeLast;
				break;
		}
	}

	private SslServerAuthenticationOptions Handshake(NetConfTlsConnectionRecord record)
	{
		SslServerAuthenticationOptions options = new()
		{
			ClientCertificateRequired = RequireClientCertificate,
			EnabledSslProtocols = Protocols,
			RemoteCertificateValidationCallback = (_, certificate, _, _) =>
			{
				if (certificate is not X509Certificate2 presented)
				{
					return !RequireClientCertificate;
				}

				record.ClientCertificate = presented.Thumbprint;
				return AcceptsClient(presented);
			},
		};
		SslCertificateTrust? trust = AcceptableIssuers is null ? null : SslCertificateTrust.CreateForX509Collection(AcceptableIssuers, sendTrustInHandshake: true);
		options.ServerCertificateContext = SslStreamCertificateContext.Create(Certificate, Intermediates, offline: true, trust);
		return options;
	}

	private async Task DrainAsync(Stream stream, NetConfTlsConnectionRecord? record, CancellationToken? cancellationToken = null)
	{
		byte[] buffer = new byte[4096];
		try
		{
			int read;
			while ((read = await stream.ReadAsync(buffer, cancellationToken ?? _stop.Token).ConfigureAwait(false)) > 0)
			{
				_ = record?.Received.Append(Encoding.UTF8.GetString(buffer, 0, read));
			}
		}
		catch (Exception ex) when (ex is OperationCanceledException or IOException or ObjectDisposedException)
		{
			// The peer is gone or the fixture stops.
		}
	}

	private abstract class PassThroughStream(Stream inner) : Stream
	{
		protected Stream Inner { get; } = inner;

		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => true;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override void Flush() => Inner.Flush();

		public override Task FlushAsync(CancellationToken cancellationToken) => Inner.FlushAsync(cancellationToken);

		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		// Only Windows writes synchronously, to send the alert of a refusal. It is dropped: this server refuses by closing without one.
		public override void Write(byte[] buffer, int offset, int count)
		{
		}

		public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => Inner.WriteAsync(buffer, cancellationToken);

		public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => Inner.WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
	}

	private sealed class CountingStream(Stream inner) : PassThroughStream(inner)
	{
		public long BytesRead { get; private set; }

		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			int read = await Inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
			BytesRead += read;
			return read;
		}

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
	}

	// Keeps what the server read, and does not close the TLS stream when the server is done with it.
	private sealed class RecordingStream(Stream inner, NetConfTlsConnectionRecord record, Action received) : PassThroughStream(inner)
	{
		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			int read = await Inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
			if (read > 0)
			{
				_ = record.Received.Append(Encoding.UTF8.GetString(buffer.Span[..read]));
				received();
			}

			return read;
		}
	}
}
