// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// The chain validator used unless another is set. It builds the path to one of the configured roots only, never to
/// the roots of the machine, and fetches no certificate from the network.
/// </summary>
/// <remarks>
/// <para>
/// It checks the signatures and validity periods of the whole path, the basic constraints, that a present key usage of
/// the sender's certificate has <c>digitalSignature</c>, and that a present extended key usage names the purpose.
/// </para>
/// <para>
/// Specification: RFC 6187 sections 2.1 and 2.2; RFC 5280 section 6.
/// </para>
/// </remarks>
public sealed class SshX509ChainValidator : ISshX509ChainValidator
{
	// The key purposes of RFC 6187 section 2.2.2.
	private const string SECURE_SHELL_CLIENT = "1.3.6.1.5.5.7.3.21";
	private const string SECURE_SHELL_SERVER = "1.3.6.1.5.5.7.3.22";

	private readonly X509Certificate2[] _roots;
	private readonly TimeProvider _time;

	/// <summary>Initializes a new instance of the <see cref="SshX509ChainValidator"/> class.</summary>
	/// <param name="trustedRoots">The roots a chain may end in. With none, every chain is refused.</param>
	/// <param name="timeProvider">The clock of the validity periods, or <see langword="null"/> for the system clock.</param>
	public SshX509ChainValidator(X509Certificate2Collection trustedRoots, TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(trustedRoots);
		_roots = [.. trustedRoots];
		_time = timeProvider ?? TimeProvider.System;
	}

	/// <inheritdoc />
	public ValueTask<SshX509ChainResult> ValidateAsync(IReadOnlyList<X509Certificate2> certificates, SshX509Purpose purpose, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(certificates);
		cancellationToken.ThrowIfCancellationRequested();

		return ValueTask.FromResult(Validate(certificates, purpose));
	}

	private static SshX509ChainResult Refused(string reason) => new() { Reason = reason };

	// What the certificate of the key itself allows (RFC 6187 section 2.2).
	private static string? Misuse(X509Certificate2 certificate, SshX509Purpose purpose)
	{
		// Gap KEY-G23.
		string wanted = purpose == SshX509Purpose.ServerAuthentication ? SECURE_SHELL_SERVER : SECURE_SHELL_CLIENT;

		foreach (X509Extension extension in certificate.Extensions)
		{
			if (extension is X509KeyUsageExtension usage && !usage.KeyUsages.HasFlag(X509KeyUsageFlags.DigitalSignature))
			{
				return "the key usage does not allow signatures";
			}

			if (extension is X509EnhancedKeyUsageExtension purposes && !purposes.EnhancedKeyUsages.Cast<Oid>().Any(oid => oid.Value == wanted))
			{
				return "the extended key usage does not name the purpose";
			}
		}

		return null;
	}

	private SshX509ChainResult Validate(IReadOnlyList<X509Certificate2> certificates, SshX509Purpose purpose)
	{
		if (certificates.Count == 0)
		{
			return Refused("there is no certificate");
		}

		if (_roots.Length == 0)
		{
			return Refused("no trusted root is configured");
		}

		if (Misuse(certificates[0], purpose) is { } misuse)
		{
			return Refused(misuse);
		}

		using X509Chain chain = new();
		chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
		chain.ChainPolicy.CustomTrustStore.AddRange(_roots);
		chain.ChainPolicy.ExtraStore.AddRange(certificates.Skip(1).ToArray());
		chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
		chain.ChainPolicy.DisableCertificateDownloads = true;
		chain.ChainPolicy.VerificationTime = _time.GetUtcNow().LocalDateTime;

		bool built = chain.Build(certificates[0]);

		try
		{
			if (!built)
			{
				return Refused("the chain does not verify: " + string.Join(", ", chain.ChainStatus.Select(static status => status.Status).Distinct()));
			}

			List<X509Certificate2> path = [];

			// The platform can fill a gap from its own stores; only what was sent or configured counts here.
			foreach (X509ChainElement element in chain.ChainElements)
			{
				X509Certificate2? known = certificates.Concat(_roots)
					.FirstOrDefault(one => one.RawData.AsSpan().SequenceEqual(element.Certificate.RawData));

				if (known is null)
				{
					return Refused("the path needs a certificate that was neither sent nor configured");
				}

				path.Add(known);
			}

			return new SshX509ChainResult { IsTrusted = true, Path = path };
		}
		finally
		{
			foreach (X509ChainElement element in chain.ChainElements)
			{
				element.Certificate.Dispose();
			}
		}
	}
}
