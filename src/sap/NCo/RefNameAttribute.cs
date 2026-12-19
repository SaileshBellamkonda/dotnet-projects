// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo;

/// <summary>
/// Associates a single reference name alias with a CLR property for data mapping.
/// </summary>
/// <remarks>
/// <para>
/// Apply this attribute to a CLR property to map it to an external name — such as a SAP field name,
/// a database column name, or any other external identifier — during data-mapping operations.
/// Alias comparison is typically case-insensitive; the value is stored as-provided.
/// </para>
/// <para>
/// When a property requires multiple aliases, use <see cref="RefNameListAttribute"/> (single
/// attribute instance, multiple names) or the multi-instance variants
/// <see cref="MultiRefNameAttribute"/> / <see cref="MultiRefNameListAttribute"/>.
/// </para>
/// </remarks>
/// <seealso cref="RefNameListAttribute"/>
/// <seealso cref="MultiRefNameAttribute"/>
/// <seealso cref="MultiRefNameListAttribute"/>
[AttributeUsage(AttributeTargets.All, AllowMultiple = false, Inherited = true)]
public sealed class RefNameAttribute : Attribute
{
	/// <summary>
	/// Initializes a new instance of <see cref="RefNameAttribute"/> with the specified reference name alias.
	/// </summary>
	/// <param name="referenceName">The external name (e.g. a database column name or SAP field name) to associate with the decorated member. Must not be <see langword="null"/> or whitespace.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="referenceName"/> is <see langword="null"/> or whitespace.</exception>
	public RefNameAttribute(string referenceName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(referenceName);
		ReferenceName = referenceName;
	}

	/// <summary>Gets the reference name alias associated with the decorated member.</summary>
	/// <value>A non-null, non-whitespace string representing the external name alias (e.g. a database column name or SAP field name).</value>
	public string ReferenceName { get; }
}
