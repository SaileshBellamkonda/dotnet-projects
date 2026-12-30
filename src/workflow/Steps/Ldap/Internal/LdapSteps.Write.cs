// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ldap.Internal;

/// <content>The writes. Each succeeds when the wanted state already holds.</content>
internal sealed partial class LdapSteps
{
	private const int ACCOUNT_DISABLED = 2;
	private const string FLAGS = "userAccountControl";
	private const string CLASS = "objectClass";

	// What a server answers when the value to remove is not there: noSuchAttribute, and unwillingToPerform of Active Directory
	private const int NO_SUCH_ATTRIBUTE = 16;
	private const int UNWILLING_TO_PERFORM = 53;

	private static readonly HashSet<string> _groupClasses = new(StringComparer.OrdinalIgnoreCase)
	{
		"group", "groupOfNames", "groupOfUniqueNames", "groupOfMembers", "groupOfURLs", "posixGroup",
	};

	private void RequireWrite(string operation)
	{
		if (!options.AllowedWriteOperations.Contains(operation, StringComparer.OrdinalIgnoreCase))
		{
			throw Refuse($"The step needs '{operation}' in LdapStepOptions.AllowedWriteOperations.");
		}
	}

	private Dictionary<string, string[]> Writable(IReadOnlyDictionary<string, IReadOnlyList<string>>? attributes)
	{
		if (attributes is null || attributes.Count == 0)
		{
			throw Refuse("The request names no attribute.");
		}

		Dictionary<string, string[]> writable = new(StringComparer.OrdinalIgnoreCase);
		foreach ((string name, IReadOnlyList<string> values) in attributes)
		{
			// The name is not quoted: it could hold a value
			if (!LdapAttributes.IsName(name) || LdapAttributes.IsGuarded(name)
				|| !options.WritableAttributes.Contains(name, StringComparer.OrdinalIgnoreCase))
			{
				throw Refuse("An attribute of the request is not in WritableAttributes, or is never written by this step.");
			}

			if (values is null || values.Any(static value => string.IsNullOrEmpty(value)) || !writable.TryAdd(name, [.. values]))
			{
				throw Refuse("An attribute of the request has an empty value or is named twice.");
			}
		}

		return writable;
	}

	// Whether the entry is there and holds exactly these values
	private static async Task<bool> HoldsAsync(
		Directory directory, string dn, IReadOnlyList<string> objectClasses, Dictionary<string, string[]> wanted, CancellationToken cancellationToken)
	{
		LdapRecord? record = await ReadAsync(directory, dn, ANY, [CLASS, .. wanted.Keys], cancellationToken).ConfigureAwait(false);
		if (record is null)
		{
			return false;
		}

		Dictionary<string, IReadOnlyList<byte[]>> held = new(record.Attributes, StringComparer.OrdinalIgnoreCase);
		string?[] Values(string name) => held.TryGetValue(name, out IReadOnlyList<byte[]>? values) ? [.. values.Select(Text)] : [];
		return objectClasses.All(wantedClass => Values(CLASS).Contains(wantedClass, StringComparer.OrdinalIgnoreCase))
			&& wanted.All(pair => Values(pair.Key).Order(StringComparer.Ordinal).SequenceEqual(pair.Value.Order(StringComparer.Ordinal), StringComparer.Ordinal));
	}

	private async Task<LdapWriteResultV1> CreateEntryAsync(LdapCreateEntryRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		RequireWrite("CreateEntry");
		DistinguishedName name = Within(request.Dn);
		if (name.LeafTypes.Any(LdapAttributes.IsGuarded))
		{
			throw Refuse("The new name is made of an attribute that this step never writes.");
		}

		if (request.ObjectClasses is not { Count: > 0 } classes || !classes.All(static value => value is not null && LdapAttributes.IsName(value)))
		{
			throw Refuse("The request needs object class names.");
		}

		if (!classes.All(value => options.AllowedObjectClasses.Contains(value, StringComparer.OrdinalIgnoreCase)))
		{
			throw Refuse("An object class of the request is not in LdapStepOptions.AllowedObjectClasses.");
		}

		Dictionary<string, string[]> wanted = Writable(request.Attributes);
		string dn = name.ToString();

		using Directory directory = await ConnectAsync(request.Connection, context, cancellationToken).ConfigureAwait(false);
		List<LdapChange> changes =
		[
			new(CLASS, LdapChangeKind.Add, classes),
			.. wanted.Where(static pair => pair.Value.Length > 0).Select(static pair => new LdapChange(pair.Key, LdapChangeKind.Add, pair.Value)),
		];
		LdapReply reply = await directory.Session.AddAsync(dn, changes, cancellationToken).ConfigureAwait(false);
		if (reply.Code == LdapReply.SUCCESS)
		{
			return new LdapWriteResultV1(directory.Redact(dn), true);
		}

		return await HoldsAsync(directory, dn, classes, wanted, cancellationToken).ConfigureAwait(false)
			? new LdapWriteResultV1(directory.Redact(dn), false)
			: throw Refused(directory, "create the entry", reply);
	}

