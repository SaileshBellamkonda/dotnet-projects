// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Serialization;

/// <summary>
/// Binds the data of one document to objects and collects the errors.
/// </summary>
/// <param name="positions">Where the values and keys of the document stand.</param>
/// <param name="limits">The limits of the read.</param>
/// <param name="regexMatchTimeout">The match timeout of the patterns that the document gives.</param>
internal sealed class LodeBinder(SourcePositions positions, LodeLimits limits, TimeSpan regexMatchTimeout)
{
	private readonly HashSet<(string Pattern, int Options)> _patterns = [];
	private readonly List<(string? Key, int Index)> _path = [];

	/// <summary>Gets the errors.</summary>
	/// <value>In the order found.</value>
	public List<(string Code, TextPosition? At, string Path, string[] Values)> Errors { get; } = [];

	/// <summary>Gets the tagged values already reported as unknown, which get no second error.</summary>
	/// <value>By reference.</value>
	public HashSet<LodeNode> Unknown { get; } = new(ReferenceEqualityComparer.Instance);

	/// <summary>Gets a value indicating whether no further error is kept.</summary>
	/// <value>Set once the limit is reached.</value>
	public bool Full => Errors.Count >= limits.MaxDiagnostics;

	/// <summary>Gets the limits of the read.</summary>
	/// <value>The limits.</value>
	public LodeLimits Limits => limits;

	/// <summary>Gets the match timeout of the patterns that the document gives.</summary>
	/// <value>The timeout.</value>
	public TimeSpan RegexMatchTimeout => regexMatchTimeout;

	/// <summary>Counts a pattern of the document, equal ones once.</summary>
	/// <param name="pattern">The pattern.</param>
	/// <param name="options">Its options.</param>
	/// <returns><see langword="false"/> when the document holds more patterns than an operation may.</returns>
	public bool TryCountPattern(string pattern, int options)
		=> _patterns.Contains((pattern, options)) || (_patterns.Count < limits.MaxPatterns && _patterns.Add((pattern, options)));

	/// <summary>Binds one value to a slot.</summary>
	/// <param name="info">The metadata of the declared type.</param>
	/// <param name="node">The value.</param>
	/// <param name="nullable">Whether the slot accepts null.</param>
	/// <param name="value">The object.</param>
	/// <returns><see langword="true"/> without an error.</returns>
	public bool Bind(LodeTypeInfo info, LodeNode node, bool nullable, out object? value)
	{
		value = null;
		if (node is LodeNull && info.Type != typeof(LodeNode))
		{
			return nullable || info.AcceptsNull || DoesNotFit(node, info.Type);
		}

		// A program may raise the depth limit, so the stack is checked as well.
		if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
		{
			return Fail(DiagnosticCodes.GBLD0011, node, DiagnosticFactory.Text(_path.Count));
		}

		return info.TryBind(this, node, out value);
	}

	/// <summary>Enters a key.</summary>
	/// <param name="key">The key.</param>
	public void Push(string key)
		=> _path.Add((key, 0));

	/// <summary>Enters an element.</summary>
	/// <param name="index">The index.</param>
	public void Push(int index)
		=> _path.Add((null, index));

	/// <summary>Leaves the last key or element.</summary>
	public void Pop()
		=> _path.RemoveAt(_path.Count - 1);

	/// <summary>Records an error at a value.</summary>
	/// <param name="code">The code.</param>
	/// <param name="at">The value.</param>
	/// <param name="values">The values of the message.</param>
	/// <returns><see langword="false"/>.</returns>
	public bool Fail(string code, LodeNode at, params string[] values)
	{
		Add(code, positions.Values.TryGetValue(at, out TextPosition position) ? position : null, values);
		return false;
	}

	/// <summary>Records an error at a key of a map.</summary>
	/// <param name="code">The code.</param>
	/// <param name="map">The map.</param>
	/// <param name="entry">The index of the entry.</param>
	/// <param name="values">The values of the message.</param>
	/// <returns><see langword="false"/>.</returns>
	public bool FailKey(string code, LodeMap map, int entry, params string[] values)
	{
		Add(code, positions.Keys.TryGetValue(map, out TextPosition[]? keys) ? keys[entry] : null, values);
		return false;
	}

	/// <summary>Records that a value does not fit a type.</summary>
	/// <param name="at">The value.</param>
	/// <param name="type">The type.</param>
	/// <returns><see langword="false"/>.</returns>
	public bool DoesNotFit(LodeNode at, Type type)
		=> Fail(DiagnosticCodes.GBLD0308, at, LodeTypeInfo.Display(type));

	/// <summary>Records a tag that the slot does not accept.</summary>
	/// <param name="tagged">The tagged value.</param>
	/// <param name="type">The declared type.</param>
	/// <returns><see langword="false"/>.</returns>
	public bool Unregistered(LodeTagged tagged, Type type)
		=> !Unknown.Contains(tagged) && Fail(DiagnosticCodes.GBLD0306, tagged, tagged.Name, LodeTypeInfo.Display(type));

	private void Add(string code, TextPosition? at, string[] values)
	{
		if (!Full)
		{
			Errors.Add((code, at, Path(), values));
		}
	}

	private string Path()
	{
		StringBuilder path = new();
		foreach ((string? key, int index) in _path)
		{
			if (key is null)
			{
				path.Append('[').Append(index.ToString(CultureInfo.InvariantCulture)).Append(']');
				continue;
			}

			if (path.Length > 0)
			{
				path.Append('.');
			}

			string clean = DiagnosticFactory.Clean(key, 80);
			bool plain = clean.Length > 0 && clean.All(c => char.IsLetterOrDigit(c) || c is '_' or '-');
			path.Append(plain ? clean : "\"" + clean + "\"");
		}

		return path.ToString();
	}
}
