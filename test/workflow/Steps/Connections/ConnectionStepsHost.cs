// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Steps.Connections;

/// <summary>A worker with the connection steps over a store in memory, with testers that answer as a test sets them.</summary>
internal sealed class ConnectionStepsHost : IAsyncDisposable
{
	/// <summary>A value that must never leave the worker.</summary>
	public const string SECRET = "zq9secret";

	private readonly ServiceProvider _services;

	public ConnectionStepsHost()
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
		{
			["Connections:crm:Type"] = "fake",
			["Connections:crm:Token"] = SECRET,
			["Connections:limited:Type"] = "fake",
			["Connections:limited:AllowedSteps:0"] = "Other/*",
			["Connections:admitted:Type"] = "FAKE",
			["Connections:admitted:AllowedSteps:0"] = "Connections/*",
			["Connections:mail:Type"] = "smtp",
		}).Build();
		ServiceCollection services = new();
		_ = services.AddConnections(configuration);
		_ = services.AddSingleton<IConnectionTester>(Tester);
		_ = services.AddInMemoryWorkflowStore(static options => options.HubName = "default");
		_ = services.AddWorkflowWorker(static builder => builder.AddConnectionSteps().AddConnectionTestWorkflow());
		_ = services.AddWorkflowClient();
		_services = services.BuildServiceProvider();
	}

	public FakeTester Tester { get; } = new();

	public IServiceProvider Services => _services;

	public IConnectionSteps Steps => _services.GetRequiredService<IConnectionSteps>();

	public ValueTask DisposeAsync() => _services.DisposeAsync();

	/// <summary>The tester of the type <c>fake</c>.</summary>
	internal sealed class FakeTester : IConnectionTester
	{
		public ConnectionFailureReason Reason { get; set; }

		public Exception? Failure { get; set; }

		public List<string> Tested { get; } = [];

		public string Type => "fake";

		public ValueTask<ConnectionTestResult> TestAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
		{
			Tested.Add(connection.Name);
			if (Failure is not null)
			{
				return ValueTask.FromException<ConnectionTestResult>(Failure);
			}

			return ValueTask.FromResult(new ConnectionTestResult
			{
				Succeeded = Reason == ConnectionFailureReason.None,
				StatusClass = 2,
				Latency = TimeSpan.FromMilliseconds(5),
				Reason = Reason,
			});
		}
	}
}
