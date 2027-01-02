// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.Workflow.Engine;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>The LDAP steps as a host registers them, over a directory in memory.</summary>
internal sealed class LdapStepsHost : IDisposable
{
	public const string PASSWORD = "pw-9d41c7e2b6";
	public const string BASE = "ou=people,dc=example,dc=com";
	public const string GROUPS = "ou=groups,dc=example,dc=com";
	public const string USER = "cn=ann," + BASE;
	public const string GROUP = "cn=staff," + GROUPS;

	private readonly ServiceProvider _provider;
	private readonly string? _serviceKey;

	public LdapStepsHost(Action<LdapStepOptions>? configure = null, Dictionary<string, string?>? settings = null, string? serviceKey = null)
	{
		_serviceKey = serviceKey;
		Dictionary<string, string?> values = new()
		{
			["Ldap:Password"] = PASSWORD,
			["Connections:dir:Type"] = "ldap",
			["Connections:dir:Host"] = "dc1.example.com",
			["Connections:dir:Auth:UserName"] = "cn=svc,dc=example,dc=com",
			["Connections:dir:Auth:Password"] = "secret:config:Ldap:Password",
			["Connections:other:Type"] = "http",
			["Connections:other:BaseAddress"] = "https://example.com/",
		};
		foreach ((string key, string? value) in settings ?? [])
		{
			values[key] = value;
		}

		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

		ServiceCollection services = [];
		_ = services.AddSingleton(configuration);
		_ = services.AddConnections(configuration);
		_ = services.AddSingleton<ILogger<LdapSteps>>(Log);
		_ = services.AddSingleton(new LdapSessions
		{
			OpenAsync = (opened, _) =>
			{
				Directory.Opened.Add(opened);
				return Directory.OnOpen is { } failure ? Task.FromException<ILdapSession>(failure) : Task.FromResult<ILdapSession>(Directory);
			},
		});
		_ = services.AddWorkflowWorker(builder => builder.AddLdapSteps(serviceKey));
		_ = services.Configure<LdapStepOptions>(serviceKey ?? Microsoft.Extensions.Options.Options.DefaultName, options =>
		{
			options.AllowedBaseDns.Add(BASE);
			options.AllowedBaseDns.Add(GROUPS);
			options.AllowedGroupDns.Add(GROUP);
			foreach (string operation in (string[])["CreateEntry", "SetAttributes", "AddGroupMember", "RemoveGroupMember", "EnableUser", "DisableUser", "Move"])
			{
				options.AllowedWriteOperations.Add(operation);
			}

			options.WritableAttributes.Add("description");
			options.WritableAttributes.Add("sn");
			options.WritableAttributes.Add("cn");
			options.AllowedObjectClasses.Add("person");
			configure?.Invoke(options);
		});
		_provider = services.BuildServiceProvider();

		Directory.Put(USER, ("objectClass", "person"), ("cn", "ann"), ("sn", "Lee"), ("userPassword", "hash-of-ann"), ("userAccountControl", "512"));
		Directory.Put(GROUP, ("objectClass", "group"), ("member", "cn=bob," + BASE));
	}

	public FakeDirectory Directory { get; } = new();

	public RecordingLogger Log { get; } = new();

	public IServiceProvider Services => _provider;

	public ILdapSteps Steps => _provider.GetRequiredKeyedService<ILdapSteps>(_serviceKey);

	public StepRunContext Context(string step) => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = "test" },
		StepName = _serviceKey is null ? step : $"{_serviceKey}/{step}",
	};

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public Task<LdapSearchResultV1> SearchAsync(string filter = "(cn=*)", string[]? values = null, string[]? attributes = null, string baseDn = BASE, string connection = "dir")
		=> Steps.SearchV1Async(new LdapSearchRequestV1(connection, baseDn, filter, values, Attributes: attributes), Context("Ldap/Search"), Token);

	public Task<LdapGetEntryResultV1> GetAsync(string dn = USER, params string[] attributes)
		=> Steps.GetEntryV1Async(new LdapGetEntryRequestV1("dir", dn, attributes.Length == 0 ? null : attributes), Context("Ldap/GetEntry"), Token);

	public Task<LdapWriteResultV1> CreateAsync(string dn, params (string Name, string Value)[] attributes)
		=> Steps.CreateEntryV1Async(new LdapCreateEntryRequestV1("dir", dn, ["person"], Values(attributes)), Context("Ldap/CreateEntry"), Token);

	public Task<LdapWriteResultV1> SetAsync(string dn, params (string Name, string Value)[] attributes)
		=> Steps.SetAttributesV1Async(new LdapSetAttributesRequestV1("dir", dn, Values(attributes)), Context("Ldap/SetAttributes"), Token);

	public Task<LdapWriteResultV1> AddMemberAsync(string group = GROUP, string member = USER)
		=> Steps.AddGroupMemberV1Async(new LdapGroupMemberRequestV1("dir", group, member), Context("Ldap/AddGroupMember"), Token);

	public Task<LdapWriteResultV1> RemoveMemberAsync(string group = GROUP, string member = USER)
		=> Steps.RemoveGroupMemberV1Async(new LdapGroupMemberRequestV1("dir", group, member), Context("Ldap/RemoveGroupMember"), Token);

	public Task<LdapWriteResultV1> EnableAsync(string dn = USER)
		=> Steps.EnableUserV1Async(new LdapAccountRequestV1("dir", dn), Context("Ldap/EnableUser"), Token);

	public Task<LdapWriteResultV1> DisableAsync(string dn = USER)
		=> Steps.DisableUserV1Async(new LdapAccountRequestV1("dir", dn), Context("Ldap/DisableUser"), Token);

	public Task<LdapWriteResultV1> MoveAsync(string dn, string parent)
		=> Steps.MoveV1Async(new LdapMoveRequestV1("dir", dn, parent), Context("Ldap/Move"), Token);

	public void Dispose() => _provider.Dispose();

	private static Dictionary<string, IReadOnlyList<string>> Values((string Name, string Value)[] attributes)
		=> attributes.GroupBy(static attribute => attribute.Name).ToDictionary(
			static group => group.Key,
			static group => (IReadOnlyList<string>)[.. group.Select(static attribute => attribute.Value).Where(static value => value.Length > 0)]);
}

/// <summary>Keeps what the steps log.</summary>
internal sealed class RecordingLogger : ILogger<LdapSteps>
{
	public ConcurrentQueue<string> Entries { get; } = new();

	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		=> Entries.Enqueue($"{formatter(state, exception)} {exception}");
}
