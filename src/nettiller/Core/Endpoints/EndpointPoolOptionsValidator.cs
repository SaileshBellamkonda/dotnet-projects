// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// Validates <see cref="EndpointPoolOptions"/>. It reports all failures together and repeats no value.
/// </summary>
#pragma warning disable GBNP0003 // the validator of the experimental endpoint options
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container as an IValidateOptions<EndpointPoolOptions>.")]
internal sealed class EndpointPoolOptionsValidator : IValidateOptions<EndpointPoolOptions>
{
	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, EndpointPoolOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		string prefix = string.IsNullOrEmpty(name) ? string.Empty : $"[{name}] ";
		List<string> failures = [];
		foreach (KeyValuePair<string, int> entry in options.Capacity)
		{
			if (!ProtocolKeys.IsValid(ProtocolKeys.Fold(entry.Key)))
			{
				failures.Add($"{prefix}Endpoints:Capacity['{entry.Key}'] does not name a protocol: a key is 1 to 32 ASCII letters, digits or hyphens that start with a letter.");
			}
			else if (entry.Value < 1)
			{
				failures.Add($"{prefix}Endpoints:Capacity['{entry.Key}'] must be at least 1.");
			}
		}

		if (options.PoolIdleTimeout < TimeSpan.FromSeconds(1) || options.PoolIdleTimeout > TimeSpan.FromDays(1))
		{
			failures.Add($"{prefix}Endpoints:PoolIdleTimeout must be from one second to 24 hours.");
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
}
#pragma warning restore GBNP0003
