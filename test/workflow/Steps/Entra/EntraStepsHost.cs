// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Text.Json;

using GoldBull.Workflow.Engine;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.Entra;

/// <summary>The Entra steps as a host registers them, over a local server.</summary>
internal sealed class EntraStepsHost : IDisposable
{
	public const string TOKEN = "tok-4c81e07bd2";
	public const string UPN = "ann@example.com";
	public const string ID = "11111111-2222-3333-4444-555555555555";
	public const string GROUP = "66666666-7777-8888-9999-000000000000";

	private readonly ServiceProvider _provider;
	private readonly string? _serviceKey;

	public EntraStepsHost(Action<EntraStepOptions>? configure = null, string? serviceKey = null)
	{
		_serviceKey = serviceKey;
		IConfiguration configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string?>
			{
				["Keys:Token"] = TOKEN,
				["Connections:graph:Type"] = "entra",
				["Connections:graph:BaseAddress"] = Graph.Address,
				["Connections:graph:Network:AllowLoopback"] = "true",
				["Connections:graph:Auth:Kind"] = "Bearer",
				["Connections:graph:Auth:Token"] = "secret:config:Keys:Token",
				["Connections:graph:Retry:Delay"] = "00:00:00",
				["Connections:web:Type"] = "http",
				["Connections:web:BaseAddress"] = Graph.Address,
				["Connections:web:Network:AllowLoopback"] = "true",
			})
			.Build();

		ServiceCollection services = [];
		_ = services.AddSingleton(configuration);
		_ = services.AddConnections(configuration);
		_ = services.AddSingleton<ILogger<EntraSteps>>(Log);
		_ = services.AddWorkflowWorker(builder => builder.AddEntraSteps(serviceKey));
		_ = services.Configure<EntraStepOptions>(serviceKey ?? Microsoft.Extensions.Options.Options.DefaultName, options =>
		{
			options.AllowedUserDomains.Add("example.com");
			options.AllowedGroupIds.Add(GROUP);
			foreach (string operation in (string[])["CreateUser", "UpdateUser", "SetAccountEnabled", "AddGroupMember", "RemoveGroupMember", "RevokeSignInSessions"])
			{
				options.AllowedWriteOperations.Add(operation);
			}

			options.WritableProperties.Add("department");
			options.WritableProperties.Add("businessPhones");
			configure?.Invoke(options);
		});
		_provider = services.BuildServiceProvider();
	}

	public FakeGraph Graph { get; } = new();

	public RecordingLogger Log { get; } = new();

	public IServiceProvider Services => _provider;

	public IEntraSteps Steps => _provider.GetRequiredKeyedService<IEntraSteps>(_serviceKey);

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public static string User(string upn = UPN, bool enabled = true, string department = "IT", string id = ID)
		=> JsonSerializer.Serialize(new Dictionary<string, object?>
		{
			["id"] = id,
			["userPrincipalName"] = upn,
			["displayName"] = "Ann",
			["mailNickname"] = "ann",
			["department"] = department,
			["businessPhones"] = Array.Empty<string>(),
			["accountEnabled"] = enabled,
		});

	public static Dictionary<string, JsonElement> Values(params (string Name, object? Value)[] values)
		=> values.ToDictionary(static value => value.Name, static value => JsonSerializer.SerializeToElement(value.Value), StringComparer.Ordinal);

	public StepRunContext Context(string step) => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = "test" },
		StepName = _serviceKey is null ? step : $"{_serviceKey}/{step}",
	};

	public Task<EntraUserResultV1> GetAsync(string user = UPN, string connection = "graph")
		=> Steps.GetUserV1Async(new EntraUserRequestV1(connection, user), Context("Entra/GetUser"), Token);

	public Task<EntraFindUsersResultV1> FindAsync(string value, bool startsWith = false)
		=> Steps.FindUsersV1Async(new EntraFindUsersRequestV1("graph", EntraUserPropertyV1.DisplayName, value, startsWith), Context("Entra/FindUsers"), Token);

	public Task<EntraWriteResultV1> CreateAsync(string upn = UPN, params (string Name, object? Value)[] properties)
		=> Steps.CreateUserV1Async(
			new EntraCreateUserRequestV1("graph", upn, "Ann", "ann", Properties: properties.Length == 0 ? null : Values(properties)), Context("Entra/CreateUser"), Token);

	public Task<EntraWriteResultV1> UpdateAsync(string user = UPN, params (string Name, object? Value)[] properties)
		=> Steps.UpdateUserV1Async(new EntraUpdateUserRequestV1("graph", user, Values(properties)), Context("Entra/UpdateUser"), Token);

	public Task<EntraWriteResultV1> EnableAsync(bool enabled, string user = UPN)
		=> Steps.SetAccountEnabledV1Async(new EntraSetAccountEnabledRequestV1("graph", user, enabled), Context("Entra/SetAccountEnabled"), Token);

	public Task<EntraWriteResultV1> AddAsync(string group = GROUP, string user = UPN)
		=> Steps.AddGroupMemberV1Async(new EntraGroupMemberRequestV1("graph", group, user), Context("Entra/AddGroupMember"), Token);

	public Task<EntraWriteResultV1> RemoveAsync(string group = GROUP, string user = UPN)
		=> Steps.RemoveGroupMemberV1Async(new EntraGroupMemberRequestV1("graph", group, user), Context("Entra/RemoveGroupMember"), Token);

	public Task<EntraWriteResultV1> RevokeAsync(string user = UPN)
		=> Steps.RevokeSignInSessionsV1Async(new EntraUserRequestV1("graph", user), Context("Entra/RevokeSignInSessions"), Token);

	public void Dispose()
	{
		_provider.Dispose();
		Graph.Dispose();
	}
}

/// <summary>Keeps what the steps log.</summary>
internal sealed class RecordingLogger : ILogger<EntraSteps>
{
	public ConcurrentQueue<string> Entries { get; } = new();

	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		=> Entries.Enqueue($"{formatter(state, exception)} {exception}");
}
