// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Rest.Internal;
using GoldBull.Workflow.Store;

namespace GoldBull.Workflow.Steps.Rest.Published;

/// <summary>The version of a published operation that a step name and version address.</summary>
internal readonly record struct RestPublishedName(string Connector, string Operation, int Version)
{
	// The name is the text a workflow asked for, so only the one spelling of a version is accepted.
	public static bool TryParse(string stepName, string? stepVersion, string prefix, out RestPublishedName name)
	{
		name = default;
		if (!stepName.StartsWith(prefix, StringComparison.Ordinal)
			|| stepVersion is not ['V', >= '1' and <= '9', ..]
			|| !int.TryParse(stepVersion.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int version))
		{
			return false;
		}

		return TryCreate(stepName[prefix.Length..].Split('/'), version, out name);
	}

	public static bool IsValid(string? connector, string? operation, int version)
		=> version >= 1 && WorkflowConnectorLimits.IsValidName(connector) && RestDefinitionRules.IsName(operation, RestDefinitionRules.MAX_OPERATION_NAME);

	private static bool TryCreate(string[] parts, int version, out RestPublishedName name)
	{
		bool valid = parts.Length == 2 && IsValid(parts[0], parts[1], version);
		name = valid ? new RestPublishedName(parts[0], parts[1], version) : default;
		return valid;
	}
}
