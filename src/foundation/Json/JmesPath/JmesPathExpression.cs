// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.Json.Internal;
using GoldBull.Json.JmesPath.Internal;

namespace GoldBull.Json.JmesPath;

/// <summary>
/// A parsed JMESPath expression that can be evaluated many times.
/// </summary>
/// <remarks>
/// <para>
/// An expression is immutable and thread-safe. It neither keeps nor changes the documents it is evaluated against, and a
/// document must not be changed while an evaluation runs.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// JmesPathExpression expression = JmesPathExpression.Parse("users[?age &gt; `26`].name");
/// string result = expression.EvaluateJson("{\"users\":[{\"name\":\"John\",\"age\":30}]}");
/// // ["John"]
/// </code>
/// </example>
public sealed class JmesPathExpression
{
	private readonly SyntaxNode _root;
	private readonly JmesPathOptions _options;
	private readonly IReadOnlyDictionary<string, IJmesPathFunction> _functions;
	private JmesPathAnalysis? _analysis;
	private object? _analysisLock;

	internal JmesPathExpression(SyntaxNode root, JmesPathOptions options, IReadOnlyDictionary<string, IJmesPathFunction> functions)
	{
		_root = root;
		_options = options;
		_functions = functions;
	}

	/// <summary>
	/// Gets what the expression calls, whether it reads the document and how large it is.
	/// </summary>
	/// <value>Computed when first read, without evaluating anything, and then kept.</value>
	/// <exception cref="JmesPathException">
	/// Thrown when the calling thread has too little stack left for the depth of the expression; a later read tries again.
	/// </exception>
	// Not Lazy<T>, which keeps an exception for good, and the expression is shared through the engine's cache.
	public JmesPathAnalysis Analysis
		=> Volatile.Read(ref _analysis)
			?? LazyInitializer.EnsureInitialized(ref _analysis, ref _analysisLock, () => ExpressionAnalysis.Of(_root, _functions));

	/// <summary>
	/// Parses an expression with the built-in functions of <see cref="JmesPathEngine.Default"/>.
	/// </summary>
	/// <param name="expression">The expression text.</param>
	/// <returns>The parsed expression.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="expression"/> is <see langword="null"/>.</exception>
	/// <exception cref="JmesPathException">Thrown when the expression cannot be parsed or exceeds a limit.</exception>
	public static JmesPathExpression Parse(string expression)
		=> JmesPathEngine.Default.Parse(expression);

	/// <summary>
	/// Evaluates the expression against a document held as a node.
	/// </summary>
	/// <param name="document">The document, or <see langword="null"/> for the JSON value <c>null</c>.</param>
	/// <returns>The result, a node without a parent, or <see langword="null"/> when nothing matches.</returns>
	/// <exception cref="JmesPathException">Thrown when the evaluation fails or exceeds a limit.</exception>
	public JsonNode? Evaluate(JsonNode? document)
	{
		// An element that holds nothing stands for the JSON value null.
		return ToNode(document is null ? default : ValueJson.Read(document, _options.MaxDocumentDepth));
	}

	/// <summary>
	/// Evaluates the expression against a document held as an element.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <returns>The result, a node without a parent, or <see langword="null"/> when nothing matches.</returns>
	/// <exception cref="JmesPathException">Thrown when the evaluation fails or exceeds a limit.</exception>
	public JsonNode? Evaluate(JsonElement document)
		=> IsDeeperThan(document, _options.MaxDocumentDepth)
			? throw JmesPathErrors.Limit("The document is nested too deeply.")
			: ToNode(document);

