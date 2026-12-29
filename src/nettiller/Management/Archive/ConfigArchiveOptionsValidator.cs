// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Management.Archive;

// The messages are fixed: they quote no key, pattern or device type.
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container as an IValidateOptions.")]
internal sealed class ConfigArchiveOptionsValidator : IValidateOptions<ConfigArchiveOptions>
{
	public ValidateOptionsResult Validate(string? name, ConfigArchiveOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		List<string> failures = [];
		if (!options.HashKey.IsEmpty && options.HashKey.Length < ConfigHash.MINIMUM_KEY_LENGTH)
		{
			failures.Add(string.Create(CultureInfo.InvariantCulture, $"ConfigArchiveOptions.HashKey must be empty or at least {ConfigHash.MINIMUM_KEY_LENGTH} bytes."));
		}

		if (options.MaxTextChars < 1)
		{
			failures.Add("ConfigArchiveOptions.MaxTextChars must be at least 1.");
		}

		if (options.MaxDriftHunks < 0 || options.MaxDriftLines < 0)
		{
			failures.Add("ConfigArchiveOptions.MaxDriftHunks and MaxDriftLines must not be negative.");
		}

		if (!ArePatternsUsable(options))
		{
			failures.Add("A pattern of ConfigArchiveOptions.UncoveredPlatforms is missing or is not a usable regular expression.");
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}

	// The patterns are tried the way a capture applies them, so that a bad one stops the start and not the first capture.
	private static bool ArePatternsUsable(ConfigArchiveOptions options)
	{
		foreach (IList<string>? patterns in options.UncoveredPlatforms.Values)
		{
			if (patterns is null || patterns.Any(static pattern => pattern is null))
			{
				return false;
			}

			try
			{
				_ = ConfigRedactor.Redact("probe", [.. patterns.Where(static pattern => !string.IsNullOrWhiteSpace(pattern))]);
			}
			catch (ArgumentException)
			{
				return false;
			}
		}

		return true;
	}
}
