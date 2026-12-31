// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// A user or unknown tag with at most one payload.
/// </summary>
/// <remarks>
/// <para>
/// A standard tag never is one.
/// </para>
/// </remarks>
public sealed class LodeTagged : LodeNode
{
	/// <summary>Initializes a tagged value.</summary>
	/// <param name="name">The tag name, without <c>@</c>.</param>
	/// <param name="payload">The payload, or <see langword="null"/> for none, which differs from a <see cref="LodeNull"/> payload.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is no tag name or is the name of a standard tag.</exception>
	public LodeTagged(string name, LodeNode? payload)
		: base(LodeKind.Tagged)
	{
		throw new NotImplementedException();
	}

	/// <summary>Gets the tag name.</summary>
	/// <value>The name, without <c>@</c>.</value>
	public string Name { get; }

	/// <summary>Gets the payload.</summary>
	/// <value>The payload, or <see langword="null"/>.</value>
	public LodeNode? Payload { get; }
}
