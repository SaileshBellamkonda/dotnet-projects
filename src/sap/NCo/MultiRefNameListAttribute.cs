// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo;

/// <summary>
/// Associates multiple reference name aliases with a CLR property; multiple instances may be applied to the same member.
/// </summary>
/// <remarks>
/// <para>
/// This attribute combines the multi-name capability of <see cref="RefNameListAttribute"/> with the
/// repeatable-application capability of <see cref="MultiRefNameAttribute"/>. Each instance contributes
/// one or more additional external name aliases — such as database column names or SAP field names —
/// to the decorated member. All aliases are matched case-insensitively during data mapping.
/// </para>
/// <para>
/// For non-repeatable or single-name variants, see <see cref="RefNameAttribute"/>,
/// <see cref="RefNameListAttribute"/>, and <see cref="MultiRefNameAttribute"/>.
/// </para>
/// </remarks>
/// <seealso cref="RefNameAttribute"/>
/// <seealso cref="RefNameListAttribute"/>
/// <seealso cref="MultiRefNameAttribute"/>
[AttributeUsage(AttributeTargets.All, AllowMultiple = true, Inherited = true)]
public sealed class MultiRefNameListAttribute : Attribute
{
	/// <summary>
	/// Initializes a new instance of <see cref="MultiRefNameListAttribute"/> with the specified reference name aliases.
	/// </summary>
	/// <param name="referenceNames">One or more external name aliases (e.g. database column names or SAP field names) to associate with the decorated member. Must not be <see langword="null"/>, empty, or contain <see langword="null"/> or whitespace entries.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="referenceNames"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="referenceNames"/> is empty or contains a <see langword="null"/> or whitespace entry.</exception>
	public MultiRefNameListAttribute(params string[] referenceNames)
	{
		ArgumentNullException.ThrowIfNull(referenceNames);
		if (referenceNames.Length == 0 || referenceNames.Any(string.IsNullOrWhiteSpace))
		{
			throw new ArgumentException("Reference names array cannot be empty and cannot contain null or whitespace values.", nameof(referenceNames));
		}

		ReferenceNames = referenceNames;
	}

	/// <summary>Gets the collection of reference name aliases associated with this attribute instance.</summary>
	/// <value>A read-only list of non-null, non-whitespace external name strings (e.g. database column names or SAP field names).</value>
	public IReadOnlyList<string> ReferenceNames { get; }
}
