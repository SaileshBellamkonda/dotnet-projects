// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Net;

using GoldBull.Ssh.Server.Authentication;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>
/// Accepts the user certificates of trusted authorities.
/// </summary>
/// <remarks>
/// <para>
/// The signature of the authority is checked before anything else. The certificate must be a user certificate, be valid
/// now, not be revoked, list the user name and have no unknown critical option. What it does not permit is not enabled,
/// and what the policy of the server denies stays denied. A plain public key is not accepted.
/// </para>
/// <para>
/// <c>source-address</c> is matched against the address of the connection, and <c>force-command</c> replaces every
/// <c>exec</c>, <c>shell</c> and <c>subsystem</c> request. A certificate with <c>verify-required</c> is refused: no
/// signature of the key types here says that the user was verified.
/// </para>
/// <para>
/// A certificate with an end of validity gives a time-limited login (<see cref="SshRestrictionNames.EXPIRES"/>),
/// which may not change the keys of the user: a key added so would outlive the certificate.
/// </para>
/// <para>
/// The authorities, their scopes and the lists are read when the verifier is made; the revoked serial numbers and the
/// <see cref="SshCertificateTrustOptions.RevocationChecker"/> are asked at every login.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-cert-03 sections 2.3, 2.4, 3.1 and 3.4.
/// </para>
/// </remarks>
public sealed class SshCertificatePublicKeyVerifier : ISshPublicKeyVerifier
{
	private const int LOGGED_LENGTH = 256;

	private readonly SshCertificateTrust _trust;
	private readonly TimeProvider _timeProvider;
	private readonly ILogger<SshCertificatePublicKeyVerifier>? _logger;

	/// <summary>Creates the verifier.</summary>
	/// <param name="options">What is trusted.</param>
	/// <param name="timeProvider">The clock of the validity, or <see langword="null"/> for the system's.</param>
	/// <param name="logger">The log, or <see langword="null"/> to log nothing.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when an authority has no scope and does not allow any principal.</exception>
	public SshCertificatePublicKeyVerifier(
		SshCertificateTrustOptions options,
		TimeProvider? timeProvider = null,
		ILogger<SshCertificatePublicKeyVerifier>? logger = null)
	{
		_trust = new SshCertificateTrust(options);
		_timeProvider = timeProvider ?? TimeProvider.System;
		_logger = logger;
	}

	/// <inheritdoc/>
	public ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(attempt);

