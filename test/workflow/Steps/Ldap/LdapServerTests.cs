// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Engine;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>The steps against an OpenLDAP server, over the client library of the system.</summary>
/// <param name="server">The server.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LdapServerTests(LdapServerFixture server) : IClassFixture<LdapServerFixture>
{
	private const string PEOPLE = "ou=people,dc=example,dc=com";
	private const string GROUPS = "ou=groups,dc=example,dc=com";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static StepRunContext Context(string step) => new() { Instance = new WorkflowInstanceId { InstanceId = "docker" }, StepName = step };

	// A host of its own per test, with the real session
	private ServiceProvider Build(string tls = "Ldaps", bool trust = true, string password = LdapServerFixture.PASSWORD, int maxResults = 100, int? port = null)
	{
		IConfiguration configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string?>
			{
				["Ldap:Password"] = password,
				["Connections:dir:Type"] = "ldap",
				["Connections:dir:Host"] = server.Host,
				["Connections:dir:Port"] = (port ?? (tls == "Ldaps" ? server.TlsPort : server.Port)).ToString(CultureInfo.InvariantCulture),
				["Connections:dir:Tls"] = tls,
				["Connections:dir:Auth:UserName"] = "cn=admin,dc=example,dc=com",
				["Connections:dir:Auth:Password"] = "secret:config:Ldap:Password",
			})
			.Build();
		ServiceCollection services = [];
		_ = services.AddSingleton(configuration);
		_ = services.AddConnections(configuration);
		_ = services.AddWorkflowWorker(static builder => builder.AddLdapSteps());
		_ = services.Configure<LdapStepOptions>(options =>
		{
			options.AllowedBaseDns.Add(PEOPLE);
			options.AllowedBaseDns.Add(GROUPS);
			options.AllowedGroupDns.Add("cn=staff," + GROUPS);
			options.AllowedGroupDns.Add("cn=unique," + GROUPS);
			foreach (string operation in (string[])["CreateEntry", "SetAttributes", "AddGroupMember", "RemoveGroupMember", "DisableUser", "Move"])
			{
				options.AllowedObjectClasses.Add("inetOrgPerson");
				options.AllowedWriteOperations.Add(operation);
			}

			options.WritableAttributes.Add("cn");
			options.WritableAttributes.Add("sn");
			options.WritableAttributes.Add("description");
			options.AllowPlaintext = tls == "None";
			options.MaxResults = maxResults;
			options.TrustedCertificateDirectory = trust ? server.CertificateDirectory : null;
		});
		return services.BuildServiceProvider();
	}

	private static Task<LdapSearchResultV1> SearchAsync(ServiceProvider provider, string filter, params string[] values)
		=> provider.GetRequiredService<ILdapSteps>().SearchV1Async(new LdapSearchRequestV1("dir", PEOPLE, filter, values), Context("Ldap/Search"), Token);

	[Theory]
	[InlineData("Ldaps")]
	[InlineData("StartTls")]
	[InlineData("None")]
	public async Task Search_Answers_OverEveryMode(string tls)
	{
		ArgumentNullException.ThrowIfNull(tls);
		await using ServiceProvider provider = Build(tls, trust: tls != "None");

		LdapSearchResultV1 result = await SearchAsync(provider, "(cn={0})", "ann");

		LdapEntryV1 entry = Assert.Single(result.Entries);
		Assert.Equal("ann@example.com", Assert.Single(entry.Attributes["mail"]));
		Assert.DoesNotContain("userPassword", entry.Attributes.Keys.Concat(entry.BinaryAttributes.Keys), StringComparer.OrdinalIgnoreCase);
	}

	[Theory]
	[InlineData("Ldaps")]
	[InlineData("StartTls")]
	public async Task ACertificateOfAnUnknownAuthority_IsRefused(string tls)
	{
		await using ServiceProvider provider = Build(tls, trust: false);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => SearchAsync(provider, "(cn=ann)"));

		Assert.Contains("connection 'dir' failed", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Ldaps")]
	[InlineData("StartTls")]
	public async Task ThePassword_NeverCrossesTheNetworkInClear(string tls)
	{
		ArgumentNullException.ThrowIfNull(tls);
		using RecordingProxy proxy = new(server.Host, tls == "Ldaps" ? server.TlsPort : server.Port);
		await using (ServiceProvider provider = Build(tls, port: proxy.Port))
		{
			Assert.Single((await SearchAsync(provider, "(cn=ann)")).Entries);
		}

		string sent = System.Text.Encoding.Latin1.GetString(proxy.Sent);
		Assert.NotEmpty(sent);
		Assert.DoesNotContain(LdapServerFixture.PASSWORD, sent, StringComparison.Ordinal);
		Assert.DoesNotContain("cn=admin", sent, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AWrongPassword_IsUnauthorized()
	{
		await using ServiceProvider provider = Build(password: "wrong-51aa");

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => SearchAsync(provider, "(cn=ann)"));

		Assert.Contains("Unauthorized", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("wrong-51aa", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AValueWithFilterSyntax_IsTakenAsText()
	{
		await using ServiceProvider provider = Build();

		Assert.Empty((await SearchAsync(provider, "(cn={0})", "*")).Entries);
		Assert.Empty((await SearchAsync(provider, "(cn={0})", "ann)(cn=*")).Entries);
	}

	[Fact]
	public async Task Search_StopsAtTheLimit()
	{
		await using ServiceProvider provider = Build(maxResults: 1);

		LdapSearchResultV1 result = await SearchAsync(provider, "(sn=*)");

		Assert.True(result.Truncated);
		Assert.Single(result.Entries);
	}

	[Fact]
	public async Task Entries_AreCreatedChangedAndMoved_AndARepeatSucceeds()
	{
		await using ServiceProvider provider = Build();
		ILdapSteps steps = provider.GetRequiredService<ILdapSteps>();
		// A comma and a plus in the value: the name must reach the server as it was judged
		const string DN = "cn=new\\, one\\+two," + PEOPLE;
		LdapCreateEntryRequestV1 create = new("dir", DN, ["inetOrgPerson"], new Dictionary<string, IReadOnlyList<string>> { ["sn"] = ["One"], ["cn"] = ["new, one+two"] });

		Assert.True((await steps.CreateEntryV1Async(create, Context("Ldap/CreateEntry"), Token)).Changed);
		Assert.False((await steps.CreateEntryV1Async(create, Context("Ldap/CreateEntry"), Token)).Changed);

		LdapSetAttributesRequestV1 set = new("dir", DN, new Dictionary<string, IReadOnlyList<string>> { ["sn"] = ["Two"], ["description"] = [] });
		_ = await steps.SetAttributesV1Async(set, Context("Ldap/SetAttributes"), Token);

		LdapMoveRequestV1 move = new("dir", DN, GROUPS);
		LdapWriteResultV1 moved = await steps.MoveV1Async(move, Context("Ldap/Move"), Token);
		Assert.True(moved.Changed);
		Assert.False((await steps.MoveV1Async(move, Context("Ldap/Move"), Token)).Changed);
		LdapGetEntryResultV1 read = await steps.GetEntryV1Async(new LdapGetEntryRequestV1("dir", moved.Dn), Context("Ldap/GetEntry"), Token);
		Assert.Equal("Two", Assert.Single(read.Entry!.Attributes["sn"]));
		Assert.False((await steps.GetEntryV1Async(new LdapGetEntryRequestV1("dir", DN), Context("Ldap/GetEntry"), Token)).Found);
	}

	[Theory]
	[InlineData("cn=staff," + GROUPS)]
	[InlineData("cn=unique," + GROUPS)]
	public async Task Members_AreAddedAndRemovedOnce(string group)
	{
		await using ServiceProvider provider = Build();
		ILdapSteps steps = provider.GetRequiredService<ILdapSteps>();
		LdapGroupMemberRequestV1 request = new("dir", group, "cn=ann," + PEOPLE);

		Assert.True((await steps.AddGroupMemberV1Async(request, Context("Ldap/AddGroupMember"), Token)).Changed);
		Assert.False((await steps.AddGroupMemberV1Async(request, Context("Ldap/AddGroupMember"), Token)).Changed);
		Assert.True((await steps.RemoveGroupMemberV1Async(request, Context("Ldap/RemoveGroupMember"), Token)).Changed);
		Assert.False((await steps.RemoveGroupMemberV1Async(request, Context("Ldap/RemoveGroupMember"), Token)).Changed);
	}

	[Fact]
	public async Task Disable_FailsClearly_OnAServerWithoutTheAccountFlag()
	{
		await using ServiceProvider provider = Build();

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.GetRequiredService<ILdapSteps>()
			.DisableUserV1Async(new LdapAccountRequestV1("dir", "cn=ann," + PEOPLE), Context("Ldap/DisableUser"), Token));

		Assert.Contains("Active Directory", failure.Message, StringComparison.Ordinal);
	}
}
