// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Files;

/// <summary>A path was refused by <see cref="ConfinedPathResolver"/>.</summary>
/// <remarks><see cref="Reason"/> and <see cref="Component"/> let a caller word its own message.</remarks>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "The exception has no meaning without a reason and a path component.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "The exception has no meaning without a reason and a path component.")]
public sealed class ConfinedPathException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="ConfinedPathException"/> class.</summary>
	/// <param name="reason">Why the path was refused.</param>
	/// <param name="component">The path, or the part of it, that caused the refusal.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="component"/> is <see langword="null"/>.</exception>
	public ConfinedPathException(ConfinedPathReason reason, string component)
		: base($"The path is not allowed ({reason}): '{component}'.")
	{
		ArgumentNullException.ThrowIfNull(component);

		Reason = reason;
		Component = component;
	}

	/// <summary>Gets why the path was refused.</summary>
	/// <value>The reason.</value>
	public ConfinedPathReason Reason { get; }

	/// <summary>Gets the path, or the part of it, that caused the refusal.</summary>
	/// <value>
	/// The path as it was given for <see cref="ConfinedPathReason.NoRoots"/> and <see cref="ConfinedPathReason.NotAbsolute"/>,
	/// the link for <see cref="ConfinedPathReason.TooManyLinks"/> and <see cref="ConfinedPathReason.UnresolvableLink"/>, and
	/// otherwise the resolved path that was refused.
	/// </value>
	public string Component { get; }
}
