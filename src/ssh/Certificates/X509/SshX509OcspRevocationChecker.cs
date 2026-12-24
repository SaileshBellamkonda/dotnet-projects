// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// The revocation checker used unless another is set. It takes a verified stapled response and asks the responder of
/// the certificate otherwise.
/// </summary>
/// <remarks>
/// <para>
/// A certificate is <see cref="SshX509RevocationStatus.Unavailable"/>, so the key is refused, when neither a stapled
/// nor a fetched response passes the checks. That goes for one that names no responder and has no stapled response too,
/// unless <see cref="AcceptsCertificatesWithoutResponder"/> is set.
/// </para>
/// <para>
/// Specification: RFC 6187 sections 2.1 and 5; RFC 6960 sections 3.2 and 4.2.2.2.
/// </para>
/// </remarks>
public sealed class SshX509OcspRevocationChecker : ISshX509RevocationChecker
{
	private const string AUTHORITY_INFORMATION_ACCESS = "1.3.6.1.5.5.7.1.1";

	// Each responder that does not answer costs one timeout, so a certificate cannot name its way to many.
	// The number is GoldBull design.
	private const int MAXIMUM_RESPONDERS = 3;

	private readonly ISshX509OcspClient _client;
	private readonly TimeSpan _timeout;
	private readonly TimeProvider _time;

	/// <summary>Initializes a new instance of the <see cref="SshX509OcspRevocationChecker"/> class.</summary>
	/// <param name="client">What sends requests.</param>
	/// <param name="timeout">How long one request may take; 10 seconds (GoldBull design) when <see langword="null"/>.</param>
	/// <param name="timeProvider">The clock of the response times, or <see langword="null"/> for the system clock.</param>
	public SshX509OcspRevocationChecker(ISshX509OcspClient client, TimeSpan? timeout = null, TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(client);
		_client = client;
		_timeout = timeout ?? TimeSpan.FromSeconds(10);
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(_timeout, TimeSpan.Zero, nameof(timeout));
		_time = timeProvider ?? TimeProvider.System;
	}

	/// <summary>Gets whether a certificate that names no responder, and has no stapled response, is good.</summary>
	/// <value>
	/// <see langword="false"/> by default, so that such a certificate is refused: nobody can say whether it was revoked.
	/// It goes for every certificate of a path below the root, so an intermediate that names no responder needs it too.
	/// </value>
	public bool AcceptsCertificatesWithoutResponder { get; init; }

	/// <inheritdoc />
	public async ValueTask<SshX509RevocationStatus> CheckAsync(
		X509Certificate2 certificate,
		X509Certificate2 issuer,
		IReadOnlyList<ReadOnlyMemory<byte>> stapledResponses,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(certificate);
		ArgumentNullException.ThrowIfNull(issuer);
		ArgumentNullException.ThrowIfNull(stapledResponses);
		DateTimeOffset now = _time.GetUtcNow();
		SshX509RevocationStatus? stapled = null;

		// Gap KEY-G5.
		foreach (ReadOnlyMemory<byte> response in stapledResponses)
		{
			SshX509RevocationStatus? status = SshX509OcspResponse.Read(response, certificate, issuer, now);

			if (status == SshX509RevocationStatus.Revoked)
			{
				return SshX509RevocationStatus.Revoked;
			}

			stapled ??= status;
		}

		// Gap KEY-G30.
		return stapled ?? await AskAsync(certificate, issuer, cancellationToken).ConfigureAwait(false);
	}

	// Null when the certificate names no responder; an empty list when it names only addresses that cannot be read.
	private static List<Uri>? Responders(X509Certificate2 certificate)
	{
		if (certificate.Extensions[AUTHORITY_INFORMATION_ACCESS] is not { } extension)
		{
			return null;
		}

		X509AuthorityInformationAccessExtension access = extension as X509AuthorityInformationAccessExtension
			?? new X509AuthorityInformationAccessExtension(extension.RawData, extension.Critical);
		List<string> named = [.. access.EnumerateOcspUris()];

		return named.Count == 0
			? null
			: [.. named.Take(MAXIMUM_RESPONDERS).Select(static text => Uri.TryCreate(text, UriKind.Absolute, out Uri? uri) ? uri : null).OfType<Uri>()];
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A responder that fails leaves the status unknown.")]
	private async ValueTask<SshX509RevocationStatus> AskAsync(X509Certificate2 certificate, X509Certificate2 issuer, CancellationToken cancellationToken)
	{
		List<Uri>? responders;
		byte[] request;

		try
		{
			responders = Responders(certificate);

			if (responders is null)
			{
				return AcceptsCertificatesWithoutResponder ? SshX509RevocationStatus.Good : SshX509RevocationStatus.Unavailable;
			}

			request = SshX509OcspRequest.Write(certificate, issuer);
		}
		catch (Exception exception) when (exception is CryptographicException or ArgumentException)
		{
			return SshX509RevocationStatus.Unavailable;
		}

		foreach (Uri responder in responders)
		{
			using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			stop.CancelAfter(_timeout);

			try
			{
				// The wait ends with the token even when a client does not observe it.
				ReadOnlyMemory<byte> response = await _client.QueryAsync(responder, request, stop.Token)
					.AsTask()
					.WaitAsync(stop.Token)
					.ConfigureAwait(false);

				if (SshX509OcspResponse.Read(response, certificate, issuer, _time.GetUtcNow()) is { } status)
				{
					return status;
				}
			}
			catch (Exception) when (!cancellationToken.IsCancellationRequested)
			{
				// The next responder is asked.
			}
		}

		return SshX509RevocationStatus.Unavailable;
	}
}