	private async Task<LdapWriteResultV1> SetAttributesAsync(LdapSetAttributesRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		RequireWrite("SetAttributes");
		string dn = Within(request.Dn).ToString();
		Dictionary<string, string[]> wanted = Writable(request.Attributes);

		using Directory directory = await ConnectAsync(request.Connection, context, cancellationToken).ConfigureAwait(false);
		LdapReply reply = await directory.Session
			.ModifyAsync(dn, [.. wanted.Select(static pair => new LdapChange(pair.Key, LdapChangeKind.Replace, pair.Value))], cancellationToken)
			.ConfigureAwait(false);
		if (reply.Code == LdapReply.SUCCESS)
		{
			return new LdapWriteResultV1(directory.Redact(dn), true);
		}

		// An attribute without values and one that may not be read look the same, so a refusal to clear stands
		return wanted.Values.All(static values => values.Length > 0)
			&& await HoldsAsync(directory, dn, [], wanted, cancellationToken).ConfigureAwait(false)
			? new LdapWriteResultV1(directory.Redact(dn), false)
			: throw Refused(directory, "set the attributes", reply);
	}

	private async Task<LdapWriteResultV1> ChangeMemberAsync(
		string operation, LdapGroupMemberRequestV1 request, bool add, StepRunContext? context, CancellationToken cancellationToken)
	{
		RequireWrite(operation);
		DistinguishedName group = Within(request.GroupDn);
		if (!options.AllowedGroupDns.Any(allowed => group.Matches(DistinguishedName.Parse(allowed))))
		{
			throw Refuse("The group is not in AllowedGroupDns.");
		}

		string member = Within(request.MemberDn).ToString();
		string dn = group.ToString();

		using Directory directory = await ConnectAsync(request.Connection, context, cancellationToken).ConfigureAwait(false);
		string attribute = await MemberAttributeAsync(directory, dn, cancellationToken).ConfigureAwait(false);
		if (add && !options.AllowNestedGroups)
		{
			await RefuseGroupAsync(directory, member, cancellationToken).ConfigureAwait(false);
		}

		LdapReply reply = await directory.Session
			.ModifyAsync(dn, [new LdapChange(attribute, add ? LdapChangeKind.Add : LdapChangeKind.Delete, [member])], cancellationToken)
			.ConfigureAwait(false);
		if (reply.Code == LdapReply.SUCCESS)
		{
			return new LdapWriteResultV1(directory.Redact(dn), true);
		}

		// Servers use different codes for "is already" and "is not": the group itself is asked
		bool isMember = await ReadAsync(directory, dn, $"({attribute}={LdapFilter.Escape(member)})", [CLASS], cancellationToken)
			.ConfigureAwait(false) is not null;
		// Members that may not be read look like no members, so only a server that says so has nothing to remove
		return isMember == add && (add || reply.Code is NO_SUCH_ATTRIBUTE or UNWILLING_TO_PERFORM)
			? new LdapWriteResultV1(directory.Redact(dn), false)
			: throw Refused(directory, "change the members", reply);
	}

	// A member whose classes cannot be seen could be a group
	private static async Task RefuseGroupAsync(Directory directory, string member, CancellationToken cancellationToken)
	{
		LdapRecord? record = await ReadAsync(directory, member, ANY, [CLASS], cancellationToken).ConfigureAwait(false);
		string?[] classes = record is null ? [] : Classes(record);
		if (classes.Length == 0)
		{
			throw Refuse("The object classes of the member cannot be read, so it cannot be told from a group.");
		}

		if (classes.Any(static value => value is not null && _groupClasses.Contains(value)))
		{
			throw Refuse("The member is a group: adding it needs LdapStepOptions.AllowNestedGroups.");
		}
	}

	private static string?[] Classes(LdapRecord record)
		=> [.. record.Attributes.Where(static pair => pair.Key.Equals(CLASS, StringComparison.OrdinalIgnoreCase)).SelectMany(static pair => pair.Value).Select(Text)];

