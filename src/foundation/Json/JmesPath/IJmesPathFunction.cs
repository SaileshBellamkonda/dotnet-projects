// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath;

/// <summary>
/// A custom JMESPath function.
/// </summary>
/// <remarks>
/// <para>
/// One instance serves every expression of an engine, so an implementation must be thread-safe.
/// </para>
/// </remarks>
public interface IJmesPathFunction
{
	/// <summary>
	/// Gets the function name as expressions write it.
	/// </summary>
	/// <value>A name that no other function of the engine uses.</value>
	string Name { get; }

	/// <summary>
	/// Gets the fewest arguments the function accepts.
	/// </summary>
	/// <value>The lower bound; it is not negative.</value>
	int MinArguments { get; }

	/// <summary>
	/// Gets the most arguments the function accepts.
	/// </summary>
	/// <value>The upper bound; it is not below <see cref="MinArguments"/>, and <see cref="int.MaxValue"/> sets no bound.</value>
	int MaxArguments { get; }

	/// <summary>
	/// Computes the value of one call of the function.
	/// </summary>
	/// <param name="arguments">The arguments.</param>
	/// <returns>The value.</returns>
	/// <exception cref="JmesPathException">Thrown when the arguments cannot be used.</exception>
	JsonNode? Evaluate(JmesPathArguments arguments);
}
