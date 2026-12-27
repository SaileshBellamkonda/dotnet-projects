// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// Accepts a user whose certificate chain and revocation status pass the checks and whose certificate is mapped to the
/// user name. A server registers it as its public key verifier.
/// </summary>
/// <remarks>
/// <para>
/// A refusal is logged with the time, the certificate's issuer and serial number and the client address. The signature
/// is verified apart by the algorithm.
/// </para>
/// <para>
/// A certificate with an end of validity gives a time-limited login (<see cref="SshRestrictionNames.EXPIRES"/>),
/// which may not change the keys of the user: a key added so would outlive the certificate.
/// </para>
/// <para>
/// Specification: RFC 6187 sections 2.1, 4 and 5.
/// </para>
/// </remarks>
public sealed class SshX509PublicKeyVerifier : ISshPublicKeyVerifier
{
	private readonly SshX509TrustCheck _check;
	private readonly ISshX509UserMapper? _users;
	private readonly ILogger? _logger;

	/// <summary>Initializes a new instance of the <see cref="SshX509PublicKeyVerifier"/> class.</summary>
	/// <param name="options">The roots, checks and user mapping.</param>
	/// <param name="logger">Where refusals are logged.</param>
	public SshX509PublicKeyVerifier(SshX509UserKeyOptions options, ILogger<SshX509PublicKeyVerifier>? logger = null)
	{
		_check = new SshX509TrustCheck(options);
		// Gap KEY-G17.
		_users = options.UserMapper;
		_logger = logger;
	}

	/// <inheritdoc />
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a check throws refuses the key.")]
	public async ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(attempt);

		if (!SshX509Format.TryGet(attempt.PublicKey.KeyType, out _))
		{
			return new SshPublicKeyVerification();
		}

		Dictionary<string, string> identity = new(StringComparer.Ordinal);

		try
		{
			using SshX509PublicKey key = SshX509PublicKey.Parse(attempt.PublicKey, _check.Limits);
			X509Certificate2 certificate = key.Certificates[0];
			identity[SshX509AuditProperties.CERTIFICATE_ISSUER] = certificate.Issuer;
			identity[SshX509AuditProperties.CERTIFICATE_SERIAL_NUMBER] = certificate.SerialNumber;
			(IReadOnlyList<X509Certificate2> path, string? refusal) = await _check
				.CheckChainAsync(key, SshX509Purpose.UserAuthentication, cancellationToken)
				.ConfigureAwait(false);

			// The mapping comes before revocation, so a certificate of no use here sends nothing to a responder.
			if (refusal is null && !await IsUserAsync(certificate, attempt.UserName, cancellationToken).ConfigureAwait(false))
			{
				refusal = "the certificate is not mapped to the user";
			}

			refusal ??= await _check.CheckRevocationAsync(path, key.OcspResponses, cancellationToken).ConfigureAwait(false);

			if (refusal is null)
			{
				return new SshPublicKeyVerification { Accepted = true, Options = Restrictions(certificate), AuditProperties = identity };
			}

			SshX509Log.UserKeyRefused(_logger, Address(attempt.RemoteEndPoint), Now(), refusal, certificate.Issuer, certificate.SerialNumber);
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			SshX509Log.CheckFailed(_logger, Address(attempt.RemoteEndPoint), Now(), exception.GetType().Name);
		}

		return new SshPublicKeyVerification { AuditProperties = identity };
	}

	// RFC 5280 section 4.1.2.5: a time in the year 9999 stands for no end. Critical, so that it cannot be ignored.
	private static SshAuthorizedKeyOption[] Restrictions(X509Certificate2 certificate)
	{
		DateTime end = certificate.NotAfter.ToUniversalTime();

		return end.Year < DateTime.MaxValue.Year
			? [new SshAuthorizedKeyOption(SshRestrictionNames.EXPIRES, end.ToString("O", CultureInfo.InvariantCulture), IsCritical: true)]
			: [];
	}

	private ValueTask<bool> IsUserAsync(X509Certificate2 certificate, string userName, CancellationToken cancellationToken) =>
		_users?.IsUserAsync(certificate, userName, cancellationToken) ?? ValueTask.FromResult(false);

	private static string Address(EndPoint? remoteEndPoint) => remoteEndPoint?.ToString() ?? "an unknown address";

	private string Now() => _check.Time.GetUtcNow().ToString("O", CultureInfo.InvariantCulture);
}
