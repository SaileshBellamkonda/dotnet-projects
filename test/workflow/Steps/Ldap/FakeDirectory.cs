// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>A directory in memory that answers as a server does, with the result codes of RFC 4511 and those Active Directory uses.</summary>
internal sealed class FakeDirectory : ILdapSession
{
	public Dictionary<string, Dictionary<string, List<string>>> Entries { get; } = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets what was called; a refused request leaves it empty.</summary>
	public List<string> Calls { get; } = [];

	public List<LdapSettings> Opened { get; } = [];

	/// <summary>Gets or sets an answer that a search of a tree or of one level gets.</summary>
	public Func<string, LdapReply>? OnSearch { get; set; }

	/// <summary>Gets or sets an answer that every write gets, before it changes anything.</summary>
	public LdapReply? OnWrite { get; set; }

	public LdapSessionException? OnOpen { get; set; }

	public static LdapReply Reply(int code, string message = "", params LdapRecord[] entries) => new(code, message, entries);

	public static LdapRecord Record(string dn, params (string Name, string Value)[] values)
		=> new(dn, values.GroupBy(static value => value.Name).ToDictionary(
			static group => group.Key,
			static group => (IReadOnlyList<byte[]>)[.. group.Select(static value => Encoding.UTF8.GetBytes(value.Value))]));

	public void Put(string dn, params (string Name, string Value)[] values)
		=> Entries[dn] = values.GroupBy(static value => value.Name, StringComparer.OrdinalIgnoreCase)
			.ToDictionary(static group => group.Key, static group => group.Select(static value => value.Value).ToList(), StringComparer.OrdinalIgnoreCase);

	public Task<LdapReply> SearchAsync(string baseDn, LdapSearchScopeV1 scope, string filter, IReadOnlyList<string> attributes, int sizeLimit, CancellationToken cancellationToken)
	{
		Calls.Add($"search {baseDn} {scope} {filter} [{string.Join(',', attributes)}] {sizeLimit}");
		if (scope != LdapSearchScopeV1.Base)
		{
			return Task.FromResult(OnSearch?.Invoke(filter) ?? Reply(LdapReply.SUCCESS));
		}

		if (!Entries.TryGetValue(baseDn, out Dictionary<string, List<string>>? entry))
		{
			return Task.FromResult(Reply(LdapReply.NO_SUCH_OBJECT, "no such object"));
		}

		if (filter != "(objectClass=*)")
		{
			string[] parts = filter.Trim('(', ')').Split('=', 2);
			if (!entry.TryGetValue(parts[0], out List<string>? held) || !held.Contains(Unescape(parts[1]), StringComparer.OrdinalIgnoreCase))
			{
				return Task.FromResult(Reply(LdapReply.SUCCESS));
			}
		}

		LdapRecord found = Record(baseDn, [.. entry
			.Where(pair => attributes.Contains(pair.Key, StringComparer.OrdinalIgnoreCase))
			.SelectMany(static pair => pair.Value.Select(value => (pair.Key, value)))]);
		return Task.FromResult(Reply(LdapReply.SUCCESS, entries: found));
	}

	public Task<LdapReply> AddAsync(string dn, IReadOnlyList<LdapChange> attributes, CancellationToken cancellationToken)
	{
		Calls.Add($"add {dn}");
		if (OnWrite is not null)
		{
			return Task.FromResult(OnWrite);
		}

		if (Entries.ContainsKey(dn))
		{
			return Task.FromResult(Reply(68, "entry already exists"));
		}

		Entries[dn] = attributes.ToDictionary(static change => change.Name, static change => change.Values.ToList(), StringComparer.OrdinalIgnoreCase);
		return Task.FromResult(Reply(LdapReply.SUCCESS));
	}

	public Task<LdapReply> ModifyAsync(string dn, IReadOnlyList<LdapChange> changes, CancellationToken cancellationToken)
	{
		Calls.Add($"modify {dn} {string.Join(' ', changes.Select(static change => $"{change.Kind}:{change.Name}={string.Join(',', change.Values)}"))}");
		if (OnWrite is not null)
		{
			return Task.FromResult(OnWrite);
		}

		if (!Entries.TryGetValue(dn, out Dictionary<string, List<string>>? entry))
		{
			return Task.FromResult(Reply(LdapReply.NO_SUCH_OBJECT, "no such object"));
		}

		foreach (LdapChange change in changes)
		{
			List<string> held = entry.TryGetValue(change.Name, out List<string>? values) ? values : entry[change.Name] = [];
			switch (change.Kind)
			{
				case LdapChangeKind.Replace:
					held.Clear();
					held.AddRange(change.Values);
					break;
				case LdapChangeKind.Add when change.Values.Any(value => held.Contains(value, StringComparer.OrdinalIgnoreCase)):
					return Task.FromResult(Reply(68, "already exists"));
				case LdapChangeKind.Add:
					held.AddRange(change.Values);
					break;
				default:
					if (change.Values.Any(value => !held.Contains(value, StringComparer.OrdinalIgnoreCase)))
					{
						return Task.FromResult(Reply(53, "unwilling to perform"));
					}

					_ = held.RemoveAll(value => change.Values.Contains(value, StringComparer.OrdinalIgnoreCase));
					break;
			}
		}

		return Task.FromResult(Reply(LdapReply.SUCCESS));
	}

	public Task<LdapReply> MoveAsync(string dn, string newParentDn, string relativeDn, CancellationToken cancellationToken)
	{
		Calls.Add($"move {dn} -> {relativeDn},{newParentDn}");
		if (OnWrite is not null)
		{
			return Task.FromResult(OnWrite);
		}

		if (!Entries.Remove(dn, out Dictionary<string, List<string>>? entry))
		{
			return Task.FromResult(Reply(LdapReply.NO_SUCH_OBJECT, "no such object"));
		}

		Entries[$"{relativeDn},{newParentDn}"] = entry;
		return Task.FromResult(Reply(LdapReply.SUCCESS));
	}

	public void Dispose()
	{
	}

	private static string Unescape(string value)
	{
		StringBuilder text = new();
		for (int index = 0; index < value.Length; index++)
		{
			if (value[index] == '\\')
			{
				_ = text.Append((char)Convert.ToByte(value.Substring(index + 1, 2), 16));
				index += 2;
			}
			else
			{
				_ = text.Append(value[index]);
			}
		}

		return text.ToString();
	}
}
