// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// Validates <see cref="PostgreSqlApiKeyStoreOptions"/> when the host starts.
/// </summary>
/// <remarks>
/// <para>
/// It also refuses a platform without HMAC-SHA3-256, so that such a host fails at startup rather than on the first request
/// that carries a key. No failure message quotes a configured value.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container as IValidateOptions<PostgreSqlApiKeyStoreOptions>.")]
internal sealed class PostgreSqlApiKeyStoreOptionsValidator : IValidateOptions<PostgreSqlApiKeyStoreOptions>
{
	/// <summary>Why a platform without HMAC-SHA3-256 cannot host the store, and where it can run.</summary>
	internal const string UNSUPPORTED_PLATFORM_MESSAGE =
		"The PostgreSQL API key store hashes keys with HMAC-SHA3-256, which this platform does not provide (HMACSHA3_256.IsSupported is false). "
		+ "Host it on Linux with OpenSSL 1.1.1 or later, or on Windows build 25324 or later (Windows 11 24H2, Windows Server 2025). "
		+ "macOS, Windows Server 2022 and earlier Windows releases cannot host it; use the keys configured in WorkflowApi:Authentication:ApiKeys there instead.";

	private const int MIN_PEPPER_BYTES = 32;
	private const int MAX_ACCEPTED_PEPPERS = 3;
	private const string PEPPER_RULE = " is required: at least 32 random bytes as base64.";

	private readonly bool _isSupported;

	/// <summary>Initializes a new instance of the <see cref="PostgreSqlApiKeyStoreOptionsValidator"/> class for this platform.</summary>
	/// <remarks>Public because the dependency injection container activates public constructors only.</remarks>
	public PostgreSqlApiKeyStoreOptionsValidator()
		: this(HMACSHA3_256.IsSupported)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="PostgreSqlApiKeyStoreOptionsValidator"/> class.</summary>
	/// <param name="isSupported">Whether the platform provides HMAC-SHA3-256.</param>
	internal PostgreSqlApiKeyStoreOptionsValidator(bool isSupported) => _isSupported = isSupported;

	/// <summary>Decodes a configured pepper, applying the rule every pepper obeys.</summary>
	/// <param name="value">The configured base64 text.</param>
	/// <param name="pepper">The decoded bytes, or an empty array when the value breaks the rule.</param>
	/// <returns><see langword="true"/> when the value is base64 of at least 32 bytes.</returns>
	internal static bool TryDecodePepper(string? value, out byte[] pepper)
	{
		pepper = [];
		if (string.IsNullOrWhiteSpace(value))
		{
			return false;
		}

		byte[] buffer = new byte[(value.Length / 4 * 3) + 3];
		if (!Convert.TryFromBase64String(value, buffer, out int written) || written < MIN_PEPPER_BYTES)
		{
			return false;
		}

		pepper = buffer[..written];
		return true;
	}

	/// <inheritdoc />
	public ValidateOptionsResult Validate(string? name, PostgreSqlApiKeyStoreOptions options)
	{
		if (options is null)
		{
			return ValidateOptionsResult.Fail("PostgreSqlApiKeyStoreOptions instance is null.");
		}

		List<string> failures = [];
		if (!_isSupported)
		{
			failures.Add(UNSUPPORTED_PLATFORM_MESSAGE);
		}

		if (!TryDecodePepper(options.Pepper, out _))
		{
			failures.Add("PostgreSqlApiKeyStoreOptions.Pepper" + PEPPER_RULE);
		}

		if (options.PepperVersion < 1)
		{
			failures.Add("PostgreSqlApiKeyStoreOptions.PepperVersion must be 1 or more.");
		}

		ValidateAcceptedPeppers(options, failures);

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}

	private static void ValidateAcceptedPeppers(PostgreSqlApiKeyStoreOptions options, List<string> failures)
	{
		IReadOnlyList<PostgreSqlApiKeyStorePepper> accepted = options.AcceptedPeppers;
		if (accepted is null)
		{
			failures.Add("PostgreSqlApiKeyStoreOptions.AcceptedPeppers must not be null.");
			return;
		}

		if (accepted.Count > MAX_ACCEPTED_PEPPERS)
		{
			failures.Add($"PostgreSqlApiKeyStoreOptions.AcceptedPeppers holds more than {MAX_ACCEPTED_PEPPERS} entries.");
			return;
		}

		HashSet<short> versions = [options.PepperVersion];
		for (int i = 0; i < accepted.Count; i++)
		{
			string path = $"PostgreSqlApiKeyStoreOptions.AcceptedPeppers[{i}]";
			PostgreSqlApiKeyStorePepper entry = accepted[i];
			if (entry is null)
			{
				failures.Add(path + " must not be null.");
				continue;
			}

			if (entry.Version < 1 || !versions.Add(entry.Version))
			{
				failures.Add(path + ".Version must be 1 or more and differ from PepperVersion and from every other accepted version.");
			}

			if (!TryDecodePepper(entry.Value, out _))
			{
				failures.Add(path + ".Value" + PEPPER_RULE);
			}
		}
	}
}
