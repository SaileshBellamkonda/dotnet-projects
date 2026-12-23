// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;

using GoldBull.Json.JmesPath.Internal;

namespace GoldBull.Json.JmesPath;

/// <summary>
/// An immutable, thread-safe JMESPath engine holding the built-in functions and the custom functions it is built with.
/// </summary>
/// <remarks>
/// <para>
/// A built-in function cannot be replaced. The limits of <see cref="JmesPathOptions"/> apply to custom functions as they do
/// to built-in ones.
/// </para>
/// <para>
/// The engine keeps the last <see cref="JmesPathOptions.MaxCachedExpressions"/> expressions it was asked for, so parsing
/// the same text again returns the same <see cref="JmesPathExpression"/>. An expression that fails to parse is not kept.
/// </para>
/// </remarks>
public sealed class JmesPathEngine : IJmesPathEngine
{
	private readonly JmesPathOptions _options;
	private readonly FrozenDictionary<string, IJmesPathFunction> _functions;
	private readonly FrozenDictionary<string, FunctionSignature> _signatures;
	private readonly ExpressionCache _cache;

	/// <summary>
	/// Initializes a new instance of the <see cref="JmesPathEngine"/> class.
	/// </summary>
	/// <param name="functions">The custom functions, or <see langword="null"/> for none.</param>
	/// <param name="options">The limits, or <see langword="null"/> for the defaults.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when a custom function is <see langword="null"/>, or its name is empty, is used twice, or is the name of a
	/// built-in function.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown when a limit of <paramref name="options"/> is below one, or when a custom function has a negative minimum number of arguments or
	/// a maximum below its minimum.
	/// </exception>
	public JmesPathEngine(IEnumerable<IJmesPathFunction>? functions = null, JmesPathOptions? options = null)
	{
		_options = options ?? new();
		ArgumentOutOfRangeException.ThrowIfLessThan(_options.MaxExpressionLength, 1, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThan(_options.MaxDepth, 1, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThan(_options.MaxDocumentDepth, 1, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThan(_options.MaxWork, 1, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThan(_options.MaxCachedExpressions, 1, nameof(options));
		_cache = new(_options.MaxCachedExpressions);

		Dictionary<string, IJmesPathFunction> custom = new(StringComparer.Ordinal);
		Dictionary<string, FunctionSignature> signatures = new(FunctionSignature.BuiltIns, StringComparer.Ordinal);
		foreach (IJmesPathFunction function in functions ?? [])
		{
			string? name = function?.Name;
			if (string.IsNullOrEmpty(name))
			{
				throw new ArgumentException("A custom function needs a name.", nameof(functions));
			}

			ArgumentOutOfRangeException.ThrowIfNegative(function!.MinArguments, nameof(functions));
			ArgumentOutOfRangeException.ThrowIfLessThan(function.MaxArguments, function.MinArguments, nameof(functions));
			if (!signatures.TryAdd(name, new(name, function.MinArguments, function.MaxArguments)))
			{
				throw new ArgumentException($"There is already a function named '{name}'.", nameof(functions));
			}

			custom.Add(name, function);
		}

		_functions = custom.ToFrozenDictionary(StringComparer.Ordinal);
		_signatures = signatures.ToFrozenDictionary(StringComparer.Ordinal);
	}

	/// <summary>
	/// Gets the engine with the built-in functions and the default limits.
	/// </summary>
	/// <value>One shared instance, which no dependency-injection registration changes.</value>
	public static JmesPathEngine Default { get; } = new();

	// The tests look at what is cached.
	internal ExpressionCache Cache => _cache;

	/// <inheritdoc/>
	public JmesPathExpression Parse(string expression)
	{
		ArgumentNullException.ThrowIfNull(expression);

		// A text over the limit is not even hashed; the parser refuses it, so it is never added either.
		if (expression.Length <= _options.MaxExpressionLength && _cache.TryGet(expression, out JmesPathExpression? cached))
		{
			return cached;
		}

		JmesPathExpression parsed = new(ExpressionParser.Parse(expression, _options, _signatures), _options, _functions);
		return _cache.Add(expression, parsed);
	}

	/// <inheritdoc/>
	public bool TryParse(string expression, [NotNullWhen(true)] out JmesPathExpression? result, [NotNullWhen(false)] out JmesPathException? error)
	{
		try
		{
			result = Parse(expression);
			error = null;
			return true;
		}
		catch (JmesPathException exception)
		{
			result = null;
			error = exception;
			return false;
		}
	}
}
