// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// The values declared so far by the Value lines of a legacy template: those accepted, and the names of those rejected.
/// </summary>
/// <remarks>
/// <para>
/// A reference <c>${NAME}</c> needs the name of an accepted value, spelled exactly. A rejected value remembers its name
/// so that a reference to it is not reported again; the duplicate check compares the names of accepted values only,
/// ignoring case.
/// </para>
/// </remarks>
internal sealed class LegacyValueTable
{
	private readonly Dictionary<string, LegacyValue> _accepted = new(StringComparer.Ordinal);
	private readonly HashSet<string> _acceptedIgnoringCase = new(StringComparer.OrdinalIgnoreCase);
	private readonly HashSet<string> _rejected = new(StringComparer.Ordinal);

	/// <summary>
	/// Records an accepted value.
	/// </summary>
	/// <param name="value">The value to record.</param>
	internal void Accept(LegacyValue value)
	{
		_accepted[value.Name] = value;
		_acceptedIgnoringCase.Add(value.Name);
	}

	/// <summary>
	/// Remembers the name of a rejected value.
	/// </summary>
	/// <param name="name">The name as written.</param>
	internal void Reject(string name) => _rejected.Add(name);

	/// <summary>
	/// Determines whether an accepted value has the same name, ignoring case.
	/// </summary>
	/// <param name="name">The name to look for.</param>
	/// <returns><see langword="true"/> when an accepted value has that name in any case.</returns>
	internal bool ContainsIgnoringCase(string name) => _acceptedIgnoringCase.Contains(name);

	/// <summary>
	/// Looks up an accepted value by its exact name.
	/// </summary>
	/// <param name="name">The name to look for.</param>
	/// <param name="value">The value when it was found.</param>
	/// <returns><see langword="true"/> when an accepted value has exactly that name.</returns>
	internal bool TryGetValue(string name, [NotNullWhen(true)] out LegacyValue? value) => _accepted.TryGetValue(name, out value);

	/// <summary>
	/// Determines whether a value of that exact name was rejected.
	/// </summary>
	/// <param name="name">The name to look for.</param>
	/// <returns><see langword="true"/> when a Value line with that name was rejected.</returns>
	internal bool IsRejected(string name) => _rejected.Contains(name);
}
