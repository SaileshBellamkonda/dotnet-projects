// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;
using GoldBull.Json.Logic.Internal;

namespace GoldBull.Json.Logic;

/// <summary>
/// An immutable, thread-safe JSON Logic engine holding the built-in operators and the custom operators it is built with.
/// </summary>
/// <remarks>
/// <para>
/// A built-in operator cannot be replaced. The limits of <see cref="JsonLogicEngineOptions"/> apply to custom operators as
/// they do to built-in ones.
/// </para>
/// </remarks>
public sealed class JsonLogicEngine : IJsonLogicEngine
{
	private readonly FrozenDictionary<string, LogicOperator> _operators;
	private readonly JsonLogicEngineOptions _options;
	private readonly RegexCache _regexes = new();

	/// <summary>
	/// Initializes a new instance of the <see cref="JsonLogicEngine"/> class.
	/// </summary>
	/// <param name="operators">The custom operators, or <see langword="null"/> for none.</param>
	/// <param name="options">The limits and the log delegate, or <see langword="null"/> for the defaults.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when a custom operator name or alias is empty, is used twice, or is the name or alias of a built-in operator, or
	/// of an extension operator when <see cref="JsonLogicEngineOptions.EnableExtensions"/> is set.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a limit of <paramref name="options"/> is below one.</exception>
	public JsonLogicEngine(IEnumerable<IJsonLogicOperator>? operators = null, JsonLogicEngineOptions? options = null)
	{
		_options = options ?? new();
		ArgumentOutOfRangeException.ThrowIfLessThan(_options.MaxDepth, 1, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThan(_options.MaxNodes, 1, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThan(_options.MaxWork, 1, nameof(options));
		_operators = CustomOperators.Join(LogicOperators.BuiltIns, _options.EnableExtensions ? ExtensionOperators.Table : null, operators);
	}

	internal RegexCache Regexes => _regexes;

	/// <summary>
	/// Gets the engine with the built-in operators and the default options.
	/// </summary>
	/// <value>One shared instance, which no dependency-injection registration changes.</value>
	public static JsonLogicEngine Default { get; } = new();

	/// <inheritdoc/>
	public bool IsOperator(string name)
	{
		ArgumentNullException.ThrowIfNull(name);
		return _operators.ContainsKey(name);
	}

	/// <inheritdoc/>
	public JsonLogicRule Parse([StringSyntax(StringSyntaxAttribute.Json)] string json)
	{
		ArgumentNullException.ThrowIfNull(json);
		return Parse(LogicCompiler.ReadText(json, _options.MaxDepth));
	}

	/// <inheritdoc/>
	public JsonLogicRule Parse(JsonNode? rule)
		=> new(new LogicCompiler(_operators, _options).Compile(rule), _options, _regexes);

	/// <inheritdoc/>
	public bool TryParse(JsonNode? rule, [NotNullWhen(true)] out JsonLogicRule? result, [NotNullWhen(false)] out JsonLogicException? error)
	{
		try
		{
			result = Parse(rule);
			error = null;
			return true;
		}
		catch (JsonLogicException exception)
		{
			result = null;
			error = exception;
			return false;
		}
	}

	/// <inheritdoc/>
	public JsonNode? Apply(JsonNode? rule, JsonNode? data = null)
		=> Parse(rule).Evaluate(data);
}
