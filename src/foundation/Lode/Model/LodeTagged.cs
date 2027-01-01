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
/// <param name="name">The tag name, without <c>@</c>.</param>
/// <param name="payload">The payload, or <see langword="null"/> for none, which differs from a <see cref="LodeNull"/> payload.</param>
/// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is no tag name or is the name of a standard tag.</exception>
public sealed class LodeTagged(string name, LodeNode? payload) : LodeNode(LodeKind.Tagged, HashCode.Combine(Hash(name), payload))
{
	/// <summary>Gets the tag name.</summary>
	/// <value>The name, without <c>@</c>.</value>
	public string Name { get; } = name;

	/// <summary>Gets the payload.</summary>
	/// <value>The payload, or <see langword="null"/>.</value>
	public LodeNode? Payload { get; } = payload;

	/// <inheritdoc/>
	private protected override bool ContentEquals(LodeNode other, Stack<(LodeNode Left, LodeNode Right)> pending)
		=> PushPayload((LodeTagged)other, pending);

	private static int Hash(string name)
	{
		ArgumentNullException.ThrowIfNull(name);
		return StandardTags.IsUserTagName(name)
			? string.GetHashCode(name, StringComparison.Ordinal)
			: throw new ArgumentException("The name is no tag name, or that of a standard tag.", nameof(name));
	}

	private bool PushPayload(LodeTagged other, Stack<(LodeNode Left, LodeNode Right)> pending)
	{
		if (!string.Equals(other.Name, Name, StringComparison.Ordinal) || (other.Payload is null) != (Payload is null))
		{
			return false;
		}

		if (Payload is not null && other.Payload is not null)
		{
			pending.Push((Payload, other.Payload));
		}

		return true;
	}
}
