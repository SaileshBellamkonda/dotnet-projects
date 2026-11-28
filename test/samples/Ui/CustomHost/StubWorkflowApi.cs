// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Ui.CustomHost.Selenium;

/// <summary>
/// Stands in for the workflow API with what every screen needs: one running and one finished instance with a short
/// history, one locked entity and one empty one. It grants everything, and records each call with its credential.
/// </summary>
internal sealed class StubWorkflowApi : IAsyncDisposable
{
	private static readonly DateTimeOffset _created = new(2026, 1, 2, 3, 0, 0, TimeSpan.Zero);

	// The one empty entity that cleanup finds and then deletes.
	private static readonly string[] _emptyEntityInstanceIds = ["@counter@b"];

	private readonly WebApplication _app;
	private readonly ConcurrentQueue<string> _calls;

	private StubWorkflowApi(WebApplication app, ConcurrentQueue<string> calls)
	{
		_app = app;
		_calls = calls;
		BaseAddress = new Uri(app.Urls.First());
	}

	/// <summary>Gets the address of the stub.</summary>
	public Uri BaseAddress { get; }

	/// <summary>Gets every call so far, as <c>METHOD path credential</c>.</summary>
	public IReadOnlyCollection<string> Calls => _calls;

	/// <summary>Starts the stub on a port of its own. Start it before the sample, whose settings are process-wide.</summary>
	/// <returns>The running stub.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned stub owns the application.")]
	public static StubWorkflowApi Start()
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder();
		builder.WebHost.UseUrls("http://127.0.0.1:0");
		builder.Logging.ClearProviders();
		WebApplication app = builder.Build();
		ConcurrentQueue<string> calls = new();

		app.Use((context, next) =>
		{
			calls.Enqueue($"{context.Request.Method} {context.Request.Path} {context.Request.Headers.Authorization}");

			return next(context);
		});

		MapInstances(app);
		MapEntities(app);
		app.Start();

		return new StubWorkflowApi(app, calls);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => _app.DisposeAsync();

	private static void MapInstances(WebApplication app)
	{
		object instance = new
		{
			instanceId = "i-1",
			executionId = "e-1",
			name = "Order",
			status = "Running",
			createdTime = _created,
			lastUpdatedTime = _created,
		};
		object[] history = History();

		app.MapGet("/v1/api/default", static () => Results.Json(new
		{
			taskHub = "default",
			features = WorkflowApiFeatures(),
			authorized = WorkflowApiPolicyNames.All.ToDictionary(static policy => policy, static _ => true, StringComparer.Ordinal),
		}));
		app.MapGet("/v1/api/default/workflows", () => Results.Json(new { instances = new[] { instance } }));
		app.MapGet("/v1/api/default/workflows/counts", static () => Results.Json(new
		{
			countsByStatus = new Dictionary<string, long>(StringComparer.Ordinal) { ["Running"] = 1 },
			total = 1,
		}));
		app.MapPost("/v1/api/default/workflows", static () => Results.Json(new { instanceId = "i-1" }, statusCode: StatusCodes.Status202Accepted));
		app.MapGet("/v1/api/default/workflows/i-1", () => Results.Json(instance));
		app.MapGet("/v1/api/default/workflows/i-1/executions", () => Results.Json(new[] { instance }));
		app.MapGet("/v1/api/default/workflows/i-1/executions/e-1/history", () => Results.Json(history));
		app.MapGet("/v1/api/default/workflows/i-1/executions/e-1/history/{sequenceNumber:int}", (int sequenceNumber) => Results.Json(history[sequenceNumber]));
		app.MapPost("/v1/api/default/workflows/i-1/terminate", static () => Results.Text("accepted", statusCode: StatusCodes.Status202Accepted));
		MapFinishedInstance(app, history);
	}

