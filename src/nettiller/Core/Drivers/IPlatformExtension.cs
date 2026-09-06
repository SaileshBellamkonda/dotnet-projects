// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// A typed, immutable piece of data about a platform that the engine does not know the meaning of: a use case of a package built on NetTiller attaches it to a platform and reads it back by its type.
/// </summary>
/// <remarks>
/// <para>
/// An extension is held in <see cref="PlatformDescriptor.Extensions"/> under its <see cref="Key"/>; a package that owns the descriptor adds one with <see cref="PlatformDescriptor.WithExtension"/>, and a
/// package that does not attaches one to a platform of a registry (<c>AddPlatformExtension</c> and
/// <c>UpdatePlatformExtension</c> inside the drivers scope). Core reads nothing but the key and calls
/// <see cref="Validate"/>; the meaning of the data belongs to the package that defines the type. A reader asks for the
/// type it knows with
/// <see cref="PlatformDescriptor.TryGetExtension{T}"/>, which needs no reflection.
/// </para>
/// <para>
/// An implementation is a <b>sealed, immutable record</b>: init-only members, collections copied when they are assigned. Because attachments are compared to find out whether two plugins attached the same value,
/// a record that holds a list must override <see cref="object.Equals(object?)"/> and <see cref="object.GetHashCode"/> to compare the list by content; the equality a record generates compares a list by reference,
/// and two plugins that attach equal data would be reported as a conflict.
/// </para>
/// </remarks>
public interface IPlatformExtension
{
	/// <summary>Gets the key the extension is held under.</summary>
	/// <value>
	/// A lower-case name that starts with a letter, followed by at most 63 letters, digits, dots, hyphens, and underscores. A package of this repository uses an undotted key (<c>port-state</c>); a third party
	/// prefixes its own name (<c>contoso.change-window</c>), so two packages never collide. A key that does not follow the rule is reported by <see cref="PlatformDescriptor.Validate"/>.
	/// </value>
	string Key { get; }

	/// <summary>Finds every problem with the extension and adds it to a list.</summary>
	/// <param name="path">The path of the extension in the descriptor, for example <c>Extensions[port-state]</c>; a violation is reported at this path, or at a member below it (<c>Extensions[port-state].StatusCommand</c>).</param>
	/// <param name="violations">The list the problems are added to.</param>
	/// <remarks>
	/// The check is pure: it reads the extension and adds to the list, and it never throws for any content of the extension. A message is fixed text and never quotes a value, so a violation can be put in a log or
	/// an exception message.
	/// </remarks>
	void Validate(string path, ICollection<PlatformViolation> violations);
}
