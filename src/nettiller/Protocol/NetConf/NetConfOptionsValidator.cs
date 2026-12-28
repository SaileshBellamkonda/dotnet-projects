// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Authentication;
using System.Security.Cryptography;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Validates <see cref="NetConfOptions"/> and reports every problem at once.
/// </summary>
/// <remarks>Messages are fixed text: they name the member and never a value.</remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IValidateOptions<NetConfOptions>.")]
internal sealed class NetConfOptionsValidator : IValidateOptions<NetConfOptions>
{
	private const int MAX_PINS = 16;

	private static readonly TimeSpan _maxTimeout = TimeSpan.FromHours(1);

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, NetConfOptions options)
	{
		if (options is null)
		{
			return ValidateOptionsResult.Fail("NetConfOptions instance is null.");
		}

		string prefix = string.IsNullOrEmpty(name) || string.Equals(name, Options.DefaultName, StringComparison.Ordinal)
			? string.Empty
			: $"[{name}] ";
		List<string> failures = [];

		ValidateTimeout(options.RequestTimeout, nameof(options.RequestTimeout), prefix, failures);
		ValidateTimeout(options.HelloTimeout, nameof(options.HelloTimeout), prefix, failures);

		if (options.MaxMessageBytes is < 1 or > NetConfOptions.MAX_MESSAGE_BYTES_CEILING)
		{
			failures.Add($"{prefix}MaxMessageBytes must be from 1 to {NetConfOptions.MAX_MESSAGE_BYTES_CEILING}.");
		}

		ValidateTimeout(options.SessionIdleTimeout, nameof(options.SessionIdleTimeout), prefix, failures);
		if (options.SessionIdleTimeout > TimeSpan.Zero && options.SessionIdleTimeout < TimeSpan.FromSeconds(1))
		{
			failures.Add($"{prefix}SessionIdleTimeout must be at least one second.");
		}

		if (options.MaxConfirmTimeout < TimeSpan.FromSeconds(1) || options.MaxConfirmTimeout > TimeSpan.FromDays(1))
		{
			failures.Add($"{prefix}MaxConfirmTimeout must be from one second to 24 hours.");
		}

		ValidateTls(options.Tls, prefix, failures);

		if (options.DetectionModules.Any(static row => string.IsNullOrWhiteSpace(row.Key) || !IsDeviceType(row.Value)))
		{
			failures.Add($"{prefix}DetectionModules must map module names to device types: lower-case letters, digits and underscores, starting with a letter.");
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}

	[SuppressMessage("Security", "CA5398:Avoid hardcoded SslProtocols values", Justification = "RFC 7589 section 8 requires TLS 1.2 or later, so the accepted floors are named.")]
	private static void ValidateTls(NetConfTlsOptions tls, string prefix, List<string> failures)
	{
		if (!Enum.IsDefined(tls.TrustMode))
		{
			failures.Add($"{prefix}Tls.TrustMode is not a defined value.");
		}
		else if ((tls.TrustMode == NetConfTrustMode.System) != (tls.ServerCertificatePins.Count == 0) || tls.ServerCertificatePins.Count > MAX_PINS)
		{
			failures.Add($"{prefix}Tls.ServerCertificatePins must be empty with the trust mode System, and must hold 1 to {MAX_PINS} pins with PinnedOnly and SystemAndPinned.");
		}

		if (tls.ServerCertificatePins.Any(static pin => !IsPin(pin)))
		{
			failures.Add($"{prefix}Tls.ServerCertificatePins must hold only the base64 of a SHA-256 hash (32 bytes).");
		}

		if (tls.MinimumProtocol is not (SslProtocols.Tls12 or SslProtocols.Tls13))
		{
			failures.Add($"{prefix}Tls.MinimumProtocol must be Tls12 or Tls13.");
		}

		if (tls.ServerName is { } name && Uri.CheckHostName(name.Trim('[', ']')) == UriHostNameType.Unknown)
		{
			failures.Add($"{prefix}Tls.ServerName must be a host name or an IP address.");
		}

		if (tls.AllowUntrustedServerCertificate && tls.TrustMode != NetConfTrustMode.System)
		{
			failures.Add($"{prefix}Tls.AllowUntrustedServerCertificate is allowed with the trust mode System only.");
		}

		ValidateTimeout(tls.HandshakeTimeout, "Tls.HandshakeTimeout", prefix, failures);
		if (tls.HandshakeTimeout > TimeSpan.Zero && tls.HandshakeTimeout < TimeSpan.FromSeconds(1))
		{
			failures.Add($"{prefix}Tls.HandshakeTimeout must be at least one second.");
		}

		if (tls.KeepAliveInterval < TimeSpan.FromSeconds(1) || tls.KeepAliveInterval > _maxTimeout)
		{
			failures.Add($"{prefix}Tls.KeepAliveInterval must be from one second to one hour.");
		}
	}

	private static bool IsPin(string pin)
	{
		Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes + 1];
		return pin is { Length: 44 } && Convert.TryFromBase64String(pin, hash, out int written) && written == SHA256.HashSizeInBytes;
	}

	private static void ValidateTimeout(TimeSpan value, string member, string prefix, List<string> failures)
	{
		if (value <= TimeSpan.Zero || value > _maxTimeout)
		{
			failures.Add($"{prefix}{member} must be more than zero and at most one hour.");
		}
	}

	private static bool IsDeviceType(string? value) =>
		value is { Length: > 0 } && char.IsAsciiLetterLower(value[0]) && value.All(static character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '_');
}
