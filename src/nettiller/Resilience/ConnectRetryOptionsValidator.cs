// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Validates <see cref="ConnectRetryOptions"/> for every credential domain (the options name is the service key).
/// </summary>
/// <remarks>
/// <para>
/// All failures are reported together, each prefixed with the credential domain when it is a keyed one. A message names the option and its limits, never the value.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IValidateOptions<ConnectRetryOptions>, so it is not actually unused.")]
internal sealed class ConnectRetryOptionsValidator : IValidateOptions<ConnectRetryOptions>
{
	private static readonly TimeSpan _maxDelayLimit = TimeSpan.FromMinutes(5);

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, ConnectRetryOptions options)
	{
		if (options is null)
		{
			return ValidateOptionsResult.Fail("ConnectRetryOptions instance is null.");
		}

		string prefix = string.IsNullOrEmpty(name) || string.Equals(name, Options.DefaultName, StringComparison.Ordinal)
			? string.Empty
			: $"[{name}] ";
		List<string> failures = [];
		void Fail(string message) => failures.Add(prefix + message);

		if (options.MaxAttempts is < 1 or > ConnectRetryOptions.MAX_ATTEMPTS_LIMIT)
		{
			Fail($"MaxAttempts must be from 1 to {ConnectRetryOptions.MAX_ATTEMPTS_LIMIT}.");
		}

		if (options.InitialDelay < TimeSpan.Zero || options.InitialDelay > options.MaxDelay)
		{
			Fail("InitialDelay must be zero or positive and at most MaxDelay.");
		}

		if (options.MaxDelay > _maxDelayLimit)
		{
			Fail("MaxDelay must be at most five minutes.");
		}

		if (options.JitterPercent is < 0 or > 100)
		{
			Fail("JitterPercent must be from 0 to 100.");
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
}