	/// <summary>
	/// Evaluates the expression against a document held as JSON text and returns the result as JSON text.
	/// </summary>
	/// <param name="json">The document.</param>
	/// <returns>The result as compact JSON text; <c>null</c> when nothing matches.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="json"/> is <see langword="null"/>.</exception>
	/// <exception cref="JsonException">Thrown when <paramref name="json"/> is not valid JSON or is nested too deeply.</exception>
	/// <exception cref="JmesPathException">Thrown when the evaluation fails or exceeds a limit.</exception>
	public string EvaluateJson([StringSyntax(StringSyntaxAttribute.Json)] string json)
	{
		ArgumentNullException.ThrowIfNull(json);
		using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = _options.MaxDocumentDepth });
		Evaluator evaluator = new(_options, _functions, document.RootElement);
		return ValueJson.ToText(evaluator.Run(_root), evaluator);
	}

	/// <summary>
	/// Evaluates and reads the result as a string.
	/// </summary>
	/// <param name="document">The document, or <see langword="null"/> for the JSON value <c>null</c>.</param>
	/// <param name="value">The result when the method returns <see langword="true"/>.</param>
	/// <returns><see langword="true"/> when the result is a string.</returns>
	public bool TryEvaluateString(JsonNode? document, [NotNullWhen(true)] out string? value)
		=> ResultReader.TryReadString(Evaluate(document), out value);

	/// <summary>
	/// Evaluates and reads the result as true or false.
	/// </summary>
	/// <param name="document">The document, or <see langword="null"/> for the JSON value <c>null</c>.</param>
	/// <param name="value">The result when the method returns <see langword="true"/>.</param>
	/// <returns><see langword="true"/> when the result is true or false.</returns>
	public bool TryEvaluateBoolean(JsonNode? document, out bool value)
		=> ResultReader.TryReadBoolean(Evaluate(document), out value);

	/// <summary>
	/// Evaluates and reads the result as an integer within <see cref="int"/>.
	/// </summary>
	/// <param name="document">The document, or <see langword="null"/> for the JSON value <c>null</c>.</param>
	/// <param name="value">The result when the method returns <see langword="true"/>.</param>
	/// <returns><see langword="true"/> when the result is an integer within <see cref="int"/>.</returns>
	public bool TryEvaluateInt32(JsonNode? document, out int value)
		=> ResultReader.TryReadInt32(Evaluate(document), out value);

	/// <summary>
	/// Evaluates and reads the result as an integer within <see cref="long"/>.
	/// </summary>
	/// <param name="document">The document, or <see langword="null"/> for the JSON value <c>null</c>.</param>
	/// <param name="value">The result when the method returns <see langword="true"/>.</param>
	/// <returns><see langword="true"/> when the result is an integer within <see cref="long"/>.</returns>
	public bool TryEvaluateInt64(JsonNode? document, out long value)
		=> ResultReader.TryReadInt64(Evaluate(document), out value);

	/// <summary>
	/// Evaluates and reads the result as a number within the range of <see cref="double"/>.
	/// </summary>
	/// <param name="document">The document, or <see langword="null"/> for the JSON value <c>null</c>.</param>
	/// <param name="value">The result when the method returns <see langword="true"/>.</param>
	/// <returns><see langword="true"/> when the result is a finite number; one too small for <see cref="double"/> reads as zero.</returns>
	public bool TryEvaluateDouble(JsonNode? document, out double value)
		=> ResultReader.TryReadDouble(Evaluate(document), out value);

	/// <summary>
	/// Evaluates and reads the result as a number that <see cref="decimal"/> holds exactly.
	/// </summary>
	/// <param name="document">The document, or <see langword="null"/> for the JSON value <c>null</c>.</param>
	/// <param name="value">The result when the method returns <see langword="true"/>.</param>
	/// <returns><see langword="true"/> when the result is a number that <see cref="decimal"/> holds exactly.</returns>
	public bool TryEvaluateDecimal(JsonNode? document, out decimal value)
		=> ResultReader.TryReadDecimal(Evaluate(document), out value);

	/// <summary>Evaluates as <see cref="Evaluate(JsonElement)"/> does, but goes on counting from earlier work.</summary>
	/// <param name="document">The document.</param>
	/// <param name="work">The work done before, which the work of this evaluation is added to, also when it fails.</param>
	internal JsonNode? Evaluate(JsonElement document, ref long work)
	{
		if (IsDeeperThan(document, _options.MaxDocumentDepth))
		{
			throw JmesPathErrors.Limit("The document is nested too deeply.");
		}

		Evaluator evaluator = new(_options, _functions, document, work);
		try
		{
			return ValueJson.ToNode(evaluator.Run(_root), evaluator);
		}
		finally
		{
			work = evaluator.Work;
		}
	}

	private static bool IsDeeperThan(JsonElement element, int levels)
	{
		// The walk stops one level below the limit, which bounds its recursion.
		return element.ValueKind switch
		{
			JsonValueKind.Array => levels == 0 || !RuntimeHelpers.TryEnsureSufficientExecutionStack()
				|| element.EnumerateArray().Any(item => IsDeeperThan(item, levels - 1)),
			JsonValueKind.Object => levels == 0 || !RuntimeHelpers.TryEnsureSufficientExecutionStack()
				|| element.EnumerateObject().Any(property => IsDeeperThan(property.Value, levels - 1)),
			_ => false,
		};
	}

	private JsonNode? ToNode(JsonElement document)
	{
		Evaluator evaluator = new(_options, _functions, document);
		return ValueJson.ToNode(evaluator.Run(_root), evaluator);
	}
}
