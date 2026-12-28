// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail.Internal;

/// <summary>
/// Whether <see cref="MailAddress"/> reads the whole of an address entry. It takes what it does not use as the display name, so that
/// <c>a@x.com b@x.com</c> is b@x.com named "a@x.com", and it drops comments.
/// </summary>
/// <remarks>
/// <para>
/// An entry holds one mailbox or several separated by commas. A mailbox is an address alone, or <c>name &lt;address&gt;</c> where a name
/// that holds <c>@</c> is quoted. A comment that holds <c>@</c> is refused.
/// </para>
/// </remarks>
internal static class EmailAddressEntry
{
	/// <summary>Counts the mailboxes of an entry that is read whole.</summary>
	/// <param name="entry">The entry.</param>
	/// <returns>The number of mailboxes, or 0 when a part of the entry is not an address or would be lost.</returns>
	public static int CountMailboxes(string? entry)
	{
		if (entry is null)
		{
			return 0;
		}

		int mailboxes = 0;
		int start = 0;
		int comments = 0;
		int brackets = 0;
		bool quoted = false;
		bool atBeforeBracket = false;
		char last = '\0';
		for (int index = 0; index < entry.Length; index++)
		{
			char current = entry[index];
			if (current == '\\' && (quoted || comments > 0))
			{
				index++;
			}
			else if (quoted)
			{
				quoted = current != '"';
				last = current;
			}
			else if (current == '(')
			{
				comments++;
			}
			else if (comments > 0)
			{
				if (current == '@')
				{
					return 0;
				}

				comments -= current == ')' ? 1 : 0;
			}
			else if (current == ',' && (brackets == 0 || last == '>'))
			{
				if (!IsWhole(entry[start..index], brackets, atBeforeBracket, last))
				{
					return 0;
				}

				mailboxes++;
				start = index + 1;
				brackets = 0;
				atBeforeBracket = false;
				last = '\0';
			}
			else if (!char.IsWhiteSpace(current))
			{
				quoted = current == '"';
				brackets += current == '<' ? 1 : 0;
				atBeforeBracket |= current == '@' && brackets == 0;
				last = current;
			}
		}

		return !quoted && comments == 0 && IsWhole(entry[start..], brackets, atBeforeBracket, last) ? mailboxes + 1 : 0;
	}

	// One mailbox. With an angle bracket the address is what stands in it, and nothing but a comment follows it
	private static bool IsWhole(string mailbox, int brackets, bool atBeforeBracket, char last)
	{
		if (brackets > 1 || (brackets == 1 && (atBeforeBracket || last != '>')))
		{
			return false;
		}

		// Without a bracket the parser has no use for a name, so any name is a part of the entry that would be lost
		return MailAddress.TryCreate(mailbox, out MailAddress? address) && (brackets == 1 || address.DisplayName.Length == 0);
	}
}
