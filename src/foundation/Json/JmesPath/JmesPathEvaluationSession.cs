// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath;

/// <summary>Evaluates several expressions against one document under one work limit.</summary>
/// <remarks>
/// <para>
/// <see cref="JmesPathExpression.Evaluate(JsonElement)"/> gives every evaluation the whole
/// <see cref="JmesPathOptions.MaxWork"/>. A session counts the work of all its evaluations together, so a caller that takes
/// many expressions from input, such as the placeholders of a template, bounds them as a whole. The limit that applies is
/// that of the expression being evaluated.
/// </para>
/// <para>A session is not safe for concurrent use. The document must stay alive and unchanged while it is used.</para>
/// </remarks>
/// <param name="document">The document.</param>
public sealed class JmesPathEvaluationSession(JsonElement document)
{
	private long _work;

	/// <summary>Evaluates an expression against the document of the session.</summary>
	/// <param name="expression">The expression.</param>
	/// <returns>The result, a node without a parent, or <see langword="null"/> when nothing matches.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="expression"/> is <see langword="null"/>.</exception>
	/// <exception cref="JmesPathException">
	/// Thrown when the evaluation fails or exceeds a limit, the work limit also when the earlier evaluations used it up.
	/// </exception>
	public JsonNode? Evaluate(JmesPathExpression expression)
	{
		ArgumentNullException.ThrowIfNull(expression);
		return expression.Evaluate(document, ref _work);
	}
}
