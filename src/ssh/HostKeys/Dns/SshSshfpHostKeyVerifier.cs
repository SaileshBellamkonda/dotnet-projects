// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.HostKeys.Dns;

/// <summary>
/// Verifies a host key against SSHFP records, alone or with a local verifier such as one over a known host store.
/// </summary>
/// <remarks>
/// <para>
/// Only a validated answer that arrived securely counts. Among its records for the key's algorithm, those of the best
/// supported fingerprint type decide: SHA-256 before SHA-1, unknown types skipped. A match is
/// <see cref="SshHostKeyDecision.Trusted"/> and no match is <see cref="SshHostKeyDecision.Rejected"/>. A failed
/// lookup, an unvalidated answer or one with no usable record is <see cref="SshHostKeyDecision.Unknown"/>.
/// </para>
/// <para>
/// With a local verifier, any decision of the source asked first but <see cref="SshHostKeyDecision.Unknown"/> is
/// final, except that a <see cref="SshHostKeyDecision.Revoked"/> of the local verifier wins in either order.
/// </para>
/// <para>
/// Specification: RFC 4255 sections 2 to 3; RFC 6594 section 4.1.
/// </para>
/// </remarks>
public sealed class SshSshfpHostKeyVerifier : ISshHostKeyVerifier
{
	private const string SOURCE = "DNS SSHFP records";

	private readonly ISshSshfpResolver _resolver;
	private readonly ISshHostKeyVerifier? _local;
	private readonly SshSshfpOrder _order;
	private readonly bool _strict;
	private readonly TimeSpan _timeout;
	private readonly int _maximumRecords;
	private readonly ILogger? _logger;

	/// <summary>Initializes a new instance of the <see cref="SshSshfpHostKeyVerifier"/> class.</summary>
	/// <param name="resolver">What looks up the records.</param>
	/// <param name="local">The verifier DNS is combined with, or <see langword="null"/> for DNS alone.</param>
	/// <param name="options">The order and strictness, or <see langword="null"/> for the defaults.</param>
	/// <param name="logger">Where failed lookups and refusals are logged.</param>
	public SshSshfpHostKeyVerifier(
		ISshSshfpResolver resolver,
		ISshHostKeyVerifier? local = null,
		SshSshfpOptions? options = null,
		ILogger<SshSshfpHostKeyVerifier>? logger = null)
	{
		ArgumentNullException.ThrowIfNull(resolver);
		options ??= new SshSshfpOptions();
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.LookupTimeout, TimeSpan.Zero, nameof(options));
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaximumRecords, nameof(options));
		_resolver = resolver;
		_local = local;
		_order = options.Order;
		_strict = options.IsStrict;
		_timeout = options.LookupTimeout;
		_maximumRecords = options.MaximumRecords;
		_logger = logger;
	}

	/// <inheritdoc />
	public async ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		// A name without a dot is not fully qualified, so DNS does not get the first word on it.
		bool dnsFirst = _order == SshSshfpOrder.DnsFirst && context.HostName.Contains('.', StringComparison.Ordinal);
		SshHostKeyVerification? local = null;

		if (_local is not null && !dnsFirst)
		{
			local = await _local.VerifyAsync(context, cancellationToken).ConfigureAwait(false);

			if (local.Decision != SshHostKeyDecision.Unknown)
			{
				return local;
			}
		}

		SshHostKeyDecision published = await PublishedAsync(context, cancellationToken).ConfigureAwait(false);

		if (_local is not null && dnsFirst)
		{
			local = await _local.VerifyAsync(context, cancellationToken).ConfigureAwait(false);

			// What the local source has revoked stays revoked, whatever DNS publishes.
			if (published == SshHostKeyDecision.Unknown ? local.Decision != SshHostKeyDecision.Unknown : local.Decision == SshHostKeyDecision.Revoked)
			{
				return local;
			}
		}

		if (published != SshHostKeyDecision.Unknown)
		{
			return new SshHostKeyVerification { Decision = published, Source = SOURCE };
		}

		return _strict
			? new SshHostKeyVerification { Decision = SshHostKeyDecision.Rejected }
			: local ?? new SshHostKeyVerification { Decision = SshHostKeyDecision.Unknown };
	}

	// What the records of the name say about the key: trusted, rejected, or nothing.
	private async ValueTask<SshHostKeyDecision> PublishedAsync(SshHostKeyContext context, CancellationToken cancellationToken)
	{
		// SSHFP records belong to a name, so an address is not looked up.
		// Gap KEY-G25.
		if (!SshSshfpNumbers.TryGetAlgorithm(context.HostKey.KeyType, out byte algorithm) || IPAddress.TryParse(context.HostName, out _))
		{
			return SshHostKeyDecision.Unknown;
		}

		if (await LookUpAsync(context.HostName, cancellationToken).ConfigureAwait(false) is not { } answer)
		{
			return SshHostKeyDecision.Unknown;
		}

		// Without DNSSEC, received where nobody can change it, a record proves nothing (RFC 4255 section 2.4).
		if (!answer.IsDnssecValidated || !answer.IsTransportSecure)
		{
			SshSshfpLog.Unvalidated(_logger);

			return SshHostKeyDecision.Unknown;
		}

		// Gap KEY-G24.
		if (answer.Records.Count > _maximumRecords)
		{
			SshSshfpLog.TooManyRecords(_logger, _maximumRecords);

			return SshHostKeyDecision.Unknown;
		}

		SshHostKeyDecision decision = Decide(answer.Records, algorithm, context.HostKey.Blob.Span);

		// Gap KEY-G2.
		if (decision == SshHostKeyDecision.Rejected)
		{
			SshSshfpLog.Mismatch(_logger);
		}

		return decision;
	}

	// The best supported fingerprint type the name has for the algorithm decides alone (RFC 6594 section 4.1).
	// Gap KEY-G1.
	private static SshHostKeyDecision Decide(IReadOnlyList<SshSshfpRecord> records, byte algorithm, ReadOnlySpan<byte> blob)
	{
		byte best = 0;

		foreach (SshSshfpRecord record in records)
		{
			if (record.Algorithm == algorithm && record.FingerprintType is SshSshfpNumbers.SHA1_TYPE or SshSshfpNumbers.SHA256_TYPE)
			{
				best = Math.Max(best, record.FingerprintType);
			}
		}

		if (best == 0)
		{
			return SshHostKeyDecision.Unknown;
		}

#pragma warning disable CA5350 // Fingerprint type 1 of the record is SHA-1 by definition, and SHA-256 goes first.
		byte[] digest = best == SshSshfpNumbers.SHA256_TYPE ? SHA256.HashData(blob) : SHA1.HashData(blob);
#pragma warning restore CA5350

		foreach (SshSshfpRecord record in records)
		{
			if (record.Algorithm == algorithm && record.FingerprintType == best && record.Fingerprint.Span.SequenceEqual(digest))
			{
				return SshHostKeyDecision.Trusted;
			}
		}

		return SshHostKeyDecision.Rejected;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A lookup that fails gives no result.")]
	private async ValueTask<SshSshfpAnswer?> LookUpAsync(string hostName, CancellationToken cancellationToken)
	{
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		stop.CancelAfter(_timeout);

		try
		{
			// The wait ends with the token even when a resolver does not observe it.
			return await _resolver.ResolveAsync(hostName, stop.Token).AsTask().WaitAsync(stop.Token).ConfigureAwait(false);
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			SshSshfpLog.LookupFailed(_logger, exception.GetType().Name);

			return null;
		}
	}
}
