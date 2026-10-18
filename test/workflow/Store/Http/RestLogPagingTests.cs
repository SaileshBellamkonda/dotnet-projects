// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Reads an execution's log over the REST API of a host whose PostgreSQL store returns fewer entries a page than the
/// caller asks for, which only the two of them together can show.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="HttpStorePostgreSqlCollection"/>.</param>
[Collection(nameof(HttpStorePostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class RestLogPagingTests(PostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Logs_OfAStoreWithASmallerMaximumPage_AreAllReachedByFollowingTheNextSequence()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string taskHub = $"logpaging-{Guid.NewGuid():N}";
		Dictionary<string, string?> settings = new(StringComparer.Ordinal)
		{
			["WorkflowApi:Authentication:DisableAuthorization"] = "true",
			[$"WorkflowApi:TaskHubs:{taskHub}:ConnectionString"] = "Host=unused;Database=unused;Username=unused;Password=unused",
		};
		using WorkflowApiFactory apiFactory = new(settings);
		using WebApplicationFactory<Program> host = apiFactory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
		{
			services.AddKeyedSingleton<NpgsqlDataSource>(taskHub, fixture.DataSource);
			services.Configure<PostgreSqlWorkflowStoreOptions>(taskHub, options => options.MaxPageSize = 2);
		}));
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient client = WorkflowApiClientFactory.Create(http);

		IWorkflowStore store = host.Services.GetRequiredKeyedService<IWorkflowStore>(taskHub);
		await store.CreateIfNotExistsAsync(ct).ConfigureAwait(true);
		await store.CreateWorkflowAsync(
			new CreateWorkflowRequest
			{
				InstanceId = "logged",
				ExecutionId = "first",
				ExecutionCreatedAt = DateTime.UtcNow,
				Name = "Name",
				Version = "1.0",
				StartMessagePayload = "start",
				DedupeStatuses = [],
			},
			ct).ConfigureAwait(true);
		await ((IWorkflowLogStore)store).AppendLogsAsync(
			new WorkflowLogAppendRequest
			{
				InstanceId = "logged",
				ExecutionId = "first",
				MaxEntriesPerExecution = 100,
				MaxEntryBytes = 4096,
				Entries = [.. Enumerable.Range(1, 5).Select(number => new WorkflowLogEntry
				{
					Timestamp = DateTime.UtcNow,
					Level = WorkflowLogLevel.Information,
					Category = "Order",
					Message = $"line {number}",
				})],
			},
			ct).ConfigureAwait(true);

		List<string> messages = [];
		long? afterSequence = null;
		int reads = 0;
		bool more = true;
		while (more && reads < 10)
		{
			ApiResponse<IReadOnlyList<WorkflowLogEntryResponse>> page = await client
				.GetWorkflowLogsAsync(taskHub, "logged", "first", afterSequence, pageSize: 200, cancellationToken: ct)
				.ConfigureAwait(true);
			reads++;
			Assert.True(page.IsSuccessStatusCode, (page.Error as ApiException)?.Content);
			messages.AddRange(page.Content!.Select(static entry => entry.Message));
			more = page.Headers!.TryGetValues("X-Next-Sequence", out IEnumerable<string>? next);
			if (more)
			{
				afterSequence = long.Parse(Assert.Single(next!), CultureInfo.InvariantCulture);
			}
		}

		Assert.Equal(["line 1", "line 2", "line 3", "line 4", "line 5"], messages);

		// Three pages with lines and the empty one that ends the loop.
		Assert.Equal(4, reads);
	}
}
