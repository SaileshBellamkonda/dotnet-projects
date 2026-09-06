// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// What a commit adds to its comment, as the gate sees it: the label, the replace flag, the confirm time and the parts that a partial commit names.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="GatedWrite"/> of the kind <see cref="WriteKind.Commit"/> carries its comment as the text, and carries a detail only when the commit asks for something beyond the comment. A plain commit has none, and so has
/// every item of another kind. A gate that judges commits reads it with a pattern such as <c>write is { Kind: WriteKind.Commit, Commit.Replace: true }</c>, and never has to test a member that a platform does not have: the members a
/// platform cannot take stay at their defaults.
/// </para>
/// <para>
/// The members say what the caller asked for in neutral words, not how a platform spells it. The session fills them from the request it was given (<see cref="CommitRequest"/>) or, for a commit that a driver builds from the
/// options of its platform, from what the driver reads there. They are the values as the caller gave them: the platform has not judged them yet, so a value that the platform later refuses (a delay outside its range, a label with
/// a space) is still shown to the gate, which decides before anything is written.
/// </para>
/// <para>
/// The label and the scope can hold text that the host treats as a secret, and so can the comment of the commit that the detail goes with (the text of its item, which is not a member of the detail). The type prints nothing but
/// its type name (<see cref="ToString"/>), and a gate must not log the label, the scope or the comment. Two details are equal when every member is equal and the scopes hold the same names in the same order.
/// </para>
/// </remarks>
/// <seealso cref="GatedWrite"/>
public sealed record CommitDetail
{
	/// <summary>Gets the label that the commit puts on the configuration it applies.</summary>
	/// <value>The label as the caller gave it, or <see langword="null"/> for a commit with none.</value>
	public string? Label { get; init; }

	/// <summary>Gets whether the commit replaces the running configuration with the candidate, instead of merging the candidate into it.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Replace { get; init; }

	/// <summary>Gets whether the commit is a trial that the device rolls back unless it is confirmed.</summary>
	/// <value>
	/// <see langword="true"/> for a trial commit, whether or not the caller chose the time: a platform may use a delay of its own when none is given, and then <see cref="ConfirmDelay"/> is <see langword="null"/>. It is always
	/// <see langword="true"/> when <see cref="ConfirmDelay"/> is set.
	/// </value>
	public bool Confirmed
	{
		get => field || ConfirmDelay is not null;
		init;
	}

	/// <summary>Gets the time after which the device rolls a trial commit back unless it is confirmed.</summary>
	/// <value>The delay the caller asked for, not rounded to the unit of a platform (a platform may round it up to a whole number of its units), or <see langword="null"/> when the commit is not a trial or the caller left the time to the platform.</value>
	public TimeSpan? ConfirmDelay { get; init; }

	/// <summary>Gets the parts of the configuration that a partial commit names.</summary>
	/// <value>
	/// The names of the parts, in the order the commit lists them, each as the platform spells it; empty (the default) for a commit that names none. What naming a part means (the commit covers it, or leaves it out) is the rule
	/// of the platform, so a gate that judges a scope judges the names it knows. The list is read-only, and assigning a list copies it: a change to the list that was assigned does not reach the detail.
	/// </value>
	/// <exception cref="ArgumentNullException">A <see langword="null"/> list, or a list that holds a <see langword="null"/> name, is assigned.</exception>
	public IReadOnlyList<string> PartialScope
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			string[] names = [.. value];
			foreach (string name in names)
			{
				ArgumentNullException.ThrowIfNull(name, nameof(PartialScope));
			}

			field = names.Length == 0 ? ReadOnlyCollection<string>.Empty : Array.AsReadOnly(names);
		}
	} = ReadOnlyCollection<string>.Empty;

	/// <summary>Determines whether another detail has the same members.</summary>
	/// <param name="other">The detail to compare with.</param>
	/// <returns><see langword="true"/> when every member is equal and the scopes hold the same names in the same order.</returns>
	public bool Equals(CommitDetail? other) =>
		other is not null
		&& string.Equals(Label, other.Label, StringComparison.Ordinal)
		&& Replace == other.Replace
		&& Confirmed == other.Confirmed
		&& ConfirmDelay == other.ConfirmDelay
		&& PartialScope.SequenceEqual(other.PartialScope, StringComparer.Ordinal);

	/// <inheritdoc/>
	public override int GetHashCode()
	{
		HashCode hash = new();
		hash.Add(Label, StringComparer.Ordinal);
		hash.Add(Replace);
		hash.Add(Confirmed);
		hash.Add(ConfirmDelay);
		foreach (string name in PartialScope)
		{
			hash.Add(name, StringComparer.Ordinal);
		}

		return hash.ToHashCode();
	}

	/// <inheritdoc/>
	public override string ToString() => nameof(CommitDetail);
}
