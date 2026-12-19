// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo;

/// <summary>
/// Associates multiple reference name aliases with a CLR property using a single attribute instance.
/// </summary>
/// <remarks>
/// <para>
/// Use this attribute when a single property must respond to several different external names —
/// such as database column names, SAP field names, or other identifiers — within one attribute
/// declaration. All aliases are stored as-provided and matched case-insensitively during mapping.
/// </para>
/// <para>
/// Because <see cref="AttributeUsageAttribute.AllowMultiple"/> is <see langword="false"/>, only one instance of this
/// attribute may be applied per member. For repeating attribute usage, use
/// <see cref="MultiRefNameListAttribute"/>, or for single-name variants use
/// <see cref="RefNameAttribute"/> or <see cref="MultiRefNameAttribute"/>.
/// </para>
/// </remarks>
/// <seealso cref="RefNameAttribute"/>
/// <seealso cref="MultiRefNameAttribute"/>
/// <seealso cref="MultiRefNameListAttribute"/>
[AttributeUsage(AttributeTargets.All, AllowMultiple = false, Inherited = true)]
public sealed class RefNameListAttribute : Attribute
{
	/// <summary>
	/// Initializes a new instance of <see cref="RefNameListAttribute"/> with the specified reference name aliases.
	/// </summary>
	/// <param name="referenceNames">One or more external name aliases (e.g. database column names or SAP field names) to associate with the decorated member. Must not be <see langword="null"/>, empty, or contain <see langword="null"/> or whitespace entries.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="referenceNames"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="referenceNames"/> is empty or contains a <see langword="null"/> or whitespace entry.</exception>
	public RefNameListAttribute(params string[] referenceNames)
	{
		ArgumentNullException.ThrowIfNull(referenceNames);
		if (referenceNames.Length == 0 || referenceNames.Any(string.IsNullOrWhiteSpace))
		{
			throw new ArgumentException("Reference names array cannot be empty and cannot contain null or whitespace values.", nameof(referenceNames));
		}

		ReferenceNames = referenceNames;
	}

	/// <summary>Gets the collection of reference name aliases associated with the decorated member.</summary>
	/// <value>A read-only list of non-null, non-whitespace external name strings (e.g. database column names or SAP field names).</value>
	public IReadOnlyList<string> ReferenceNames { get; }
}
