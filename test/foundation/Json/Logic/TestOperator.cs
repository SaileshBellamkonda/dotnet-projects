// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic;

/// <summary>
/// A custom operator whose behaviour a test supplies.
/// </summary>
/// <param name="name">The operator name.</param>
/// <param name="body">What the operator computes.</param>
internal sealed class TestOperator(string name, TestOperator.Body body) : IJsonLogicOperator
{
	/// <summary>
	/// Computes the value of one use of the operator.
	/// </summary>
	/// <param name="arguments">The arguments of the use.</param>
	/// <returns>The value.</returns>
	internal delegate JsonNode? Body(JsonLogicArguments arguments);

	public string Name => name;

	public IReadOnlyList<string> Aliases { get; init; } = [];

	public int MinArguments { get; init; }

	public int MaxArguments { get; init; } = int.MaxValue;

	public bool ReadsData { get; init; }

	public JsonNode? Evaluate(JsonLogicArguments arguments)
		=> body(arguments);
}
