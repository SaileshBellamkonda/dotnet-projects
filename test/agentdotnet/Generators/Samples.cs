// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Annotations;

namespace GoldBull.AgentDotNet.Generators;

/// <summary>A refinement struct: a whole number above zero.</summary>
[Refinement(nameof(IsPositive))]
internal readonly partial record struct Positive
{
	private static bool IsPositive(int value) => value > 0;
}

/// <summary>A refinement class over a reference type.</summary>
[Refinement(nameof(HasAt))]
internal sealed partial class Address
{
	private static bool HasAt(string value) => value is not null && value.Contains('@', StringComparison.Ordinal);
}
