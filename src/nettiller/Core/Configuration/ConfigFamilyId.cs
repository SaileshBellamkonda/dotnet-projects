// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// The name of a family of platforms that print the same volatile lines in their configuration, which selects the built-in patterns <see cref="ConfigNormalizer"/> applies to the configuration of a platform
/// (<see cref="PlatformDescriptor.ConfigFamily"/>).
/// </summary>
/// <remarks>
/// <para>
/// A family is a value with a <see cref="Name"/>, so a package can name a family of its own:
/// <c>ConfigFamilyId.FromName("acme_os")</c>. The library ships no family itself: the statics of this type are
/// <see cref="All"/>, which applies the patterns of every family, and <see cref="None"/>, which applies only the
/// patterns every platform shares.
/// A family the library does not know has no patterns of its own, so it applies only the shared ones, as <see cref="None"/> does; a host or package that wants more drops further lines with a volatile-line rule
/// (<see cref="ConfigBuilderExtensions.AddVolatileLineRule"/>).
/// </para>
/// <para>
/// <b>Equality.</b> Families are equal when their names are. <see langword="default"/> is <see cref="All"/>: a platform whose description names no family has always applied every family (each built-in pattern is
/// anchored to a sentinel that only its own platform prints), and code relies on it.
/// </para>
/// <para>
/// <b>Name.</b> A name follows the grammar of a platform name: lower-case letters, digits and underscores, starting with a letter (<see cref="FromName"/>).
/// </para>
/// <para>
/// A family is not a constant, so the patterns an enum allowed (a <c>case</c> label, an attribute argument) do not compile; compare with <c>==</c>.
/// </para>
/// </remarks>
public readonly record struct ConfigFamilyId
{
	private const string ALL_NAME = "all";

	private const string NONE_NAME = "none";

	/// <summary>The family without patterns of its own: only the patterns every platform shares apply (for example <c>linux</c>).</summary>
	public static readonly ConfigFamilyId None = new(NONE_NAME);

	// Null for default(ConfigFamilyId), which is All.
	private readonly string? _name;

	private ConfigFamilyId(string name) => _name = name;

	/// <summary>Gets the family that applies the patterns of every family: the family of a platform whose description names none, and of a device type the library does not know.</summary>
	/// <value>The value of <see langword="default"/>.</value>
	public static ConfigFamilyId All => default;

	/// <summary>Gets the name of the family.</summary>
	/// <value>A name of the grammar of <see cref="FromName"/>; <c>all</c> for <see langword="default"/>.</value>
	public string Name => _name ?? ALL_NAME;

	/// <summary>Creates the family with a name.</summary>
	/// <param name="name">The name of the family: lower-case letters, digits and underscores, starting with a letter.</param>
	/// <returns>The family that carries <paramref name="name"/>; the static of this type for the name of a family the library knows.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is not a name of the grammar; the message is fixed and never quotes the name.</exception>
	public static ConfigFamilyId FromName(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		if (!PlatformDescriptor.IsPlatformName(name))
		{
			throw new ArgumentException("A config family is named in lower case: letters, digits, and underscores, starting with a letter.", nameof(name));
		}

		return new ConfigFamilyId(name);
	}

	/// <summary>Determines whether another family has the same name.</summary>
	/// <param name="other">The other family.</param>
	/// <returns><see langword="true"/> when the names are equal.</returns>
	public bool Equals(ConfigFamilyId other) => string.Equals(Name, other.Name, StringComparison.Ordinal);

	/// <summary>Gets a hash code that agrees with <see cref="Equals(ConfigFamilyId)"/>.</summary>
	/// <returns>A hash code of the name.</returns>
	public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Name);

	/// <summary>Gets the name of the family.</summary>
	/// <returns>The <see cref="Name"/>.</returns>
	public override string ToString() => Name;

	/// <summary>Maps the family to the flags the built-in patterns are written for.</summary>
	/// <returns>The flag of a family the library knows, <see cref="ConfigFamily.All"/> for <see cref="All"/>, and <see cref="ConfigFamily.None"/> for a family it does not know.</returns>
	internal ConfigFamily ToFlags() => Name switch
	{
		ALL_NAME => ConfigFamily.All,
		_ => ConfigFamily.None,
	};
}
