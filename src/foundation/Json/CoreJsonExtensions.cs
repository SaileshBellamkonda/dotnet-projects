// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.JmesPath;

namespace GoldBull.Json;

/// <summary>
/// Provides extension methods for advanced JSON processing using JMESPath query evaluation.
/// </summary>
/// <remarks>
/// Enables JMESPath-based queries and transformations on JSON strings for dynamic data extraction, filtering, and projection.
/// The evaluation is bounded by the limits of <see cref="JmesPathEngine.Default"/>, so a hostile document or expression is refused
/// with an exception instead of exhausting the process.
/// </remarks>
public static class CoreJsonExtensions
{
	/// <summary>
	/// Evaluates a JMESPath expression against a JSON document, with the built-in functions.
	/// </summary>
	/// <param name="json">The document as JSON text.</param>
	/// <param name="expression">The expression.</param>
	/// <returns>The result as compact JSON text; <c>null</c> when nothing matches.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="json"/> or <paramref name="expression"/> is <see langword="null"/>.</exception>
	/// <exception cref="System.Text.Json.JsonException">Thrown when <paramref name="json"/> is not valid JSON or is nested too deeply.</exception>
	/// <exception cref="JmesPathException">Thrown when the expression cannot be parsed or evaluated, or exceeds a limit.</exception>
	/// <remarks>
	/// <para>
	/// The evaluation only uses the processor, so it is synchronous. To use custom functions, parse the expression with an
	/// <see cref="IJmesPathEngine"/> that has them.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// string result = json.JsonEvaluate("users[?age &gt; `26`].name");
	/// </code>
	/// </example>
	public static string JsonEvaluate(this string json, string expression)
	{
		ArgumentNullException.ThrowIfNull(json);
		return JmesPathExpression.Parse(expression).EvaluateJson(json);
	}
}
