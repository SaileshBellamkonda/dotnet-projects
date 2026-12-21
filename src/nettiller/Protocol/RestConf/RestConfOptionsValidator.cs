// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Validates <see cref="RestConfOptions"/> and reports every problem at once.
/// </summary>
/// <remarks>Messages are fixed text: they name the member and never a value.</remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IValidateOptions<RestConfOptions>.")]
internal sealed class RestConfOptionsValidator : IValidateOptions<RestConfOptions>
{
	private static readonly TimeSpan _maxRequestTimeout = TimeSpan.FromHours(1);

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, RestConfOptions options)
	{
		if (options is null)
		{
			return ValidateOptionsResult.Fail("RestConfOptions instance is null.");
		}

		string prefix = string.IsNullOrEmpty(name) || string.Equals(name, Options.DefaultName, StringComparison.Ordinal)
			? string.Empty
			: $"[{name}] ";
		List<string> failures = [];

		if (options.RootPath is { } path && !IsRootPath(path))
		{
			failures.Add($"{prefix}RootPath must be null or an absolute path that starts with one '/', without a scheme, host, query, fragment, dot segment, percent sign, backslash, space or control character.");
		}

		if (options.RequestTimeout <= TimeSpan.Zero || options.RequestTimeout > _maxRequestTimeout)
		{
			failures.Add($"{prefix}RequestTimeout must be more than zero and at most one hour.");
		}

		if (options.MaxResponseBytes is < 1 or > RestConfOptions.MAX_RESPONSE_BYTES_CEILING)
		{
			failures.Add($"{prefix}MaxResponseBytes must be from 1 to {RestConfOptions.MAX_RESPONSE_BYTES_CEILING}.");
		}

		if (!Enum.IsDefined(options.PreferredEncoding))
		{
			failures.Add($"{prefix}PreferredEncoding is not a defined value.");
		}

		if (options.ReadOnlyOperations.Any(static operation => !RestConfIntentText.IsOperation(operation)))
		{
			failures.Add($"{prefix}ReadOnlyOperations must hold only names of the form module:operation.");
		}

		if (options.DetectionModules.Any(static row => string.IsNullOrWhiteSpace(row.Key) || !IsDeviceType(row.Value)))
		{
			failures.Add($"{prefix}DetectionModules must map module names to device types: lower-case letters, digits and underscores, starting with a letter.");
		}

		if (!Enum.IsDefined(options.AuthenticationMode))
		{
			failures.Add($"{prefix}AuthenticationMode is not a defined value.");
		}

		ValidateTls(options.Tls, prefix, failures);

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}

	// A percent sign is refused whole: it covers encoded dot segments, slashes and controls, and malformed escapes.
	internal static bool IsRootPath(string path) =>
		path.StartsWith('/')
		&& !path.StartsWith("//", StringComparison.Ordinal)
		&& !path.Any(static character => character is '?' or '#' or '%' or '\\' || char.IsWhiteSpace(character) || char.IsControl(character))
		&& !path.Split('/').Any(static segment => segment is "." or "..");

	// A pin that nothing reads, and a mode with nothing to compare with, would each look like a protection that is not there.
	private static void ValidateTls(RestConfTlsOptions tls, string prefix, List<string> failures)
	{
		if (!Enum.IsDefined(tls.TrustMode))
		{
			failures.Add($"{prefix}Tls.TrustMode is not a defined value.");
			return;
		}

		if ((tls.TrustMode == RestConfTrustMode.System) != (tls.ServerCertificatePins.Count == 0))
		{
			failures.Add($"{prefix}Tls.ServerCertificatePins must be empty with the trust mode System, and must hold a pin with PinnedOnly and SystemAndPinned.");
		}

		if (tls.ServerCertificatePins.Any(static pin => !IsPin(pin)))
		{
			failures.Add($"{prefix}Tls.ServerCertificatePins must hold only the base64 of a SHA-256 hash (32 bytes).");
		}

		if (tls.AllowUntrustedServerCertificate && tls.TrustMode != RestConfTrustMode.System)
		{
			failures.Add($"{prefix}Tls.AllowUntrustedServerCertificate is allowed with the trust mode System only.");
		}
	}

	// The canonical text, which is what the comparison at the handshake produces.
	private static bool IsPin(string? pin)
	{
		Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes + 1];
		return pin is not null && Convert.TryFromBase64String(pin, hash, out int written) && written == SHA256.HashSizeInBytes && Convert.ToBase64String(hash[..written]) == pin;
	}

	private static bool IsDeviceType(string? value) =>
		value is { Length: > 0 } && char.IsAsciiLetterLower(value[0]) && value.All(static character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '_');
}
