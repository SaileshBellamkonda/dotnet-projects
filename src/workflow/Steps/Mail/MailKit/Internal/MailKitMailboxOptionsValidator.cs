// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail.Internal;

/// <summary>Refuses limits that cannot be used, and a host without the connection services the mailbox steps need.</summary>
/// <param name="services">Says whether the host has the connection services.</param>
internal sealed class MailKitMailboxOptionsValidator(IServiceProviderIsService services) : IValidateOptions<MailKitMailboxOptions>
{
	private const int MOST_SEARCH_RESULTS = 10_000;
	private const int MOST_MESSAGE_BYTES = 256 * 1024 * 1024;

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, MailKitMailboxOptions options)
	{
		List<string> failures = [];
		if (!(services.IsService(typeof(IConnectionSource)) && services.IsService(typeof(IConnectionSecrets))
			&& services.IsService(typeof(IConnectionRedactor)) && services.IsService(typeof(IConnectionAccessTokenProvider))))
		{
			failures.Add("The mailbox steps need the connection services: call AddConnections.");
		}

		if (!options.AllowedRoots.All(static root => Path.IsPathFullyQualified(root)))
		{
			failures.Add("MailKitMailboxOptions.AllowedRoots must hold absolute paths.");
		}

		if (options.MaxSearchResults is < 1 or > MOST_SEARCH_RESULTS)
		{
			failures.Add($"MailKitMailboxOptions.MaxSearchResults has to be from 1 to {MOST_SEARCH_RESULTS}.");
		}

		if (options.MaxMessageBytes is < 1 or > MOST_MESSAGE_BYTES)
		{
			failures.Add($"MailKitMailboxOptions.MaxMessageBytes has to be from 1 to {MOST_MESSAGE_BYTES}.");
		}

		if (options.MaxBodyCharacters < 1)
		{
			failures.Add("MailKitMailboxOptions.MaxBodyCharacters has to be positive.");
		}

		if (options.Timeout <= TimeSpan.Zero || options.Timeout > TimeSpan.FromDays(1))
		{
			failures.Add("MailKitMailboxOptions.Timeout has to be positive and at most a day.");
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
}
