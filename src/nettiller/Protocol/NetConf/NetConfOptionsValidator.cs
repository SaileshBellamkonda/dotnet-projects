// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Validates <see cref="NetConfOptions"/> and reports every problem at once.
/// </summary>
/// <remarks>Messages are fixed text: they name the member and never a value.</remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IValidateOptions<NetConfOptions>.")]
internal sealed class NetConfOptionsValidator : IValidateOptions<NetConfOptions>
{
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

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}

	private static void ValidateTimeout(TimeSpan value, string member, string prefix, List<string> failures)
	{
		if (value <= TimeSpan.Zero || value > _maxTimeout)
		{
			failures.Add($"{prefix}{member} must be more than zero and at most one hour.");
		}
	}
}
