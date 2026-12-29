// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// Trusts a server whose certificate chain, revocation status and name pass the checks.
/// </summary>
/// <remarks>
/// <para>
/// A certificate key that fails a check is <see cref="SshHostKeyDecision.Rejected"/>, so that no other source of trust
/// is asked, and the reason is logged with the certificate. A key that is not a certificate key is
/// <see cref="SshHostKeyDecision.Unknown"/>, which leaves it to other verification. The signature over the exchange
/// hash is verified before this by the algorithm.
/// </para>
/// <para>
/// Specification: RFC 6187 sections 2.1, 4 and 5.
/// </para>
/// </remarks>
public sealed class SshX509HostKeyVerifier : ISshHostKeyVerifier
{
	private readonly SshX509TrustCheck _check;
	private readonly bool _checkHostName;
	private readonly ISshX509NameMatcher _names;
	private readonly ILogger? _logger;

	/// <summary>Initializes a new instance of the <see cref="SshX509HostKeyVerifier"/> class.</summary>
	/// <param name="options">The roots and checks.</param>
	/// <param name="logger">Where refusals are logged.</param>
	public SshX509HostKeyVerifier(SshX509HostKeyOptions options, ILogger<SshX509HostKeyVerifier>? logger = null)
	{
		_check = new SshX509TrustCheck(options);
		_checkHostName = options.CheckHostName;
		_names = options.NameMatcher ?? new SshX509SubjectAlternativeNameMatcher();
		_logger = logger;
	}

	/// <inheritdoc />
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a check throws refuses the key.")]
	public async ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (!SshX509Format.TryGet(context.HostKey.KeyType, out _))
		{
			return new SshHostKeyVerification { Decision = SshHostKeyDecision.Unknown };
		}

		try
		{
			using SshX509PublicKey key = SshX509PublicKey.Parse(context.HostKey, _check.Limits);
			(IReadOnlyList<X509Certificate2> path, string? refusal) = await _check
				.CheckChainAsync(key, SshX509Purpose.ServerAuthentication, cancellationToken)
				.ConfigureAwait(false);
			refusal ??= await _check.CheckRevocationAsync(path, key.OcspResponses, cancellationToken).ConfigureAwait(false);

			// Gap KEY-G18.
			if (refusal is null && _checkHostName && !_names.Matches(key.Certificates[0], context.HostName))
			{
				refusal = "the certificate does not name the host";
			}

			if (refusal is null)
			{
				return new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted };
			}

			X509Certificate2 certificate = key.Certificates[0];
			SshX509Log.HostKeyRefused(_logger, Address(context.RemoteEndPoint), Now(), refusal, certificate.Issuer, certificate.SerialNumber);
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			SshX509Log.CheckFailed(_logger, Address(context.RemoteEndPoint), Now(), exception.GetType().Name);
		}

		return new SshHostKeyVerification { Decision = SshHostKeyDecision.Rejected };
	}

	private static string Address(EndPoint? remoteEndPoint) => remoteEndPoint?.ToString() ?? "an unknown address";

	private string Now() => _check.Time.GetUtcNow().ToString("O", CultureInfo.InvariantCulture);
}
