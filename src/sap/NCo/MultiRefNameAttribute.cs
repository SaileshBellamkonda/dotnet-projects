// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo;

/// <summary>
/// Associates a single reference name alias with a CLR property; multiple instances may be applied to the same member.
/// </summary>
/// <remarks>
/// <para>
/// This attribute mirrors <see cref="RefNameAttribute"/> but allows the same member to be decorated
/// more than once, each instance supplying one additional external name alias (e.g. a database column
/// name or SAP field name). All aliases are matched case-insensitively during data mapping.
/// </para>
/// <para>
/// To specify several aliases in a single attribute instance, use <see cref="MultiRefNameListAttribute"/>.
/// For non-repeatable single or multi-name variants, see <see cref="RefNameAttribute"/> and
/// <see cref="RefNameListAttribute"/>.
/// </para>
/// </remarks>
/// <seealso cref="RefNameAttribute"/>
/// <seealso cref="RefNameListAttribute"/>
/// <seealso cref="MultiRefNameListAttribute"/>
[AttributeUsage(AttributeTargets.All, AllowMultiple = true, Inherited = true)]
public sealed class MultiRefNameAttribute : Attribute
{
	/// <summary>
	/// Initializes a new instance of <see cref="MultiRefNameAttribute"/> with the specified reference name alias.
	/// </summary>
	/// <param name="referenceName">The external name (e.g. a database column name or SAP field name) to associate with the decorated member. Must not be <see langword="null"/> or whitespace.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="referenceName"/> is <see langword="null"/> or whitespace.</exception>
	public MultiRefNameAttribute(string referenceName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(referenceName);
		ReferenceName = referenceName;
	}

	/// <summary>Gets the reference name alias associated with this attribute instance.</summary>
	/// <value>A non-null, non-whitespace string representing the external name alias (e.g. a database column name or SAP field name).</value>
	public string ReferenceName { get; }
}
