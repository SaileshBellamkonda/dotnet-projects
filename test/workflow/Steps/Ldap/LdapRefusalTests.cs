// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>Everything that is refused is refused before the server is called.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LdapRefusalTests
{
	private const string OUTSIDE = "cn=root,dc=example,dc=com";

	private static async Task<string> RefusedAsync(LdapStepsHost host, Func<Task> run)
	{
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(run).ConfigureAwait(true);
		Assert.Empty(host.Directory.Calls);
		Assert.Empty(host.Directory.Opened);
		Assert.DoesNotContain(LdapStepsHost.PASSWORD, failure.Message, StringComparison.Ordinal);
		return failure.Message;
	}

	[Theory]
	[InlineData("Search")]
	[InlineData("GetEntry")]
	[InlineData("CreateEntry")]
	[InlineData("SetAttributes")]
	[InlineData("AddGroupMember")]
	[InlineData("RemoveGroupMember")]
	[InlineData("EnableUser")]
	[InlineData("DisableUser")]
	[InlineData("Move")]
	public async Task ANameOutsideTheAllowedTrees_IsRefused(string step)
	{
		using LdapStepsHost host = new();

		_ = await RefusedAsync(host, () => step switch
		{
			"Search" => host.SearchAsync(baseDn: "dc=example,dc=com"),
			"GetEntry" => host.GetAsync(OUTSIDE),
			"CreateEntry" => host.CreateAsync(OUTSIDE, ("sn", "x")),
			"SetAttributes" => host.SetAsync("cn=x\\," + LdapStepsHost.BASE, ("sn", "x")),
			"AddGroupMember" => host.AddMemberAsync(member: OUTSIDE),
			"RemoveGroupMember" => host.RemoveMemberAsync(member: OUTSIDE),
			"EnableUser" => host.EnableAsync(OUTSIDE),
			"DisableUser" => host.DisableAsync(OUTSIDE),
			_ => host.MoveAsync(LdapStepsHost.USER, "dc=example,dc=com"),
		});
	}

	[Fact]
	public async Task NothingIsAllowedByDefault()
	{
		using LdapStepsHost host = new(static options => options.AllowedBaseDns.Clear());

		Assert.Contains("AllowedBaseDns", await RefusedAsync(host, () => host.SearchAsync()), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("CreateEntry")]
	[InlineData("SetAttributes")]
	[InlineData("AddGroupMember")]
	[InlineData("RemoveGroupMember")]
	[InlineData("EnableUser")]
	[InlineData("DisableUser")]
	[InlineData("Move")]
	public async Task AWriteThatIsNotEnabled_IsRefused(string step)
	{
		using LdapStepsHost host = new(static options => options.AllowedWriteOperations.Clear());

		Assert.Contains("AllowedWriteOperations", await RefusedAsync(host, () => step switch
		{
			"CreateEntry" => host.CreateAsync("cn=new," + LdapStepsHost.BASE, ("sn", "x")),
			"SetAttributes" => host.SetAsync(LdapStepsHost.USER, ("sn", "x")),
			"AddGroupMember" => host.AddMemberAsync(),
			"RemoveGroupMember" => host.RemoveMemberAsync(),
			"EnableUser" => host.EnableAsync(),
			"DisableUser" => host.DisableAsync(),
			_ => host.MoveAsync(LdapStepsHost.USER, LdapStepsHost.GROUPS),
		}), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("cn=admins," + LdapStepsHost.GROUPS)]
	[InlineData("cn=staff\\," + LdapStepsHost.GROUPS)]
	public async Task AGroupThatIsNotListed_IsRefused(string group)
	{
		using LdapStepsHost host = new();

		_ = await RefusedAsync(host, () => host.AddMemberAsync(group));
		_ = await RefusedAsync(host, () => host.RemoveMemberAsync(group));
	}

	[Fact]
	public async Task AListedGroupOutsideTheAllowedTrees_IsRefused()
	{
		using LdapStepsHost host = new(static options => options.AllowedGroupDns.Add("cn=x,dc=example,dc=com"));

		_ = await RefusedAsync(host, () => host.AddMemberAsync("cn=x,dc=example,dc=com"));
	}

	[Theory]
	[InlineData("userPassword")]
	[InlineData("USERPASSWORD")]
	[InlineData("unicodePwd")]
	[InlineData("unixUserPassword")]
	[InlineData("ms-Mcs-AdmPwd")]
	[InlineData("msLAPS-Password")]
	[InlineData("msLAPS-EncryptedPassword")]
	[InlineData("msDS-ManagedPassword")]
	[InlineData("userPassword;binary")]
	[InlineData("2.5.4.35")]
	[InlineData("*")]
	public async Task APasswordAttribute_IsNeverReadNorFilteredNorWritten_WhateverTheListsSay(string name)
	{
		using LdapStepsHost host = new(options =>
		{
			options.ReadableAttributes = [name, "cn"];
			options.WritableAttributes.Add(name);
		});

		_ = await RefusedAsync(host, () => host.SearchAsync(attributes: [name]));
		_ = await RefusedAsync(host, () => host.SearchAsync($"({name}=a*)"));
		_ = await RefusedAsync(host, () => host.GetAsync(LdapStepsHost.USER, name));
		_ = await RefusedAsync(host, () => host.SetAsync(LdapStepsHost.USER, (name, "x")));
		_ = await RefusedAsync(host, () => host.CreateAsync("cn=new," + LdapStepsHost.BASE, (name, "x")));
	}

	[Theory]
	[InlineData("member")]
	[InlineData("uniqueMember")]
	[InlineData("memberUid")]
	[InlineData("memberOf")]
	[InlineData("primaryGroupID")]
	[InlineData("userAccountControl")]
	[InlineData("servicePrincipalName")]
	[InlineData("sIDHistory")]
	[InlineData("nTSecurityDescriptor")]
	[InlineData("objectClass")]
	[InlineData("msDS-AllowedToDelegateTo")]
	[InlineData("msDS-AllowedToActOnBehalfOfOtherIdentity")]
	[InlineData("msDS-KeyCredentialLink")]
	[InlineData("altSecurityIdentities")]
	[InlineData("MEMBER;x")]
	public async Task AGuardedAttribute_IsNotWrittenByTheGeneralWrites(string name)
	{
		using LdapStepsHost host = new(options => options.WritableAttributes.Add(name));

		_ = await RefusedAsync(host, () => host.SetAsync(LdapStepsHost.USER, (name, "x")));
		_ = await RefusedAsync(host, () => host.CreateAsync("cn=new," + LdapStepsHost.BASE, (name, "x")));
		_ = await RefusedAsync(host, () => host.CreateAsync($"{name}=x,{LdapStepsHost.BASE}", ("sn", "x")));
	}

	[Theory]
	[InlineData("(mail=a)")]
	[InlineData("(userAccountControl=512)")]
	[InlineData("(&(cn=a)(memberOf=x))")]
	public async Task AFilterOnAnAttributeThatIsNotReadable_IsRefused(string filter)
	{
		using LdapStepsHost host = new(static options => options.ReadableAttributes = ["cn"]);

		_ = await RefusedAsync(host, () => host.SearchAsync(filter));
	}

	[Fact]
	public async Task AnEmptyReadableList_RefusesEveryRead()
	{
		using LdapStepsHost host = new(static options => options.ReadableAttributes = []);

		_ = await RefusedAsync(host, () => host.SearchAsync());
		_ = await RefusedAsync(host, () => host.GetAsync());
	}

	[Fact]
	public async Task AnAttributeThatIsNotWritable_IsRefused()
	{
		using LdapStepsHost host = new();

		_ = await RefusedAsync(host, () => host.SetAsync(LdapStepsHost.USER, ("title", "x")));
	}

	[Fact]
	public async Task MovingAnAllowedTreeItself_IsRefused()
	{
		using LdapStepsHost host = new();

		_ = await RefusedAsync(host, () => host.MoveAsync(LdapStepsHost.BASE, LdapStepsHost.GROUPS));
	}

	[Theory]
	[InlineData("missing", "")]
	[InlineData("other", "")]
	[InlineData("dir", "Connections:dir:Auth:Password=")]
	[InlineData("dir", "Connections:dir:Auth:UserName=")]
	[InlineData("dir", "Connections:dir:Tls=None")]
	[InlineData("dir", "Connections:dir:Tls=Sometimes")]
	[InlineData("dir", "Connections:dir:Port=0")]
	[InlineData("dir", "Connections:dir:Host=ldap://evil")]
	[InlineData("dir", "Ldap:Password=")]
	[InlineData("dir", "Connections:dir:AllowedSteps:0=Ldap/GetEntry")]
	public async Task AConnectionThatCannotBeUsed_IsRefused(string connection, string setting)
	{
		ArgumentNullException.ThrowIfNull(setting);
		string[] parts = setting.Split('=', 2);
		using LdapStepsHost host = new(settings: setting.Length == 0 ? null : new() { [parts[0]] = parts[1] });

		_ = await RefusedAsync(host, () => host.SearchAsync(connection: connection));
	}

	[Fact]
	public async Task AStepWithoutItsName_DoesNotReachTheGuardedConnection()
	{
		using LdapStepsHost host = new();

		_ = await RefusedAsync(host, () => host.Steps.SearchV1Async(
			new LdapSearchRequestV1("dir", LdapStepsHost.BASE, "(cn=a)"), context: null, TestContext.Current.CancellationToken));
	}

	[Theory]
	[InlineData(false, "user")]
	[InlineData(true, "person")]
	public async Task CreateEntry_RefusesAClassThatIsNotListed(bool none, string objectClass)
	{
		using LdapStepsHost host = new(options =>
		{
			if (none)
			{
				options.AllowedObjectClasses.Clear();
			}
		});

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.Steps.CreateEntryV1Async(
			new LdapCreateEntryRequestV1("dir", "cn=new," + LdapStepsHost.BASE, ["person", objectClass], new Dictionary<string, IReadOnlyList<string>> { ["sn"] = ["x"] }),
			host.Context("Ldap/CreateEntry"),
			TestContext.Current.CancellationToken));

		Assert.Contains("AllowedObjectClasses", failure.Message, StringComparison.Ordinal);
		Assert.Empty(host.Directory.Calls);
	}

	[Theory]
	[InlineData("msPKIAccountCredentials")]
	[InlineData("msPKIDPAPIMasterKeys")]
	[InlineData("msPKI-CredentialRoamingTokens")]
	[InlineData("ipaNTHash")]
	[InlineData("passwordHistory")]
	[InlineData("sambaClearTextPassword")]
	[InlineData("olcSyncrepl")]
	public async Task FurtherSecrets_AreNeverRead(string attribute)
	{
		using LdapStepsHost host = new(options => options.ReadableAttributes = [attribute]);

		_ = await Assert.ThrowsAsync<StepFailureException>(() => host.GetAsync(LdapStepsHost.USER, attribute));
		_ = await Assert.ThrowsAsync<StepFailureException>(() => host.SearchAsync($"({attribute}=*)"));

		Assert.Empty(host.Directory.Calls);
	}
}
