// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Validates <see cref="SshOptions"/> and reports every problem at once.
/// </summary>
/// <remarks>
/// <para>
/// Messages are fixed text: they name the member and, for a pin, the key of the entry, and never a fingerprint, a password or a key. Whether an endpoint has a pin is not decided here
/// (the options do not know the devices); the transport refuses a device without one before it opens a socket.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IValidateOptions<SshOptions>.")]
internal sealed partial class SshOptionsValidator : IValidateOptions<SshOptions>
{
	private const int MAX_PORT = 65535;

	/// <summary>Matches an unpadded base64 SHA-256 fingerprint (32 bytes encode to 43 characters).</summary>
	[GeneratedRegex(@"\A[A-Za-z0-9+/]{43}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	internal static partial Regex FingerprintFormat();

	/// <summary>Splits the value of a pin into its fingerprints: separated by commas, semicolons or white space.</summary>
	/// <param name="value">The value of a <see cref="SshOptions.HostKeyFingerprints"/> entry.</param>
	/// <returns>The fingerprints as written, without empty elements.</returns>
	internal static string[] SplitFingerprints(string value)
	{
		ArgumentNullException.ThrowIfNull(value);

		return value.Split([',', ';', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
	}

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, SshOptions options)
	{
		if (options is null)
		{
			return ValidateOptionsResult.Fail("SshOptions instance is null.");
		}

		string prefix = string.IsNullOrEmpty(name) || string.Equals(name, Options.DefaultName, StringComparison.Ordinal)
			? string.Empty
			: $"[{name}] ";
		List<string> failures = [];
		void Fail(string message) => failures.Add(prefix + message);

		if (!Enum.IsDefined(options.HostKeyVerification))
		{
			Fail("HostKeyVerification is not a defined mode.");
		}

		if (options.DefaultPort is < 1 or > MAX_PORT)
		{
			Fail($"DefaultPort must be from 1 to {MAX_PORT}.");
		}

		if (options.KeepAliveInterval < TimeSpan.Zero || options.KeepAliveInterval > TimeSpan.FromMilliseconds(int.MaxValue))
		{
			Fail("KeepAliveInterval must be zero (disabled) or a positive interval of at most int.MaxValue milliseconds.");
		}

		if (options.MaxConcurrentChannels is < 1 or > SshOptions.MAX_ALLOWED_CONCURRENT_CHANNELS)
		{
			Fail($"MaxConcurrentChannels must be from 1 to {SshOptions.MAX_ALLOWED_CONCURRENT_CHANNELS}.");
		}

		ValidateFingerprints(options, Fail);
		ValidateJumpHost(options, Fail);

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}

	private static void ValidateFingerprints(SshOptions options, Action<string> fail)
	{
		foreach ((string endpoint, string value) in options.HostKeyFingerprints)
		{
			if (string.IsNullOrWhiteSpace(endpoint))
			{
				fail("HostKeyFingerprints contains an entry with a blank host name.");
				continue;
			}

			string[] fingerprints = string.IsNullOrWhiteSpace(value) ? [] : SplitFingerprints(value);
			if (fingerprints.Length == 0
				|| fingerprints.Any(static fingerprint => !FingerprintFormat().IsMatch(HostKeyPins.NormalizeFingerprint(fingerprint))))
			{
				fail($"HostKeyFingerprints['{endpoint}'] is not a SHA-256 fingerprint (43 base64 characters, optionally prefixed with 'SHA256:'), or a list of them separated by commas.");
			}
		}
	}

	private static void ValidateJumpHost(SshOptions options, Action<string> fail)
	{
		SshJumpHostOptions? jump = options.JumpHost;
		if (jump is null)
		{
			return;
		}

		bool anyDetail = !string.IsNullOrEmpty(jump.Username)
			|| !string.IsNullOrEmpty(jump.Password)
			|| !string.IsNullOrEmpty(jump.PrivateKey)
			|| !string.IsNullOrEmpty(jump.PrivateKeyPath);

		if (string.IsNullOrWhiteSpace(jump.Host))
		{
			if (anyDetail)
			{
				fail("JumpHost.Host is required when other JumpHost settings are provided.");
			}

			return;
		}

		if (jump.Port is < 1 or > MAX_PORT)
		{
			fail($"JumpHost.Port {jump.Port} is out of range (1-{MAX_PORT}).");
		}

		if (string.IsNullOrWhiteSpace(jump.Username))
		{
			fail("JumpHost.Username is required.");
		}

		if (string.IsNullOrEmpty(jump.Password) && string.IsNullOrEmpty(jump.PrivateKey) && string.IsNullOrEmpty(jump.PrivateKeyPath))
		{
			fail("JumpHost needs a Password, PrivateKey, or PrivateKeyPath.");
		}

		if (!string.IsNullOrEmpty(jump.PrivateKeyPassphrase) && string.IsNullOrEmpty(jump.PrivateKey) && string.IsNullOrEmpty(jump.PrivateKeyPath))
		{
			fail("JumpHost.PrivateKeyPassphrase is set but neither PrivateKey nor PrivateKeyPath is.");
		}

		if (options.HostKeyVerification == SshHostKeyVerificationMode.Strict
			&& jump.Port is >= 1 and <= MAX_PORT
			&& !HostKeyPins.Contains(options.HostKeyFingerprints, jump.Host.Trim(), jump.Port))
		{
			fail($"HostKeyVerification is Strict but HostKeyFingerprints has no entry for the jump host '{jump.Host.Trim()}' (neither '{HostKeyPins.EndpointKey(jump.Host.Trim(), jump.Port)}', '{HostKeyPins.ConfigurationEndpointKey(jump.Host.Trim(), jump.Port)}', nor '{jump.Host.Trim()}').");
		}
	}
}
