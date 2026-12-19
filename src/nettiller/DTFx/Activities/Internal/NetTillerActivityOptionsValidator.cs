// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.DTFx.Activities.Internal;

/// <summary>
/// Validates <see cref="NetTillerActivityOptions"/> so that a misconfiguration surfaces when the options are first resolved.
/// </summary>
/// <remarks>
/// Every named instance (the unnamed default and each service key) is validated, and the failures of a named instance start with its
/// name in brackets (as those of <see cref="NetTillerOptions"/> do). Use with
/// <c>OptionsBuilder&lt;TOptions&gt;.ValidateOnStart</c> to catch misconfigurations at startup.
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IValidateOptions<NetTillerActivityOptions>, so it is not actually unused.")]
internal sealed class NetTillerActivityOptionsValidator : IValidateOptions<NetTillerActivityOptions>
{
	internal const int MAX_PAYLOAD_LENGTH = 4_194_304;
	internal const int MAX_BATCH_OUTPUT_LENGTH = 16_777_216;
	internal const int MAX_PARSED_RECORDS = 1_000_000;
	internal const int MAX_PARSED_LENGTH = 16_777_216;
	internal const int MAX_INLINE_TRANSFER_BYTES = 1_048_576;
	internal const int MAX_COMMANDS_PER_REQUEST = 10_000;
	internal static readonly TimeSpan MaxActivityTimeout = TimeSpan.FromHours(24);

	/// <summary>
	/// Validates the specified <see cref="NetTillerActivityOptions"/> instance.
	/// </summary>
	/// <param name="name">The name of the options instance being validated.</param>
	/// <param name="options">The options instance to validate.</param>
	/// <returns>A <see cref="ValidateOptionsResult"/> listing every violated rule, or success.</returns>
	public ValidateOptionsResult Validate(string? name, NetTillerActivityOptions options)
	{
		if (options is null)
		{
			return ValidateOptionsResult.Fail("Options instance is null.");
		}

		List<string> failures = [];

		if (options.ActivityTimeout <= TimeSpan.Zero || options.ActivityTimeout > MaxActivityTimeout)
		{
			failures.Add($"{nameof(options.ActivityTimeout)} must be greater than zero and at most {MaxActivityTimeout}.");
		}

		if (options.MaxOutputLength is < 1 or > MAX_PAYLOAD_LENGTH)
		{
			failures.Add($"{nameof(options.MaxOutputLength)} must be between 1 and {MAX_PAYLOAD_LENGTH}.");
		}

		if (options.MaxBatchOutputLength is < 1 or > MAX_BATCH_OUTPUT_LENGTH)
		{
			failures.Add($"{nameof(options.MaxBatchOutputLength)} must be between 1 and {MAX_BATCH_OUTPUT_LENGTH}.");
		}

		if (options.MaxParsedRecords is < 1 or > MAX_PARSED_RECORDS)
		{
			failures.Add($"{nameof(options.MaxParsedRecords)} must be between 1 and {MAX_PARSED_RECORDS}.");
		}

		if (options.MaxParsedLength is < 1 or > MAX_PARSED_LENGTH)
		{
			failures.Add($"{nameof(options.MaxParsedLength)} must be between 1 and {MAX_PARSED_LENGTH}.");
		}

		if (options.MaxConfigLength is < 1 or > MAX_PAYLOAD_LENGTH)
		{
			failures.Add($"{nameof(options.MaxConfigLength)} must be between 1 and {MAX_PAYLOAD_LENGTH}.");
		}

		if (options.MaxInlineTransferBytes is < 0 or > MAX_INLINE_TRANSFER_BYTES)
		{
			failures.Add($"{nameof(options.MaxInlineTransferBytes)} must be between 0 and {MAX_INLINE_TRANSFER_BYTES}.");
		}

		if (options.MaxCommandsPerRequest is < 1 or > MAX_COMMANDS_PER_REQUEST)
		{
			failures.Add($"{nameof(options.MaxCommandsPerRequest)} must be between 1 and {MAX_COMMANDS_PER_REQUEST}.");
		}

		if (options.ConfigHashKey is not null)
		{
			bool usable = NetTillerRequestValidation.TryDecodeConfigHashKey(options.ConfigHashKey, out byte[]? key);
			if (key is not null)
			{
				CryptographicOperations.ZeroMemory(key);
			}

			if (!usable)
			{
				// The message never quotes the key, however wrong it is.
				failures.Add($"{nameof(options.ConfigHashKey)} must be base64 text of at least {ConfigHash.MINIMUM_KEY_LENGTH} bytes, or unset.");
			}
		}

		if (failures.Count == 0)
		{
			return ValidateOptionsResult.Success;
		}

		string prefix = string.IsNullOrEmpty(name) || string.Equals(name, Options.DefaultName, StringComparison.Ordinal) ? string.Empty : $"[{name}] ";
		return ValidateOptionsResult.Fail(failures.Select(failure => prefix + failure));
	}
}
