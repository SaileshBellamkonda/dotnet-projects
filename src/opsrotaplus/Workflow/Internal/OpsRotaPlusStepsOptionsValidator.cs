// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow.Internal;

/// <summary>
/// Refuses step options outside their ranges, so that a host with a wrong one does not start.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by dependency injection.")]
internal sealed class OpsRotaPlusStepsOptionsValidator : IValidateOptions<OpsRotaPlusStepsOptions>
{
	private const int MAX_REPEATS_CAP = 10;

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, OpsRotaPlusStepsOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		List<string> failures = [];

		Require(options.MaxRepeats is >= 0 and <= MAX_REPEATS_CAP, $"MaxRepeats must be from 0 to {MAX_REPEATS_CAP}.");
		Require(options.MaxReassignments >= 0, "MaxReassignments must not be negative.");
		Require(options.MaxRecipientsPerLevel > 0, "MaxRecipientsPerLevel must be above zero.");
		Require(options.SendTimeout > TimeSpan.Zero, "SendTimeout must be above zero.");
		Require(options.DeliveryCheckAfter > TimeSpan.Zero, "DeliveryCheckAfter must be above zero.");
		Require(options.MaxAlertDataBytes > 0, "MaxAlertDataBytes must be above zero.");
		Require(options.SlaWarnPercent is > 0 and < 100, "SlaWarnPercent must be from 1 to 99.");
		Require(options.SlaRecheckInterval > TimeSpan.Zero, "SlaRecheckInterval must be above zero.");
		Require(options.DeadlineSourceTimeout > TimeSpan.Zero, "DeadlineSourceTimeout must be above zero.");
		Require(options.SlaSourceStaleAfter > TimeSpan.Zero, "SlaSourceStaleAfter must be above zero.");
		Require(Enum.IsDefined(options.DefaultSeverity), "DefaultSeverity is not a severity.");
		Require(options.FallbackChannels.All(Enum.IsDefined), "FallbackChannels holds a value that is not a channel.");
		Require(!options.AllowedAutomationWorkflows.Any(string.IsNullOrWhiteSpace), "AllowedAutomationWorkflows holds a blank name.");
		Require(!options.SlackChannels.Values.Any(string.IsNullOrWhiteSpace), "SlackChannels holds a blank channel id.");

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);

		void Require(bool holds, string failure)
		{
			if (!holds)
			{
				failures.Add(failure);
			}
		}
	}
}
