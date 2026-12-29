// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Security.Cryptography.X509Certificates;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Certificates.X509.Doubles;

/// <summary>Fixes the date certificates are judged at and leaves the timers to the system.</summary>
internal sealed class FixedDateClock : TimeProvider
{
	public override DateTimeOffset GetUtcNow() => TestAuthority.NOW;
}

internal sealed class TypedLogger<T>(RecordingLogger inner) : ILogger<T>
{
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => inner.BeginScope(state);

	public bool IsEnabled(LogLevel logLevel) => inner.IsEnabled(logLevel);

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
		inner.Log(logLevel, eventId, state, exception, formatter);
}

/// <summary>Maps a certificate to the user its common name gives.</summary>
internal sealed class CommonNameMapper : ISshX509UserMapper
{
	public ValueTask<bool> IsUserAsync(X509Certificate2 certificate, string userName, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false) == userName);
}

/// <summary>An OCSP responder: it gives one answer, or with none never answers.</summary>
internal sealed class OcspResponder(byte[]? answer = null) : ISshX509OcspClient
{
	/// <summary>The address certificates name. Nothing listens there.</summary>
	public static readonly Uri ADDRESS = new("http://ocsp.example.test/");

	public ConcurrentQueue<Uri> Asked { get; } = new();

	public async ValueTask<ReadOnlyMemory<byte>> QueryAsync(Uri responder, ReadOnlyMemory<byte> request, CancellationToken cancellationToken = default)
	{
		Asked.Enqueue(responder);

		if (answer is null)
		{
			await Task.Delay(Timeout.Infinite, cancellationToken);
		}

		return answer ?? [];
	}
}

/// <summary>Counts the chains that reach validation, then validates them as usual.</summary>
internal sealed class CountingChainValidator(ISshX509ChainValidator inner) : ISshX509ChainValidator
{
	public ConcurrentQueue<int> Lengths { get; } = new();

	public ValueTask<SshX509ChainResult> ValidateAsync(IReadOnlyList<X509Certificate2> certificates, SshX509Purpose purpose, CancellationToken cancellationToken = default)
	{
		Lengths.Enqueue(certificates.Count);

		return inner.ValidateAsync(certificates, purpose, cancellationToken);
	}
}
