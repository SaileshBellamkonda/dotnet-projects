// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.NetTiller.Drivers;

/// <summary>The three ways to build an expression that the benchmarks compare.</summary>
internal enum Engine
{
	/// <summary>Code of the source generator: backtracking, with the time limit.</summary>
	Generated,

	/// <summary>Today's way: a linear-time instance built at run time, a backtracking one where the linear-time engine refuses the pattern.</summary>
	NonBacktracking,

	/// <summary>A backtracking instance built at run time and not compiled: what today's way falls back to.</summary>
	Interpreted,
}

/// <summary>Builds the expression of a pattern for an engine.</summary>
internal static class Engines
{
	/// <summary>The time limit of every expression, the one of the session cache of the engine.</summary>
	public static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

	private static readonly Lazy<Dictionary<(string, RegexOptions), Func<Regex>>> _generated = new(static () => GeneratedPatterns.All.ToDictionary(KeyOf));

	/// <summary>Creates the expression of a pattern.</summary>
	/// <param name="engine">The way to build it.</param>
	/// <param name="pattern">The regular expression.</param>
	/// <param name="options">The options of the use site.</param>
	/// <returns>A new instance, or the one instance of the generated code.</returns>
	public static Regex Create(Engine engine, string pattern, RegexOptions options)
	{
		switch (engine)
		{
			case Engine.Generated:
				return _generated.Value[(pattern, options)]();
			case Engine.NonBacktracking:
				try
				{
					return new Regex(pattern, options | RegexOptions.NonBacktracking, Limit);
				}
				catch (NotSupportedException)
				{
					return new Regex(pattern, options, Limit);
				}

			default:
				return new Regex(pattern, options, Limit);
		}
	}

	/// <summary>Reads the pattern and the options of a generated method.</summary>
	/// <param name="method">A method of <see cref="GeneratedPatterns"/>.</param>
	/// <returns>The key of its expression.</returns>
	public static (string, RegexOptions) KeyOf(Func<Regex> method)
	{
		GeneratedRegexAttribute attribute = method.Method.GetCustomAttribute<GeneratedRegexAttribute>()!;
		return (attribute.Pattern, attribute.Options);
	}
}
