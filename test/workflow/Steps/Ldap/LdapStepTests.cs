// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>The steps over the directory: what they return, and that a repeated write succeeds without a second effect.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LdapStepTests
{
	private const string NEW = "cn=new," + LdapStepsHost.BASE;

	[Fact]
	public async Task GetEntry_ReturnsReadableAttributesOnly()
	{
		using LdapStepsHost host = new();

		LdapGetEntryResultV1 result = await host.GetAsync();

		Assert.True(result.Found);
		Assert.Equal(["cn", "sn"], result.Entry!.Attributes.Keys.Order(StringComparer.Ordinal));
		Assert.Contains("search " + LdapStepsHost.USER + " Base (objectClass=*)", Assert.Single(host.Directory.Calls), StringComparison.Ordinal);
		Assert.DoesNotContain("userPassword", host.Directory.Calls[0], StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public async Task GetEntry_OfAnEntryThatIsNotThere_SaysSo()
	{
		using LdapStepsHost host = new();

		LdapGetEntryResultV1 result = await host.GetAsync(NEW);

		Assert.False(result.Found);
		Assert.Null(result.Entry);
	}

	[Fact]
	public async Task Search_JudgesWhatTheServerSends()
	{
		using LdapStepsHost host = new();
		host.Directory.OnSearch = static _ => FakeDirectory.Reply(
			LdapReply.SUCCESS,
			entries:
			[
				new LdapRecord(LdapStepsHost.USER, new Dictionary<string, IReadOnlyList<byte[]>>
				{
					["cn"] = ["ann"u8.ToArray()],
					["displayName"] = [new byte[] { 0xff, 0x00 }],
					["userPassword;binary"] = ["hash-of-ann"u8.ToArray()],
					["title"] = ["boss"u8.ToArray()],
				}),
				FakeDirectory.Record("cn=root,dc=example,dc=com", ("cn", "root")),
			]);

		LdapSearchResultV1 result = await host.SearchAsync("(cn={0})", ["a*"]);

		LdapEntryV1 entry = Assert.Single(result.Entries);
		Assert.Equal(["cn"], entry.Attributes.Keys);
		Assert.Equal(["displayName"], entry.BinaryAttributes.Keys);
		Assert.Equal("/wA=", Assert.Single(entry.BinaryAttributes["displayName"]));
		Assert.Contains("(cn=a\\2a)", Assert.Single(host.Directory.Calls), StringComparison.Ordinal);
	}

	[Fact]
	public async Task Search_MarksWhatALimitLeftOut()
	{
		using LdapStepsHost host = new(static options => options.MaxResults = 1);
		host.Directory.OnSearch = static _ => FakeDirectory.Reply(
			LdapReply.SIZE_LIMIT_EXCEEDED, entries: [FakeDirectory.Record(LdapStepsHost.USER, ("cn", "ann")), FakeDirectory.Record(NEW, ("cn", "new"))]);

		LdapSearchResultV1 result = await host.SearchAsync();

		Assert.True(result.Truncated);
		Assert.Single(result.Entries);
	}

	[Fact]
	public async Task CreateEntry_Creates_AndARepeatSucceeds()
	{
		using LdapStepsHost host = new();

		Assert.True((await host.CreateAsync(NEW, ("cn", "new"), ("sn", "N"))).Changed);
		Assert.False((await host.CreateAsync(NEW, ("cn", "new"), ("sn", "N"))).Changed);
		Assert.Equal(["person"], host.Directory.Entries[NEW]["objectClass"]);
		StepFailureException other = await Assert.ThrowsAsync<StepFailureException>(() => host.CreateAsync(NEW, ("sn", "other")));
		Assert.Contains("68", other.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task SetAttributes_Replaces()
	{
		using LdapStepsHost host = new();

		_ = await host.SetAsync(LdapStepsHost.USER, ("sn", "Park"), ("description", ""));

		Assert.Equal(["Park"], host.Directory.Entries[LdapStepsHost.USER]["sn"]);
		Assert.Empty(host.Directory.Entries[LdapStepsHost.USER]["description"]);
	}

	[Theory]
	[InlineData("group", "member")]
	[InlineData("groupOfUniqueNames", "uniqueMember")]
	public async Task Membership_IsAddedAndRemovedOnce(string objectClass, string attribute)
	{
		using LdapStepsHost host = new();
		host.Directory.Put(LdapStepsHost.GROUP, ("objectClass", objectClass), (attribute, "cn=bob," + LdapStepsHost.BASE));

		Assert.True((await host.AddMemberAsync()).Changed);
		Assert.False((await host.AddMemberAsync()).Changed);
		Assert.Contains(LdapStepsHost.USER, host.Directory.Entries[LdapStepsHost.GROUP][attribute]);
		Assert.True((await host.RemoveMemberAsync()).Changed);
		Assert.False((await host.RemoveMemberAsync()).Changed);
		Assert.DoesNotContain(LdapStepsHost.USER, host.Directory.Entries[LdapStepsHost.GROUP][attribute]);
	}

	[Fact]
	public async Task APosixGroup_IsRefused()
	{
		using LdapStepsHost host = new();
		host.Directory.Put(LdapStepsHost.GROUP, ("objectClass", "posixGroup"));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.AddMemberAsync());

		Assert.Contains("posixGroup", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(host.Directory.Calls, static call => call.StartsWith("modify", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(512, false, 514)]
	[InlineData(514, true, 512)]
	[InlineData(66048, false, 66050)]
	public async Task EnableAndDisable_ChangeTheAccountFlagOnly(int before, bool enable, int after)
	{
		using LdapStepsHost host = new();
		host.Directory.Put(LdapStepsHost.USER, ("userAccountControl", before.ToString(CultureInfo.InvariantCulture)));

		Assert.True((await (enable ? host.EnableAsync() : host.DisableAsync()).ConfigureAwait(true)).Changed);
		Assert.False((await (enable ? host.EnableAsync() : host.DisableAsync()).ConfigureAwait(true)).Changed);
		Assert.Equal([after.ToString(CultureInfo.InvariantCulture)], host.Directory.Entries[LdapStepsHost.USER]["userAccountControl"]);
	}

	[Fact]
	public async Task Disable_OnAServerWithoutTheAccountFlag_SaysSo()
	{
		using LdapStepsHost host = new();
		host.Directory.Put(LdapStepsHost.USER, ("cn", "ann"));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.DisableAsync());

		Assert.Contains("Active Directory", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Move_Moves_AndARepeatSucceeds()
	{
		using LdapStepsHost host = new();

		LdapWriteResultV1 first = await host.MoveAsync(LdapStepsHost.USER, LdapStepsHost.GROUPS);
		LdapWriteResultV1 second = await host.MoveAsync(LdapStepsHost.USER, LdapStepsHost.GROUPS);

		Assert.Equal("cn=ann," + LdapStepsHost.GROUPS, first.Dn);
		Assert.True(first.Changed);
		Assert.False(second.Changed);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ARefusalOfTheServer_IsReportedWithoutTheSecret(bool signIn)
	{
		using LdapStepsHost host = new();
		string text = $"bad {LdapStepsHost.PASSWORD} here";
		if (signIn)
		{
			host.Directory.OnOpen = new LdapSessionException(ConnectionFailureReason.Unauthorized, text);
		}
		else
		{
			host.Directory.OnWrite = FakeDirectory.Reply(50, text);
		}

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.SetAsync(LdapStepsHost.USER, ("sn", "x")));

		Assert.Contains("[redacted]", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(LdapStepsHost.PASSWORD, failure.ToString() + string.Join('\n', host.Log.Entries), StringComparison.Ordinal);
		Assert.Null(failure.InnerException);
		Assert.NotEmpty(host.Log.Entries);
	}

	[Fact]
	public async Task TheSecretInAnAnswer_IsNotReturned()
	{
		using LdapStepsHost host = new();
		host.Directory.OnSearch = static _ => FakeDirectory.Reply(
			LdapReply.SUCCESS, entries: FakeDirectory.Record($"cn={LdapStepsHost.PASSWORD},{LdapStepsHost.BASE}", ("cn", LdapStepsHost.PASSWORD)));

		LdapSearchResultV1 result = await host.SearchAsync();

		Assert.DoesNotContain(LdapStepsHost.PASSWORD, System.Text.Json.JsonSerializer.Serialize(result), StringComparison.Ordinal);
		Assert.Equal("[redacted]", Assert.Single(Assert.Single(result.Entries).Attributes["cn"]));
	}

	[Theory]
	[InlineData("", 636, "Ldaps")]
	[InlineData("StartTls", 389, "StartTls")]
	public async Task TheConnection_IsProtectedByDefault(string tls, int port, string mode)
	{
		ArgumentNullException.ThrowIfNull(tls);
		using LdapStepsHost host = new(settings: tls.Length == 0 ? null : new() { ["Connections:dir:Tls"] = tls });

		_ = await host.GetAsync();

		LdapSettings opened = Assert.Single(host.Directory.Opened);
		Assert.Equal((port, mode), (opened.Port, opened.Tls.ToString()));
		Assert.DoesNotContain(LdapStepsHost.PASSWORD, opened.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public async Task TheTester_SignsIn_AndReturnsNoText()
	{
		using LdapStepsHost host = new();
		IConnectionTester tester = host.Services.GetServices<IConnectionTester>().Single(static candidate => candidate.Type == "ldap");
		ConnectionDefinition connection = (await host.Services.GetRequiredService<IConnectionSource>().GetAsync("dir", TestContext.Current.CancellationToken))!;

		ConnectionTestResult good = await tester.TestAsync(connection, TestContext.Current.CancellationToken);
		host.Directory.OnOpen = new LdapSessionException(ConnectionFailureReason.Unauthorized, LdapStepsHost.PASSWORD);
		ConnectionTestResult bad = await tester.TestAsync(connection, TestContext.Current.CancellationToken);

		Assert.True(good.Succeeded);
		Assert.Equal(ConnectionFailureReason.Unauthorized, bad.Reason);
		Assert.DoesNotContain(LdapStepsHost.PASSWORD, bad.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public async Task AServiceKey_OwnsItsStepNames()
	{
		using LdapStepsHost host = new(serviceKey: "hr");

		Assert.True((await host.GetAsync()).Found);
	}

	[Theory]
	[InlineData(16)]
	[InlineData(53)]
	public async Task RemoveGroupMember_ThatTheServerSaysIsNoMember_Succeeds(int code)
	{
		using LdapStepsHost host = new();
		host.Directory.OnWrite = FakeDirectory.Reply(code, "not there");

		Assert.False((await host.RemoveMemberAsync()).Changed);
	}

	[Theory]
	[InlineData(50)]
	[InlineData(65)]
	public async Task RemoveGroupMember_ThatIsRefused_Fails_AlthoughNoMemberIsSeen(int code)
	{
		// The same answer as for an account that may not read the members
		using LdapStepsHost host = new();
		host.Directory.OnWrite = FakeDirectory.Reply(code, "refused");

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.RemoveMemberAsync());

		Assert.Contains($"result code {code}", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("group")]
	[InlineData("groupOfNames")]
	[InlineData("groupOfUniqueNames")]
	[InlineData("posixGroup")]
	[InlineData("groupOfURLs")]
	public async Task AddGroupMember_RefusesAGroup_UnlessNestingIsAllowed(string objectClass)
	{
		const string INNER = "cn=inner," + LdapStepsHost.GROUPS;
		using LdapStepsHost refusing = new();
		refusing.Directory.Put(INNER, ("objectClass", objectClass));
		using LdapStepsHost allowing = new(static options => options.AllowNestedGroups = true);
		allowing.Directory.Put(INNER, ("objectClass", objectClass));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => refusing.AddMemberAsync(member: INNER));

		Assert.Contains("AllowNestedGroups", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(refusing.Directory.Calls, static call => call.StartsWith("modify", StringComparison.Ordinal));
		Assert.True((await allowing.AddMemberAsync(member: INNER)).Changed);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AddGroupMember_RefusesAMemberWhoseClassesCannotBeSeen(bool present)
	{
		const string HIDDEN = "cn=hidden," + LdapStepsHost.BASE;
		using LdapStepsHost host = new();
		if (present)
		{
			host.Directory.Put(HIDDEN, ("cn", "hidden"));
		}

		_ = await Assert.ThrowsAsync<StepFailureException>(() => host.AddMemberAsync(member: HIDDEN));

		Assert.DoesNotContain(host.Directory.Calls, static call => call.StartsWith("modify", StringComparison.Ordinal));
	}

	[Fact]
	public async Task Move_ThatIsRefused_Fails_AlthoughOnlyTheNewPlaceIsSeen()
	{
		const string SOURCE = "cn=hidden," + LdapStepsHost.BASE;
		using LdapStepsHost host = new();
		host.Directory.Put("cn=hidden," + LdapStepsHost.GROUPS, ("objectClass", "person"));
		host.Directory.OnWrite = FakeDirectory.Reply(50, "insufficient access");

		_ = await Assert.ThrowsAsync<StepFailureException>(() => host.MoveAsync(SOURCE, LdapStepsHost.GROUPS));
	}

	[Fact]
	public async Task SetAttributes_ThatRefusesToClear_Fails_AlthoughNoValueIsSeen()
	{
		using LdapStepsHost host = new();
		host.Directory.OnWrite = FakeDirectory.Reply(50, "insufficient access");

		_ = await Assert.ThrowsAsync<StepFailureException>(() => host.SetAsync(LdapStepsHost.USER, ("description", string.Empty)));
	}
}
