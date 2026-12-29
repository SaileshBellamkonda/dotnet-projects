// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

// The JSON of a rule pack as it is written, before anything in it is checked. Each rule stays an element until it is read on its own, so that a refusal can name it.

/// <summary>A rule pack as it is written.</summary>
internal sealed record RulePackDocument
{
	public string? Id { get; init; }

	public string? Version { get; init; }

	public List<JsonElement>? Rules { get; init; }
}

/// <summary>A rule as it is written.</summary>
internal sealed record RuleDocument
{
	public string? Id { get; init; }

	public string? Title { get; init; }

	public string? Severity { get; init; }

	public AppliesToDocument? AppliesTo { get; init; }

	public CheckDocument? Check { get; init; }

	public string? Remediation { get; init; }

	public List<string?>? References { get; init; }
}

/// <summary>The lists of <c>appliesTo</c> as they are written.</summary>
internal sealed record AppliesToDocument
{
	public List<string?>? DeviceTypes { get; init; }

	public List<string?>? Roles { get; init; }

	public List<string?>? Sites { get; init; }

	public List<string?>? Tags { get; init; }

	public List<string?>? ExcludedDevices { get; init; }
}

/// <summary>A check as it is written.</summary>
internal sealed record CheckDocument
{
	public string? Kind { get; init; }

	public string? Literal { get; init; }

	public string? Regex { get; init; }

	public bool? RequireSection { get; init; }

	public LineDocument? When { get; init; }

	public List<CheckDocument?>? Checks { get; init; }

	public List<LineDocument?>? Lines { get; init; }
}

/// <summary>A line pattern as it is written: a line of an ordered or absent check, or the condition of a section check.</summary>
internal sealed record LineDocument
{
	public string? Literal { get; init; }

	public string? Regex { get; init; }
}

/// <summary>The generated serializer of a rule pack. Member names are written as they are here, in camel case, and a member that is not one of them is refused.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(RulePackDocument))]
[JsonSerializable(typeof(RuleDocument))]
internal sealed partial class RulePackJsonContext : JsonSerializerContext;
