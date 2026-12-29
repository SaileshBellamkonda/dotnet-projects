// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Alerts;

using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow.Internal;

/// <summary>
/// Refuses source settings that would leave deliveries unread or unrouted, so that a host with one does not start.
/// </summary>
/// <remarks>The JMESPath expressions of the generic format are checked when a delivery is read, not here.</remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by dependency injection.")]
internal sealed class OpsRotaPlusIntakeOptionsValidator(IOptions<OpsRotaPlusStepsOptions> steps) : IValidateOptions<OpsRotaPlusIntakeOptions>
{
	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, OpsRotaPlusIntakeOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		List<string> failures = [];

		if (options.Sources.Count == 0)
		{
			failures.Add("Sources is empty, so every delivery would be refused.");
		}

		// The fallback group is a group of users and cannot hold an alert, so the failure alert needs an assignment group.
		if (options.FailureAssignmentGroupId == Guid.Empty || (options.FailureAssignmentGroupId is null && !steps.Value.AllowNoFallbackGroup))
		{
			failures.Add("FailureAssignmentGroupId is not set, so nobody would be told about a delivery that cannot be applied. Set it, or set AllowNoFallbackGroup.");
		}

		foreach ((string hook, AlertSourceOptions source) in options.Sources)
		{
			Require(Enum.IsDefined(source.Format), "Format is not a format.");
			Require(Enum.IsDefined(source.GroupBy), "GroupBy is not a grouping.");
			Require(source.Format != AlertFormat.Generic || !string.IsNullOrWhiteSpace(source.Generic.KeyPath), "Generic.KeyPath is required.");
			Require(!string.IsNullOrWhiteSpace(source.SeverityLabel), "SeverityLabel must not be blank.");
			Require(source.DefaultSeverity is not { } severity || Enum.IsDefined(severity), "DefaultSeverity is not a severity.");
			Require(source.DefaultAssignmentGroup != Guid.Empty, "DefaultAssignmentGroup must not be empty.");
			Require(source.DefaultAssignmentGroup is not null || source.Rules.Count > 0, "A default assignment group or a rule is required.");

			for (int index = 0; index < source.Rules.Count; index++)
			{
				Require(source.Rules[index].AssignmentGroupId != Guid.Empty, $"Rule {index} has no assignment group.");
				Require(IsCondition(source.Rules[index].Condition), $"Rule {index} is not a JSON Logic object with one operator.");
			}

			void Require(bool holds, string failure)
			{
				if (!holds)
				{
					failures.Add($"Sources[{hook}]: {failure}");
				}
			}
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}

	// As routing reads a condition: anything but an object with one operator would be a literal that matches every alert.
	private static bool IsCondition(string condition)
	{
		try
		{
			if (JsonNode.Parse(condition) is not JsonObject { Count: 1 } rule)
			{
				return false;
			}

			_ = JsonLogicEngine.Default.Parse(rule);
			return true;
		}
		catch (Exception exception) when (exception is JsonException or JsonLogicException or ArgumentException)
		{
			return false;
		}
	}
}