		return JudgeAsync(attempt, cancellationToken);
	}

	private static string ForLog(string text) =>
		SshPeerText.ForLog(text.Length <= LOGGED_LENGTH ? text : string.Concat(text.AsSpan(0, LOGGED_LENGTH), "..."));

	private static string Address(EndPoint? remoteEndPoint) => remoteEndPoint?.ToString() ?? "an unknown address";

	// Applies the critical options, and turns what the certificate does not permit into restrictions of the login.
	private static string? Apply(SshCertificate certificate, EndPoint? remoteEndPoint, List<SshAuthorizedKeyOption> restrictions)
	{
		string? command = null;

		foreach (SshCertificateOption option in certificate.CriticalOptions)
		{
			switch (option.Name)
			{
				case SshCertificate.FORCE_COMMAND:
					command = SshCertificate.Text(option);

					// A null byte would cut the command short for whoever hands it to the system.
					// Gap EXP-G35.
					if (command.Contains('\0', StringComparison.Ordinal))
					{
						return "its forced command holds a null character";
					}

					break;
				case SshCertificate.SOURCE_ADDRESS:
					if (remoteEndPoint is not IPEndPoint client || !SshCertificatePatterns.IsListed(SshCertificate.Text(option), client.Address))
					{
						return "the source address is not in its list";
					}

					break;
				// Gap EXP-G37.
				case SshCertificate.VERIFY_REQUIRED:
					return "it requires user verification, which no signature of these key types gives";
				default:
					return "it has a critical option that is not known";
			}
		}

		HashSet<string> permitted = new(certificate.Extensions.Select(static extension => extension.Name), StringComparer.Ordinal);

		if (!permitted.Contains("permit-pty"))
		{
			Restrict(restrictions, SshRestrictionNames.NO_TERMINAL);
		}

		if (!permitted.Contains("permit-agent-forwarding"))
		{
			Restrict(restrictions, "agent");
		}

		if (!permitted.Contains("permit-X11-forwarding"))
		{
			Restrict(restrictions, "x11");
		}

		// An empty list names no host and no port.
		// Gap EXP-G34.
		if (!permitted.Contains("permit-port-forwarding"))
		{
			Restrict(restrictions, "port-forward");
			Restrict(restrictions, "reverse-forward");
		}

		if (command is not null)
		{
			Restrict(restrictions, "command-override", command);
			Restrict(restrictions, SshRestrictionNames.FORCED_SUBSYSTEM);
		}

		if (certificate.ValidBefore != ulong.MaxValue)
		{
			Restrict(restrictions, SshRestrictionNames.EXPIRES, End(certificate.ValidBefore));
		}

		return null;
	}

	// The field holds more seconds than a date can name.
	private static string End(ulong validBefore) => DateTimeOffset
		.FromUnixTimeSeconds((long)Math.Min(validBefore, (ulong)DateTimeOffset.MaxValue.ToUnixTimeSeconds()))
		.ToString("O", CultureInfo.InvariantCulture);

	// Critical, so that a server which cannot apply one refuses the login.
	private static void Restrict(List<SshAuthorizedKeyOption> restrictions, string name, string value = "") =>
		restrictions.Add(new SshAuthorizedKeyOption(name, value, IsCritical: true));

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a revocation check throws refuses the login.")]
	private async ValueTask<SshPublicKeyVerification> JudgeAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken)
	{
		// A plain key is nothing to remark on: clients offer the keys they have one after the other.
		if (!SshCertificateFormat.TryGet(attempt.PublicKey.KeyType, out _))
		{
			return new SshPublicKeyVerification();
		}

		SshCertificate certificate;

		try
		{
			certificate = SshCertificate.Parse(attempt.PublicKey.Blob, _trust.Limits);
		}
		catch (SshKeyException)
		{
			SshCertificateLog.UserCertificateNotRead(_logger, Address(attempt.RemoteEndPoint));

			return new SshPublicKeyVerification();
		}

		SshCertificateJudgement judgement;

		try
		{
			judgement = certificate.PublicKey.KeyType == attempt.PublicKey.KeyType
				? await _trust.JudgeAsync(certificate, SshCertificateRole.User, attempt.UserName, isHostName: false, _timeProvider.GetUtcNow(), [], cancellationToken)
					.ConfigureAwait(false)
				: new SshCertificateJudgement("its type is not the one the request names");
		}
		catch (Exception) when (!cancellationToken.IsCancellationRequested)
		{
			judgement = new SshCertificateJudgement("its revocation could not be checked");
		}

		bool signed = judgement.IsSigned;
		string? refusal = judgement.Refusal;
		List<SshAuthorizedKeyOption> restrictions = [];
		refusal ??= Apply(certificate, attempt.RemoteEndPoint, restrictions);
		string authority = SshFingerprint.Sha256(certificate.SignatureKey.Blob.Span);
		Dictionary<string, string> named = new(StringComparer.Ordinal);

		if (signed)
		{
			named[SshCertificateAuditProperties.CERTIFICATE_SERIAL_NUMBER] = certificate.Serial.ToString(CultureInfo.InvariantCulture);
			named[SshCertificateAuditProperties.CERTIFICATE_IDENTIFIER] = ForLog(certificate.Identifier);
			named[SshCertificateAuditProperties.CERTIFICATE_AUTHORITY] = authority;
		}

		if (refusal is not null)
		{
			SshCertificateLog.UserCertificateRefused(_logger, Address(attempt.RemoteEndPoint), refusal, certificate.Serial, authority);

			return new SshPublicKeyVerification { AuditProperties = named };
		}

		return new SshPublicKeyVerification { Accepted = true, Options = restrictions, AuditProperties = named };
	}
}
