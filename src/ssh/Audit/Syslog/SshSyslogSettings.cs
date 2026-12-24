// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: RFC 5425 section 4.2.2 (certificate fingerprints).

using System.Security.Cryptography;

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Audit.Syslog;

// What is wrong with settings, by the part that uses them. Every text names the setting.
internal static class SshSyslogSettings
{
	public const int TLS_PORT = 6514;

	public const int UDP_PORT = 514;

	// The longest payload of a UDP datagram over IPv4.
	private const int LONGEST_DATAGRAM = 65_507;

	// The header and the parts of the structured data that are never shortened fit in this.
	private const int SHORTEST_LIMIT = 1024;

	private const string SHA1_LABEL = "sha-1:";

	private const string SHA256_LABEL = "sha-256:";

	public static int MessageLimit(SshSyslogOptions options) =>
		// Gap OPS-G5.
		options.MaximumMessageLength ?? (options.Transport == SshSyslogTransportKind.Udp ? 1180 : 8192);

	public static IEnumerable<string> OfMessage(SshSyslogOptions options)
	{
		// Gap OPS-G1.
		if (options.EnterpriseNumber is not > 0)
		{
			yield return $"{nameof(SshSyslogOptions.EnterpriseNumber)} has to be the private enterprise number that names the structured data.";
		}

		if (options.Facility is < 0 or > 23)
		{
			yield return $"{nameof(SshSyslogOptions.Facility)} has to be 0 to 23.";
		}

		if (options.MaximumMessageLength < SHORTEST_LIMIT)
		{
			yield return $"{nameof(SshSyslogOptions.MaximumMessageLength)} has to be at least {SHORTEST_LIMIT}.";
		}
	}

	public static IEnumerable<string> OfQueue(SshSyslogOptions options)
	{
		if (options.QueueCapacity < 1)
		{
			yield return $"{nameof(SshSyslogOptions.QueueCapacity)} has to be at least 1.";
		}

		if (options.ReconnectDelay <= TimeSpan.Zero)
		{
			yield return $"{nameof(SshSyslogOptions.ReconnectDelay)} has to be longer than nothing.";
		}
	}

	public static IEnumerable<string> OfCollector(SshSyslogOptions options, SshSyslogTransportKind transport)
	{
		if (string.IsNullOrWhiteSpace(options.Host))
		{
			yield return $"{nameof(SshSyslogOptions.Host)} has to name the collector.";
		}

		if (options.Port is < 1 or > ushort.MaxValue)
		{
			yield return $"{nameof(SshSyslogOptions.Port)} has to be 1 to 65535.";
		}

		if (transport == SshSyslogTransportKind.Udp)
		{
			if (options.MaximumMessageLength > LONGEST_DATAGRAM)
			{
				yield return $"{nameof(SshSyslogOptions.MaximumMessageLength)} has to be at most {LONGEST_DATAGRAM} over UDP.";
			}
		}
		else if (transport != SshSyslogTransportKind.Tls)
		{
			yield return $"{nameof(SshSyslogOptions.Transport)} is unknown.";
		}
		else if (options.CertificateFingerprints.Any(static text => !TryReadFingerprint(text, out _, out _)))
		{
			yield return $"{nameof(SshSyslogOptions.CertificateFingerprints)} holds a text that is not sha-1 or sha-256, a colon and the hash in pairs.";
		}
	}

	public static void ThrowIfAny(IEnumerable<string> faults, string parameterName)
	{
		if (faults.FirstOrDefault() is string fault)
		{
			throw new ArgumentException(fault, parameterName);
		}
	}

	public static bool TryReadFingerprint(string text, out HashAlgorithmName algorithm, out byte[] hash)
	{
		(algorithm, int length, int start) = text.StartsWith(SHA1_LABEL, StringComparison.OrdinalIgnoreCase)
			? (HashAlgorithmName.SHA1, SHA1.HashSizeInBytes, SHA1_LABEL.Length)
			: (HashAlgorithmName.SHA256, SHA256.HashSizeInBytes, text.StartsWith(SHA256_LABEL, StringComparison.OrdinalIgnoreCase) ? SHA256_LABEL.Length : 0);
		hash = [];
		string[] pairs = start == 0 ? [] : text[start..].Split(':');

		if (pairs.Length != length || !pairs.All(static pair => pair.Length == 2 && pair.All(char.IsAsciiHexDigit)))
		{
			return false;
		}

		hash = Convert.FromHexString(string.Concat(pairs));

		return true;
	}
}

internal sealed class SshSyslogOptionsValidator : IValidateOptions<SshSyslogOptions>
{
	public ValidateOptionsResult Validate(string? name, SshSyslogOptions options)
	{
		List<string> faults =
		[
			.. SshSyslogSettings.OfMessage(options),
			.. SshSyslogSettings.OfQueue(options),
			.. SshSyslogSettings.OfCollector(options, options.Transport),
		];

		return faults.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(faults);
	}
}
