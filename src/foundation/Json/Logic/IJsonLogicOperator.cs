// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic;

/// <summary>
/// A custom JSON Logic operator.
/// </summary>
/// <remarks>
/// <para>
/// One instance serves every rule of an engine, so an implementation must be thread-safe and must not do I/O.
/// </para>
/// </remarks>
public interface IJsonLogicOperator
{
	/// <summary>
	/// Gets the operator name as rules write it.
	/// </summary>
	/// <value>A name that no other operator of the engine uses.</value>
	string Name { get; }

	/// <summary>
	/// Gets the other names the operator answers to.
	/// </summary>
	/// <value>The aliases; none by default.</value>
	IReadOnlyList<string> Aliases => [];

	/// <summary>
	/// Gets the fewest arguments the operator accepts.
	/// </summary>
	/// <value>The lower bound; 0 by default.</value>
	int MinArguments => 0;

	/// <summary>
	/// Gets the most arguments the operator accepts.
	/// </summary>
	/// <value>The upper bound; no bound by default.</value>
	int MaxArguments => int.MaxValue;

	/// <summary>
	/// Gets a value indicating whether the operator reads the current data.
	/// </summary>
	/// <value>
	/// <see langword="false"/> by default. An operator that returns <see langword="true"/> may use
	/// <see cref="JsonLogicArguments.Data"/> and <see cref="JsonLogicArguments.Evaluate(int, JsonNode?)"/>, and rules that use it
	/// report <see cref="JsonLogicRule.ReadsDataDynamically"/>.
	/// </value>
	bool ReadsData => false;

	/// <summary>
	/// Computes the value of one use of the operator.
	/// </summary>
	/// <param name="arguments">The arguments, each evaluated when it is read.</param>
	/// <returns>The value.</returns>
	/// <exception cref="JsonLogicException">Thrown when the arguments cannot be used.</exception>
	JsonNode? Evaluate(JsonLogicArguments arguments);
}
