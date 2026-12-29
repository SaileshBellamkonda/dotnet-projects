// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.OpsRotaPlus.Workflow.Escalation;

using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow.Internal;

/// <summary>
/// Stops a host that escalates without a way to reach anybody when a policy reaches nobody.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by dependency injection.")]
internal sealed class OpsRotaPlusEscalationOptionsValidator(IServiceProvider services) : IValidateOptions<OpsRotaPlusStepsOptions>
{
	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, OpsRotaPlusStepsOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		List<string> failures = [];

		if (!options.AllowNoFallbackGroup)
		{
			if (options.FallbackGroupId is null || options.FallbackGroupId == Guid.Empty)
			{
				failures.Add("FallbackGroupId is not set. Set it, or set AllowNoFallbackGroup.");
			}

			if (options.FallbackChannels.Count == 0)
			{
				failures.Add("FallbackChannels is empty. Add a channel, or set AllowNoFallbackGroup.");
			}
		}

		failures.AddRange(options.FallbackChannels
			.Distinct()
			.Where(channel => Enum.IsDefined(channel) && !EscalationSender.IsConfigured(services, options, channel))
			.Select(channel => $"FallbackChannels holds {channel}, for which no service is registered under the service key of the options."));

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
}
