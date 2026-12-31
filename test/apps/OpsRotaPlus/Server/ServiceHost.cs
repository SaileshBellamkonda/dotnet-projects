// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Alerts;
using GoldBull.OpsRotaPlus.Store;
using GoldBull.OpsRotaPlus.Workflow;
using GoldBull.Workflow;
using GoldBull.Workflow.Store;

using Microsoft.Extensions.Options;

namespace GoldBull.Apps.OpsRotaPlus.Server;

/// <summary>
/// A host running against a database of its own, with a rota to page: one assignment group with one level that notifies one
/// user by email after a second, and a fallback group.
/// </summary>
internal sealed class ServiceHost : IAsyncDisposable
{
	private ServiceHost(ServerFactory factory, HttpClient client, Guid userId, Guid assignmentGroupId)
	{
		Factory = factory;
		Client = client;
		UserId = userId;
		AssignmentGroupId = assignmentGroupId;
	}

	public ServerFactory Factory { get; }

	public HttpClient Client { get; }

	public Guid UserId { get; }

	public Guid AssignmentGroupId { get; }

	public IServiceProvider Services => Factory.Services;

	public static async Task<ServiceHost> StartAsync(
		DatabaseFixture database,
		Action<Dictionary<string, string?>>? configure = null,
		Action<IServiceCollection>? services = null,
		string environment = "Production",
		Action<ServerFactory>? listen = null)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string connectionString = await database.CreateDatabaseAsync().ConfigureAwait(false);
		Dictionary<string, string?> settings = ServerFactory.ValidSettings(connectionString);
		configure?.Invoke(settings);

		ServerFactory factory = new(settings, environment, services);
		// A browser needs a host that listens on a real port, and is told to before anything starts the host.
		if (listen is not null)
		{
			listen(factory);
			factory.StartServer();
		}

		HttpClient client = listen is null
			? factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") })
			: factory.CreateClient();

		IOpsRotaPlusDataOperations data = factory.Services.GetRequiredService<IOpsRotaPlusDataOperations>();
		Guid userId = await data.CreateUserAsync(new UserCreateRequest { UserId = "ada", Email = "ada@example.test" }, cancellationToken).ConfigureAwait(false);
		Guid groupId = await data.CreateAssignmentGroupAsync(new AssignmentGroupCreateRequest { GroupId = "db", GroupName = "Database" }, cancellationToken).ConfigureAwait(false);
		_ = await data.CreateEscalationMatrixAsync(
			new EscalationMatrixCreateRequest { AssignmentGroupId = groupId, Level = 1, DelaySeconds = 1, TargetUserId = userId, NotificationType = NotificationType.Email },
			cancellationToken).ConfigureAwait(false);
		Guid fallbackId = await data.CreateGroupAsync(new GroupCreateRequest { Name = "Fallback" }, cancellationToken).ConfigureAwait(false);

		// The ids come from the database, so they reach the options after the host read its settings.
		factory.Services.GetRequiredService<IOptions<OpsRotaPlusStepsOptions>>().Value.FallbackGroupId = fallbackId;
		OpsRotaPlusIntakeOptions intake = factory.Services.GetRequiredService<IOptions<OpsRotaPlusIntakeOptions>>().Value;
		intake.FailureAssignmentGroupId = groupId;
		foreach (AlertSourceOptions source in intake.Sources.Values)
		{
			source.DefaultAssignmentGroup = groupId;
		}

		return new ServiceHost(factory, client, userId, groupId);
	}

	public async Task<HttpStatusCode> SendAsync(HttpRequestMessage delivery)
	{
		using (delivery)
		{
			using HttpResponseMessage answer = await Client.SendAsync(delivery, TestContext.Current.CancellationToken).ConfigureAwait(false);
			return answer.StatusCode;
		}
	}

	public async Task<IReadOnlyList<Alert>> AlertsAsync() =>
		(await Services.GetRequiredService<IOpsRotaPlusAlertQueries>().ListAsync(new AlertQuery(), TestContext.Current.CancellationToken).ConfigureAwait(false)).Alerts;

	public async Task<IReadOnlyList<WorkflowSnapshot>> RunsAsync(string name) =>
		[.. (await Services.GetRequiredService<IWorkflowStore>().QueryAsync(new WorkflowQuery(), TestContext.Current.CancellationToken).ConfigureAwait(false))
			.Instances.Where(instance => instance.Name == name)];

	/// <summary>Waits until a read of the running service answers what the test expects.</summary>
	public static async Task<T> WaitForAsync<T>(Func<Task<T>> read, Func<T, bool> expected)
	{
		DateTime deadline = DateTime.UtcNow.AddSeconds(60);
		while (true)
		{
			T value = await read().ConfigureAwait(false);
			if (expected(value))
			{
				return value;
			}

			Assert.True(DateTime.UtcNow < deadline, "The service did not get there within a minute.");
			await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
	}

	public async ValueTask DisposeAsync()
	{
		Client.Dispose();
		await Factory.DisposeAsync().ConfigureAwait(false);
	}
}
