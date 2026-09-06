// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Turns the patterns of a platform and of a read, which are text, into regular expressions, once per session.
/// </summary>
/// <remarks>
/// <para>
/// A pattern is matched against text a device controls, so every expression has a match timeout, and the linear-time engine (<see cref="RegexOptions.NonBacktracking"/>) is tried first: it cannot be
/// made to run for long by crafted output. A pattern that uses a construct the linear-time engine does not support (a lookaround, a back reference) is compiled with the backtracking engine and its
/// timeout instead. The cache belongs to one session, which uses it from one operation at a time, so it needs no lock and keeps no process-wide state of its own: a fixed set of immutable expressions that the process builds once can be added to it (<see cref="Add"/>).
/// </para>
/// </remarks>
internal sealed class PatternCache
{
	private static readonly TimeSpan _matchTimeout = TimeSpan.FromSeconds(5);

	private readonly Dictionary<(string Pattern, RegexOptions Options), Regex> _cache = [];

	/// <summary>Gets the number of expressions the cache holds.</summary>
	/// <value>The count of distinct patterns (with their options) built or added so far; tests use it to prove that a pattern made from a command is not kept.</value>
	internal int Count => _cache.Count;

	/// <summary>Gets the expression for a pattern.</summary>
	/// <param name="pattern">The regular expression.</param>
	/// <param name="options">The options it is evaluated with.</param>
	/// <returns>The compiled expression; the same instance for the same pattern and options.</returns>
	/// <exception cref="DeviceReadException">The pattern is not a valid regular expression. Patterns are validated where they are defined, so this is a defect of a caller that skipped the check; the message does not quote the pattern.</exception>
	internal Regex Get(string pattern, RegexOptions options)
	{
		ArgumentNullException.ThrowIfNull(pattern);

		RegexOptions effective = Effective(options);
		(string Pattern, RegexOptions Options) key = (pattern, effective);
		if (_cache.TryGetValue(key, out Regex? cached))
		{
			return cached;
		}

		Regex regex = Build(pattern, effective);
		_cache[key] = regex;
		return regex;
	}

	/// <summary>Adds an expression that was built elsewhere, so that the session does not build it again.</summary>
	/// <param name="pattern">The regular expression the instance was built from.</param>
	/// <param name="options">The options it is evaluated with, as <see cref="Get"/> is called with them.</param>
	/// <param name="expression">An instance made by <see cref="Build(string, RegexOptions)"/> from the same pattern and options.</param>
	/// <remarks>A <see cref="Regex"/> is immutable and safe to use from several threads, so a fixed set of expressions (never grown from device or caller input) can be built once for the process and shared by every session.</remarks>
	internal void Add(string pattern, RegexOptions options, Regex expression)
	{
		ArgumentNullException.ThrowIfNull(pattern);
		ArgumentNullException.ThrowIfNull(expression);

		_cache[(pattern, Effective(options))] = expression;
	}

	/// <summary>Builds the expression for a pattern: linear-time first, backtracking with a match timeout for a construct the linear-time engine does not support.</summary>
	/// <param name="pattern">The regular expression.</param>
	/// <param name="options">The options it is evaluated with.</param>
	/// <returns>The expression, as <see cref="Get"/> would build it.</returns>
	/// <exception cref="DeviceReadException">The pattern is not a valid regular expression.</exception>
	internal static Regex Build(string pattern, RegexOptions options)
	{
		ArgumentNullException.ThrowIfNull(pattern);

		try
		{
			return Create(pattern, Effective(options), _matchTimeout);
		}
		catch (ArgumentException)
		{
			// The pattern is not quoted and the parser's own exception is not chained: both carry the pattern, which can be derived from a command or from a host name.
			throw new DeviceReadException("A read pattern is not a valid regular expression.");
		}
	}

	/// <summary>Builds the expression for a pattern a caller supplied, with a match timeout of the caller: linear-time first, backtracking with that timeout for a construct the linear-time engine does not support.</summary>
	/// <param name="pattern">The regular expression.</param>
	/// <param name="options">The options it is evaluated with.</param>
	/// <param name="matchTimeout">The match timeout of the expression when only the backtracking engine can run the pattern.</param>
	/// <returns>The expression.</returns>
	/// <exception cref="ArgumentException">The pattern is not a valid regular expression; the exception is the parser's own, so a caller that owns the pattern can chain it.</exception>
	internal static Regex Build(string pattern, RegexOptions options, TimeSpan matchTimeout)
	{
		ArgumentNullException.ThrowIfNull(pattern);

		return Create(pattern, Effective(options), matchTimeout);
	}

	private static RegexOptions Effective(RegexOptions options) =>
		(options | RegexOptions.CultureInvariant) & ~(RegexOptions.Compiled | RegexOptions.NonBacktracking);

	private static Regex Create(string pattern, RegexOptions options, TimeSpan matchTimeout)
	{
		try
		{
			return new Regex(pattern, options | RegexOptions.NonBacktracking, matchTimeout);
		}
		catch (NotSupportedException)
		{
			return new Regex(pattern, options, matchTimeout);
		}
	}
}