	private static async Task<string> MemberAttributeAsync(Directory directory, string dn, CancellationToken cancellationToken)
	{
		LdapRecord record = await ReadAsync(directory, dn, ANY, [CLASS], cancellationToken).ConfigureAwait(false)
			?? throw Refuse("The group does not exist.");
		string?[] classes = Classes(record);
		bool Has(string name) => classes.Contains(name, StringComparer.OrdinalIgnoreCase);
		if (Has("groupOfUniqueNames"))
		{
			return "uniqueMember";
		}

		return Has("posixGroup") && !Has("group") && !Has("groupOfNames")
			? throw Refuse("The group is a posixGroup, whose members are user ids and not names; these steps do not change it.")
			: "member";
	}

	private async Task<LdapWriteResultV1> ChangeAccountAsync(
		string operation, LdapAccountRequestV1 request, bool enable, StepRunContext? context, CancellationToken cancellationToken)
	{
		RequireWrite(operation);
		string dn = Within(request.Dn).ToString();

		using Directory directory = await ConnectAsync(request.Connection, context, cancellationToken).ConfigureAwait(false);
		int flags = await FlagsAsync(directory, dn, cancellationToken).ConfigureAwait(false);
		int wanted = enable ? flags & ~ACCOUNT_DISABLED : flags | ACCOUNT_DISABLED;
		if (wanted == flags)
		{
			return new LdapWriteResultV1(directory.Redact(dn), false);
		}

		// Removing the value that was read and adding the new one fails when another change came between
		LdapReply reply = await directory.Session
			.ModifyAsync(
				dn,
				[
					new LdapChange(FLAGS, LdapChangeKind.Delete, [flags.ToString(CultureInfo.InvariantCulture)]),
					new LdapChange(FLAGS, LdapChangeKind.Add, [wanted.ToString(CultureInfo.InvariantCulture)]),
				],
				cancellationToken)
			.ConfigureAwait(false);
		if (reply.Code == LdapReply.SUCCESS)
		{
			return new LdapWriteResultV1(directory.Redact(dn), true);
		}

		int now = await FlagsAsync(directory, dn, cancellationToken).ConfigureAwait(false);
		return ((now & ACCOUNT_DISABLED) == 0) == enable
			? new LdapWriteResultV1(directory.Redact(dn), false)
			: throw Refused(directory, "change the account", reply);
	}

	private static async Task<int> FlagsAsync(Directory directory, string dn, CancellationToken cancellationToken)
	{
		LdapRecord record = await ReadAsync(directory, dn, ANY, [FLAGS], cancellationToken).ConfigureAwait(false)
			?? throw Refuse("The account does not exist.");
		string? value = record.Attributes
			.Where(static pair => pair.Key.Equals(FLAGS, StringComparison.OrdinalIgnoreCase))
			.SelectMany(static pair => pair.Value)
			.Select(Text)
			.FirstOrDefault();
		return int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int flags)
			? flags
			: throw Refuse("The entry has no userAccountControl: enabling and disabling work on Active Directory accounts only.");
	}

	private async Task<LdapWriteResultV1> MoveAsync(LdapMoveRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		RequireWrite("Move");
		DistinguishedName source = Within(request.Dn);
		if (options.AllowedBaseDns.Any(allowed => source.Matches(DistinguishedName.Parse(allowed))))
		{
			throw Refuse("An allowed tree itself cannot be moved.");
		}

		DistinguishedName parent = Within(request.NewParentDn);
		if (parent.IsWithin(source))
		{
			throw Refuse("An entry cannot be moved below itself.");
		}

		string dn = source.ToString();
		string target = $"{source.Leaf},{parent}";

		using Directory directory = await ConnectAsync(request.Connection, context, cancellationToken).ConfigureAwait(false);
		if (source.Parent.Matches(parent))
		{
			return await ReadAsync(directory, dn, ANY, [CLASS], cancellationToken).ConfigureAwait(false) is not null
				? new LdapWriteResultV1(directory.Redact(target), false)
				: throw Refuse("The entry does not exist.");
		}

		LdapReply reply = await directory.Session.MoveAsync(dn, parent.ToString(), source.Leaf, cancellationToken).ConfigureAwait(false);
		if (reply.Code == LdapReply.SUCCESS)
		{
			return new LdapWriteResultV1(directory.Redact(target), true);
		}

		// Moved already: the server says the old name is not there, and the new one is. A refusal of rights is never taken for that.
		bool moved = reply.Code == LdapReply.NO_SUCH_OBJECT && await ReadAsync(directory, dn, ANY, [CLASS], cancellationToken).ConfigureAwait(false) is null
			&& await ReadAsync(directory, target, ANY, [CLASS], cancellationToken).ConfigureAwait(false) is not null;
		return moved ? new LdapWriteResultV1(directory.Redact(target), false) : throw Refused(directory, "move the entry", reply);
	}
}
