// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.Connections;
using GoldBull.Workflow.Steps.Rest.Internal;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.Rest;

/// <summary>The real connection services with one <c>http</c> connection named <c>crm</c> to a server on the loopback address.</summary>
internal sealed class RestStepsHost : IDisposable
{
	public const string STEP = "Rest/crm/op";

	private readonly ServiceProvider _services;

	public RestStepsHost(params (string Key, string? Value)[] settings)
		: this(null, settings)
	{
	}

	public RestStepsHost(Action<IServiceCollection>? configure, params (string Key, string? Value)[] settings)
	{
		Dictionary<string, string?> values = new()
		{
			["Connections:crm:Type"] = "http",
			["Connections:crm:BaseAddress"] = Server.Address,
			["Connections:crm:Network:AllowLoopback"] = "true",
			["Connections:crm:Retry:MaxRetries"] = "0",
		};
		foreach ((string key, string? value) in settings)
		{
			// A key with a colon first is one of the whole configuration, any other one of the connection.
			values[key.StartsWith(':') ? key[1..] : "Connections:crm:" + key] = value;
		}

		ServiceCollection services = new();
		services.AddConnections(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
		configure?.Invoke(services);
		_services = services.BuildServiceProvider();
	}

	public RestStepsServer Server { get; } = new();

	public RestOperationStep Step(RestOperationDefinition operation, string connectionType = "http")
		=> new(
			new RestStepServices(
				_services.GetRequiredService<IConnectionSource>(),
				_services.GetRequiredService<IConnectionHttpClientProvider>(),
				_services.GetRequiredService<IConnectionPager>(),
				_services.GetRequiredService<IConnectionRedactor>()),
			_ => ValueTask.FromResult(new RestStepTarget("crm", connectionType, "op", operation)));

	public Task<JsonNode> RunAsync(RestOperationDefinition operation, object? arguments = null, string? key = null)
		=> RunUntilAsync(operation, TestContext.Current.CancellationToken, arguments, key);

	public async Task<JsonNode> RunUntilAsync(RestOperationDefinition operation, CancellationToken cancellationToken, object? arguments = null, string? key = null)
	{
		string? result = await Step(operation).Run(Context(token: cancellationToken), Input(arguments, key)).ConfigureAwait(false);
		return JsonNode.Parse(result!)!;
	}

	public static string Input(object? arguments, string? key = null, string connection = "crm")
		=> JsonSerializer.Serialize<object?[]>([connection, arguments ?? new { }, key]);

	public static StepRunContext Context(string step = STEP, CancellationToken? token = null) => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = "test" },
		StepName = step,
		StepVersion = "V1",
		CancellationToken = token ?? TestContext.Current.CancellationToken,
	};

	public void Dispose()
	{
		Server.Dispose();
		_services.Dispose();
	}
}
