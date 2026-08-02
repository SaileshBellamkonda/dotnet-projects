// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath;

/// <summary>
/// Parses JMESPath expressions that may call the built-in and a fixed set of custom functions.
/// </summary>
/// <remarks>
/// <para>
/// This is the contract that dependency injection hands out, so a host can decorate or replace the engine. Implementations
/// are thread-safe.
/// </para>
/// </remarks>
public interface IJmesPathEngine
{
	/// <summary>
	/// Parses an expression.
	/// </summary>
	/// <param name="expression">The expression text.</param>
	/// <returns>The parsed expression.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="expression"/> is <see langword="null"/>.</exception>
	/// <exception cref="JmesPathException">Thrown when the expression cannot be parsed or exceeds a limit.</exception>
	JmesPathExpression Parse(string expression);

	/// <summary>
	/// Parses an expression and reports one that is not valid instead of throwing.
	/// </summary>
	/// <param name="expression">The expression text.</param>
	/// <param name="result">The parsed expression, or <see langword="null"/> when it is not valid.</param>
	/// <param name="error">What is wrong with the expression, or <see langword="null"/> when it is valid.</param>
	/// <returns><see langword="true"/> when the expression is valid.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="expression"/> is <see langword="null"/>.</exception>
	[SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "The parameter holds the error of the failed parse; no other name says it as plainly.")]
	bool TryParse(string expression, [NotNullWhen(true)] out JmesPathExpression? result, [NotNullWhen(false)] out JmesPathException? error);
}