	// An instance whose run can be asked for again; what that would do sets a timer for an instant.
	private static void MapFinishedInstance(WebApplication app, object[] history)
	{
		object finished = new
		{
			instanceId = "i-2",
			executionId = "e-2",
			name = "Order",
			status = "Completed",
			createdTime = _created,
			lastUpdatedTime = _created,
		};

		app.MapGet("/v1/api/default/workflows/i-2", () => Results.Json(finished));
		app.MapGet("/v1/api/default/workflows/i-2/executions", () => Results.Json(new[] { finished }));
		app.MapGet("/v1/api/default/workflows/i-2/executions/e-2/history", () => Results.Json(history));
		app.MapGet("/v1/api/default/workflows/i-2/executions/e-2/history/{sequenceNumber:int}", (int sequenceNumber) => Results.Json(history[sequenceNumber]));
		app.MapGet("/v1/api/default/workflows/i-2/rerun/preview", static () => Results.Json(new
		{
			tasksToRun = Array.Empty<object>(),
			eventsToDeliver = Array.Empty<string>(),
			locksToRelease = Array.Empty<string>(),
			timersToSet = new[] { new { timerId = 2, isExecutionDeadline = true, fireAt = _created.AddHours(1) } },
		}));
	}

	private static void MapEntities(WebApplication app)
	{
		object entity = new
		{
			instanceId = "@counter@a",
			name = "counter",
			key = "a",
			lastModifiedTime = _created,
			state = "{\"count\":1}",
			lockedBy = "i-1",
		};

		app.MapGet("/v1/api/default/entities", () => Results.Json(new { entities = new[] { entity } }));
		app.MapGet("/v1/api/default/entities/counter/a", () => Results.Json(entity));
		app.MapPost("/v1/api/default/entities/counter/forceReleaseLock/a", static () => Results.Text("accepted", statusCode: StatusCodes.Status202Accepted));
		app.MapPost("/v1/api/default/entities/cleanup", static () => Results.Json(new
		{
			instanceIdsWithOrphanedLocks = Array.Empty<string>(),
			emptyEntityInstanceIds = _emptyEntityInstanceIds,
		}));
		app.MapPost("/v1/api/default/entities/cleanup/apply", static () => Results.Json(new { deletedInstanceIds = _emptyEntityInstanceIds }));
	}

	private static Dictionary<string, bool> WorkflowApiFeatures() => new(StringComparer.Ordinal)
	{
		[WorkflowApiFeatureNames.WORKFLOW_QUERY] = true,
		[WorkflowApiFeatureNames.ENTITY_QUERY] = true,
		[WorkflowApiFeatureNames.ENTITY_CLEANUP_BY_ID] = true,
		[WorkflowApiFeatureNames.WORKFLOW_SUSPEND_RESUME] = true,
		[WorkflowApiFeatureNames.WORKFLOW_RERUN] = true,
	};

	// A finished step and a sub-workflow that is still running, as the history endpoint returns them.
	private static object[] History()
	{
		JsonObject[] records =
		[
			new() { ["eventType"] = "TurnStarted", ["eventId"] = -1 },
			new() { ["eventType"] = "ExecutionStarted", ["eventId"] = -1, ["name"] = "Order", ["input"] = "{\"orderId\":42}" },
			new() { ["eventType"] = "StepScheduled", ["eventId"] = 0, ["name"] = "Reserve", ["input"] = "\"Reserve input\"" },
			new() { ["eventType"] = "TurnStarted", ["eventId"] = -1 },
			new() { ["eventType"] = "StepCompleted", ["eventId"] = -1, ["taskScheduledId"] = 0, ["result"] = "\"reserved\"" },
			new() { ["eventType"] = "SubWorkflowCreated", ["eventId"] = 1, ["name"] = "Ship", ["instanceId"] = "i-1-ship", ["input"] = "{}" },
		];

		return
		[
			.. records.Select(static (record, index) => new
			{
				sequenceNumber = index,
				eventType = record["eventType"]!.GetValue<string>(),
				eventId = record["eventId"]!.GetValue<int>(),
				timestamp = _created.AddSeconds(index),
				raw = record,
			}),
		];
	}
}
