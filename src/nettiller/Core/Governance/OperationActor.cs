// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Text;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Who is calling: the identity and the roles that a caller asserts for an operation, which governance reads to decide, to approve and to attribute.
/// </summary>
/// <remarks>
/// <para>
/// The actor is asserted, not verified: NetTiller takes the identity from the caller (<see cref="DeviceTarget.Actor"/>), from an ambient scope (<see cref="ActorScope"/>) or from the host's <see cref="IActorProvider"/>, and it
/// does not check it. A policy that relies on a role is as strong as the code that sets the actor, so authorization stays with the host and the device.
/// </para>
/// <para>
/// The text of an actor is bounded because it ends up in places that must stay free of free text, such as the audit event: the <see cref="Id"/> has 1 to 128 UTF-16 code units (a character outside the basic plane counts as two), a role has 1 to 64, and there are at most 16 roles;
/// none may hold a control character, a format character (a zero-width or bidirectional control, which can make two identities look alike or reorder a log line), a private-use character, a line or paragraph separator, or a
/// surrogate without its partner, and the identity and the roles may not start or end with white space. Letters of any script and characters outside the basic plane are accepted, but a text that needs a zero-width joiner or non-joiner (some Persian and Indic
/// words, emoji sequences) is refused with the other format characters. A value outside these rules is refused when the actor is created, with a fixed message that never repeats the value.
/// </para>
/// <para>
/// The actor is an immutable value: the roles are copied when it is created, and two actors are equal when their identities are equal and their roles are equal in the same order (ordinal comparison, so the case matters). That is
/// what keeps the equality of a <see cref="DeviceTarget"/> that carries an actor meaningful. <see cref="ToString"/> prints the identity only.
/// </para>
/// </remarks>
/// <seealso cref="IActorProvider"/>
/// <seealso cref="ActorScope"/>
/// <seealso cref="DeviceTarget.Actor"/>
public sealed record OperationActor
{
	/// <summary>The longest identity, in UTF-16 code units.</summary>
	internal const int MAX_ID_LENGTH = 128;

	/// <summary>The longest role, in UTF-16 code units.</summary>
	internal const int MAX_ROLE_LENGTH = 64;

	/// <summary>The largest number of roles.</summary>
	internal const int MAX_ROLES = 16;

	/// <summary>The message of an identity that is empty, too long, or holds a character that is not allowed or white space at an end; the identity is not repeated.</summary>
	internal const string INVALID_ID_MESSAGE = "An actor identity must have 1 to 128 characters, no control, format or private-use character, no unpaired surrogate, and no white space at either end.";

	/// <summary>The message of a role that is null, empty, too long, or holds a character that is not allowed or white space at an end; the role is not repeated.</summary>
	internal const string INVALID_ROLE_MESSAGE = "An actor role must have 1 to 64 characters, no control, format or private-use character, no unpaired surrogate, and no white space at either end.";

	/// <summary>The message of an actor with more roles than allowed.</summary>
	internal const string TOO_MANY_ROLES_MESSAGE = "An actor has at most 16 roles.";

	/// <summary>Initializes a new instance of the <see cref="OperationActor"/> class.</summary>
	/// <param name="id">The identity of the caller, for example a user name or the name of a service account.</param>
	/// <param name="roles">The roles the caller asserts, in the order they are given, or <see langword="null"/> for none. The sequence is copied.</param>
	/// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="id"/> or a role is empty, longer than allowed, null, or holds a character that is not allowed or white space at an end, or there are more than 16 roles; the message is fixed text that does not repeat the value.</exception>
	public OperationActor(string id, IEnumerable<string>? roles = null)
	{
		ArgumentNullException.ThrowIfNull(id);

		if (!IsValidText(id, MAX_ID_LENGTH))
		{
			throw new ArgumentException(INVALID_ID_MESSAGE, nameof(id));
		}

		string[] copy = roles is null ? [] : [.. roles];
		if (copy.Length > MAX_ROLES)
		{
			throw new ArgumentException(TOO_MANY_ROLES_MESSAGE, nameof(roles));
		}

		foreach (string? role in copy)
		{
			if (role is null || !IsValidText(role, MAX_ROLE_LENGTH))
			{
				throw new ArgumentException(INVALID_ROLE_MESSAGE, nameof(roles));
			}
		}

		Id = id;
		Roles = Array.AsReadOnly(copy);
	}

	/// <summary>Gets the identity of the caller.</summary>
	/// <value>A text of 1 to 128 UTF-16 code units, as asserted by the caller.</value>
	public string Id { get; }

	/// <summary>Gets the roles the caller asserts.</summary>
	/// <value>A read-only list of at most 16 roles, in the order they were given; empty when the caller asserts none.</value>
	public IReadOnlyList<string> Roles { get; }

	/// <summary>Determines whether another actor has the same identity and the same roles in the same order.</summary>
	/// <param name="other">The actor to compare with, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when <paramref name="other"/> is not <see langword="null"/> and its identity and its roles, in order, equal those of this actor by ordinal comparison.</returns>
	public bool Equals(OperationActor? other) =>
		other is not null
		&& (ReferenceEquals(this, other) || (string.Equals(Id, other.Id, StringComparison.Ordinal) && Roles.SequenceEqual(other.Roles, StringComparer.Ordinal)));

	/// <inheritdoc/>
	public override int GetHashCode()
	{
		HashCode hash = new();
		hash.Add(Id, StringComparer.Ordinal);
		foreach (string role in Roles)
		{
			hash.Add(role, StringComparer.Ordinal);
		}

		return hash.ToHashCode();
	}

	/// <inheritdoc/>
	public override string ToString() => $"OperationActor {{ {Id} }}";

	private static bool IsValidText(string text, int maxLength)
	{
		if (text.Length == 0 || text.Length > maxLength)
		{
			return false;
		}

		if (char.IsWhiteSpace(text[0]) || char.IsWhiteSpace(text[^1]))
		{
			return false;
		}

		// A rune is a whole character, a surrogate pair included; a surrogate without its partner is not text and is refused with the other characters that must not reach a log.
		int index = 0;
		while (index < text.Length)
		{
			if (Rune.DecodeFromUtf16(text.AsSpan(index), out Rune rune, out int consumed) != OperationStatus.Done)
			{
				return false;
			}

			if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.PrivateUse or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
			{
				return false;
			}

			index += consumed;
		}

		return true;
	}
}
