// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Audit.Syslog.Tests.Doubles;

/// <summary>A transport that keeps what it is sent, can lose messages and can be taken down.</summary>
internal sealed class TransportDouble(Func<int, bool>? drops = null) : ISshSyslogTransport
{
	private int _sent;
	private int _refused;
	private volatile bool _down;

	public ConcurrentQueue<byte[]> Received { get; } = new();

	public bool Down
	{
		get => _down;
		set => _down = value;
	}

	/// <summary>Gets how many sends failed while the collector was down.</summary>
	public int Refused => Volatile.Read(ref _refused);

	public ValueTask SendAsync(ReadOnlyMemory<byte> message, CancellationToken cancellationToken = default)
	{
		if (_down)
		{
			Interlocked.Increment(ref _refused);
			throw new IOException("The collector is gone.");
		}

		if (drops?.Invoke(Interlocked.Increment(ref _sent)) != true)
		{
			Received.Enqueue(message.ToArray());
		}

		return ValueTask.CompletedTask;
	}

	public async Task<SyslogText[]> WaitAsync(int count, CancellationToken cancellationToken)
	{
		while (Received.Count < count)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken);
		}

		return [.. Received.Select(static message => SyslogText.Parse(message))];
	}

	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>Keeps every log record with its identifier.</summary>
internal sealed class LogDouble : ILoggerFactory, ILogger
{
	public ConcurrentQueue<(int Id, string Text)> Records { get; } = new();

	public ILogger CreateLogger(string categoryName) => this;

	public void AddProvider(ILoggerProvider provider)
	{
	}

	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
		Records.Enqueue((eventId.Id, $"{formatter(state, exception)} {exception}"));

	public void Dispose()
	{
	}
}

/// <summary>A connector with no way to anywhere.</summary>
internal sealed class NoRoute : ISshCarrierConnector
{
	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default) =>
		throw new IOException("No route to the collector.");
}

/// <summary>
/// A collector that is slow to finish its handshake: what it writes after it has heard from the client a second time
/// waits for <see cref="Release"/>.
/// </summary>
internal sealed class SlowCollectorStream(Stream inner) : Stream
{
	private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private bool _wrote;
	private volatile bool _holds;

	public override bool CanRead => true;

	public override bool CanSeek => false;

	public override bool CanWrite => true;

	public override long Length => throw new NotSupportedException();

	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	public void Release() => _released.TrySetResult();

	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		int read = await inner.ReadAsync(buffer, cancellationToken);
		_holds |= _wrote;

		return read;
	}

	public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
	{
		if (_holds)
		{
			await _released.Task.WaitAsync(cancellationToken);
		}

		_wrote = true;
		await inner.WriteAsync(buffer, cancellationToken);
	}

	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
		ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

	public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
		WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

	public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	public override void Flush()
	{
	}

	public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	public override void SetLength(long value) => throw new NotSupportedException();
}

/// <summary>The server end of TLS over an in-memory carrier.</summary>
internal static class TlsCollector
{
	/// <summary>The collector the tests name.</summary>
	public static readonly DnsEndPoint Address = new("collector.example", 6514);

	public static X509Certificate2 Authority()
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		CertificateRequest request = new("CN=GoldBull test root", key, HashAlgorithmName.SHA256);
		request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, pathLengthConstraint: 0, critical: true));
		request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, critical: true));

		return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow.AddDays(30));
	}

	/// <summary>A certificate for <see cref="Address"/>, self signed without <paramref name="authority"/>.</summary>
	public static X509Certificate2 Certificate(X509Certificate2? authority, int lastDay = 1)
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		CertificateRequest request = new($"CN={Address.Host}", key, HashAlgorithmName.SHA256);
		SubjectAlternativeNameBuilder names = new();
		names.AddDnsName(Address.Host);
		request.CertificateExtensions.Add(names.Build());
		request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], critical: false));
		DateTimeOffset from = DateTimeOffset.UtcNow.AddDays(-10);
		DateTimeOffset until = DateTimeOffset.UtcNow.AddDays(lastDay);
		using X509Certificate2 issued = authority is null
			? request.CreateSelfSigned(from, until)
			: request.Create(authority, from, until, RandomNumberGenerator.GetBytes(12));
		using X509Certificate2? keyed = authority is null ? null : issued.CopyWithPrivateKey(key);

		// Windows cannot use a key that was never stored for TLS, so the pair is loaded again.
		return X509CertificateLoader.LoadPkcs12((keyed ?? issued).Export(X509ContentType.Pkcs12), password: null);
	}

	/// <summary>A self signed certificate a sender authenticates with.</summary>
	public static X509Certificate2 ClientCertificate()
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		CertificateRequest request = new("CN=GoldBull test sender", key, HashAlgorithmName.SHA256);
		request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.2")], critical: false));
		using X509Certificate2 issued = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

		return X509CertificateLoader.LoadPkcs12(issued.Export(X509ContentType.Pkcs12), password: null);
	}

	/// <summary>Settings that send to the collector through <paramref name="network"/>.</summary>
	public static SshSyslogOptions Options(InMemoryCarrierConnector network, X509Certificate2 authority)
	{
		SshSyslogOptions options = new()
		{
			Host = Address.Host,
			EnterpriseNumber = 32473,
			Connector = network,
			RevocationMode = X509RevocationMode.NoCheck,
		};
		options.TrustedRoots.Add(authority);

		return options;
	}

	/// <summary>Completes the handshake on the server end and returns the stream.</summary>
	public static async Task<SslStream> AcceptAsync(Stream carrier, X509Certificate2 certificate, SslProtocols protocols, CancellationToken cancellationToken)
	{
		SslStream stream = new(carrier, leaveInnerStreamOpen: true);
		await stream.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate, EnabledSslProtocols = protocols }, cancellationToken);

		return stream;
	}

	/// <summary>Reads one message framed by its length and a space, or <see langword="null"/> at the end.</summary>
	public static async Task<byte[]?> ReadFrameAsync(Stream stream, CancellationToken cancellationToken)
	{
		byte[] one = new byte[1];
		StringBuilder length = new();

		while (true)
		{
			if (await stream.ReadAsync(one, cancellationToken) == 0)
			{
				Assert.Equal(0, length.Length);

				return null;
			}

			if (one[0] == ' ')
			{
				break;
			}

			Assert.InRange(one[0], (byte)'0', (byte)'9');
			length.Append((char)one[0]);
		}

		Assert.NotEqual('0', length[0]);
		byte[] message = new byte[int.Parse(length.ToString(), CultureInfo.InvariantCulture)];
		await stream.ReadExactlyAsync(message, cancellationToken);

		return message;
	}
}
