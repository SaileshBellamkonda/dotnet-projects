// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;

using Npgsql;

namespace GoldBull.Workflow.Api.Integration;

/// <summary>
/// Proves the workflow name restriction end to end: a real PostgreSQL store, a real worker running workflows and entities of
/// two families, the real API host, and callers that are restricted the way a deployment restricts them, by an API key an
/// administrator created through the admin plane with a list of names.
/// </summary>
/// <remarks>
/// The two families are <c>Orders</c> and <c>Payroll</c>, and the restricted key is limited to <c>Orders*</c>. The scenario holds an
/// instance of each family that waits for an approval, an <c>Orders</c> parent whose child is a <c>Payroll</c> workflow, and an
/// entity of each family. A restricted caller must see exactly what an unrestricted caller sees of the <c>Orders</c> family and
/// answers about the other family exactly as for an id that does not exist. The check-then-act gaps the design accepts are not
/// exercised here.
/// </remarks>
/// <param name="fixture">The shared real PostgreSQL container, injected by xUnit.</param>
[Collection(nameof(RoundTripPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowNameRestrictionRoundTripTests(PostgreSqlContainerFixture fixture)
{
	private const string ISSUER = "https://issuer.test";
	private const string AUDIENCE = "workflow-api-tests";
	private const string PEPPER = "MDEyMzQ1Njc4OWFiY2RlZjAxMjM0NTY3ODlhYmNkZWY=";
	private const string ORDERS_APPROVE = "orders-approve-1";
	private const string PAYROLL_APPROVE = "payroll-approve-1";
	private const string ORDERS_PARENT = "orders-parent-1";
	private const string MISSING = "no-such-instance-1";

	private static readonly TimeSpan _pollTimeout = TimeSpan.FromSeconds(45);

	private static readonly string _workScopes = string.Join(' ', WorkflowApiPolicies.All.Where(static policy => policy is not (WorkflowApiPolicies.STORE or WorkflowApiPolicies.ADMIN)));

	/// <summary>Who sends a request: an administrator's bearer token, or an API key.</summary>
	private sealed record Caller(string? Bearer, string? Key);

	/// <summary>A running scenario: the hosts, the seeded data and a way to send requests.</summary>
	private sealed class Scenario : IDisposable
	{
		private readonly HttpClient _http;

		public Scenario(IHost worker, WorkflowApiFactory factory, WebApplicationFactory<Program> host, FakeWorkflowNameAuthorizer authorizer, string taskHub, string adminToken)
		{
			Worker = worker;
			Factory = factory;
			Host = host;
			Authorizer = authorizer;
			TaskHub = taskHub;
			Admin = new Caller(adminToken, null);
			_http = host.CreateClient();
		}

		public IHost Worker { get; }

		public WorkflowApiFactory Factory { get; }

		public WebApplicationFactory<Program> Host { get; }

		public FakeWorkflowNameAuthorizer Authorizer { get; }

		public string TaskHub { get; }

		public Caller Admin { get; }

		public async Task<(HttpStatusCode Status, string Body, HttpResponseHeaders Headers)> SendAsync(Caller caller, HttpMethod method, string route, string? json = null)
		{
			using HttpRequestMessage request = new(method, new Uri($"/v1/api/{TaskHub}/{route}", UriKind.Relative));
			if (caller.Bearer is not null)
			{
				request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", caller.Bearer);
			}

			if (caller.Key is not null)
			{
				request.Headers.Add("X-API-Key", caller.Key);
			}

			if (json is not null)
			{
				request.Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
			}

			using HttpResponseMessage response = await _http.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(false);
			return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(false), response.Headers);
		}

		public async Task<JsonElement> GetJsonAsync(Caller caller, string route)
		{
			(HttpStatusCode status, string body, _) = await SendAsync(caller, HttpMethod.Get, route).ConfigureAwait(false);
			Assert.True(status == HttpStatusCode.OK, $"GET {route} answered {(int)status}: {body}");
			return JsonDocument.Parse(body).RootElement.Clone();
		}

		public async Task<Caller> CreateKeyAsync(string name, string scopes, string? namesJson)
		{
			string json = $$"""{"name":"{{name}}","scopes":"{{scopes}}"{{(namesJson is null ? string.Empty : $",\"workflowNames\":{namesJson}")}} }""";
			(HttpStatusCode status, string body, _) = await SendAsync(Admin, HttpMethod.Post, "admin/keys", json).ConfigureAwait(false);
			Assert.True(status == HttpStatusCode.OK, $"Creating key '{name}' answered {(int)status}: {body}");
			return new Caller(null, JsonDocument.Parse(body).RootElement.GetProperty("rawKey").GetString());
		}

		public void Dispose()
		{
			_http.Dispose();
			Host.Dispose();
			Factory.Dispose();
			Worker.Dispose();
		}
	}

	private async Task<Scenario> StartScenarioAsync()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string taskHub = $"names-{Guid.NewGuid():N}";

		HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
		builder.Services.AddSingleton(fixture.DataSource);
		builder.Services.AddPostgreSqlWorkflowStore(options => options.HubName = taskHub);
		builder.Services.AddWorkflowClient();
		builder.Services.AddWorkflowWorker(workerBuilder =>
		{
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(OrdersApproveWorkflow));
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(PayrollApproveWorkflow));
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(OrdersParentWorkflow));
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(PayrollChildWorkflow));
			workerBuilder.AddEntity(_ => new CounterEntity(), "OrdersCounter");
			workerBuilder.AddEntity(_ => new CounterEntity(), "PayrollCounter");
		});
		IHost worker = builder.Build();
		await worker.StartAsync(ct).ConfigureAwait(true);

		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings(taskHub);
		settings[$"WorkflowApi:TaskHubs:{taskHub}:ConnectionString"] = fixture.ConnectionString;
		settings["WorkflowApi:EnableAdmin"] = "true";
		settings["WorkflowApi:EnableStore"] = "true";
		settings["WorkflowApi:EnableApprovals"] = "true";
		WorkflowApiFactory factory = new(settings);
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		FakeWorkflowNameAuthorizer authorizer = new("*");
		WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, ISSUER, AUDIENCE, services =>
		{
			services.AddKeyedSingleton<NpgsqlDataSource>(taskHub, fixture.DataSource);
			services.AddPostgreSqlApiKeyStore(static options => options.Pepper = PEPPER, npgsqlDataSourceServiceKey: taskHub);
			services.AddSingleton<IWorkflowNameAuthorizer>(authorizer);
			services.AddSingleton<IWorkflowApprovalAuthorizer>(new FakeApprovalAuthorizer { Groups = ["operations"] });
		});

		Scenario scenario = new(worker, factory, host, authorizer, taskHub, JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, WorkflowApiPolicies.All));
		try
		{
			await SeedAsync(scenario).ConfigureAwait(true);
			return scenario;
		}
		catch
		{
			await worker.StopAsync(ct).ConfigureAwait(true);
			scenario.Dispose();
			throw;
		}
	}

	private static async Task SeedAsync(Scenario scenario)
	{
		(HttpStatusCode created, string createdBody, _) = await scenario.SendAsync(scenario.Admin, HttpMethod.Post, "admin/create").ConfigureAwait(true);
		Assert.True(created is HttpStatusCode.NoContent or HttpStatusCode.OK or HttpStatusCode.Conflict, $"Creating the hub answered {(int)created}: {createdBody}");

		foreach ((string name, string id) in new[] { ("OrdersApprove", ORDERS_APPROVE), ("PayrollApprove", PAYROLL_APPROVE), ("OrdersParent", ORDERS_PARENT) })
		{
			(HttpStatusCode status, string body, _) = await scenario.SendAsync(
				scenario.Admin,
				HttpMethod.Post,
				"workflows",
				$$"""{"name":"{{name}}","version":"V1","instanceId":"{{id}}","input":{} }""").ConfigureAwait(true);
			Assert.True(status == HttpStatusCode.Created, $"Starting {name} answered {(int)status}: {body}");
		}

		foreach (string entity in new[] { "OrdersCounter", "PayrollCounter" })
		{
			(HttpStatusCode status, string body, _) = await scenario.SendAsync(scenario.Admin, HttpMethod.Post, $"entities/{entity}/signal/k1", """{"operation":"add","input":1}""").ConfigureAwait(true);
			Assert.True(status == HttpStatusCode.Accepted, $"Signalling {entity} answered {(int)status}: {body}");
		}

		await PollAsync("two pending approvals", async () => (await scenario.GetJsonAsync(scenario.Admin, "approvals?status=Pending").ConfigureAwait(true)).GetProperty("approvals").GetArrayLength() == 2).ConfigureAwait(true);
		await PollAsync("the parent completed", async () => (await scenario.GetJsonAsync(scenario.Admin, $"workflows/{ORDERS_PARENT}").ConfigureAwait(true)).GetProperty("status").GetString() == "Completed").ConfigureAwait(true);
		await PollAsync("two entities", async () => (await scenario.GetJsonAsync(scenario.Admin, "entities").ConfigureAwait(true)).GetProperty("entities").GetArrayLength() == 2).ConfigureAwait(true);
	}

	private static async Task PollAsync(string what, Func<Task<bool>> done)
	{
		DateTime deadline = DateTime.UtcNow + _pollTimeout;
		while (!await done().ConfigureAwait(true))
		{
			if (DateTime.UtcNow > deadline)
			{
				throw new TimeoutException($"{what} not met within {_pollTimeout}.");
			}

			await Task.Delay(TimeSpan.FromMilliseconds(250), TestContext.Current.CancellationToken).ConfigureAwait(true);
		}
	}

	private static List<string> Names(JsonElement array, string property = "name")
		=> [.. array.EnumerateArray().Select(item => item.GetProperty(property).GetString()!)];

	private static string WithoutTraceId(string body) => Regex.Replace(body, "\"traceId\":\"[^\"]*\"", "\"traceId\":\"\"", RegexOptions.None, TimeSpan.FromSeconds(5));

	/// <summary>Asserts a read of one id gives a caller the same answer as for an id that does not exist.</summary>
	private static async Task AssertAsMissingAsync(Scenario scenario, Caller caller, string route, string missingRoute)
	{
		(HttpStatusCode status, string body, _) = await scenario.SendAsync(caller, HttpMethod.Get, route).ConfigureAwait(true);
		(HttpStatusCode missingStatus, string missingBody, _) = await scenario.SendAsync(caller, HttpMethod.Get, missingRoute).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, missingStatus);
		Assert.Equal(missingStatus, status);
		Assert.Equal(WithoutTraceId(missingBody), WithoutTraceId(body));
	}

	[Fact]
	public async Task UnrestrictedCaller_SeesBothFamilies_OnEveryFamilyOfReadRoutes()
	{
		using Scenario scenario = await StartScenarioAsync().ConfigureAwait(true);
		try
		{
			Caller admin = scenario.Admin;

			List<string> listed = Names((await scenario.GetJsonAsync(admin, "workflows").ConfigureAwait(true)).GetProperty("instances"));
			Assert.Contains("OrdersApprove", listed);
			Assert.Contains("PayrollApprove", listed);
			Assert.Contains("OrdersParent", listed);

			JsonElement counts = await scenario.GetJsonAsync(admin, "workflows/counts").ConfigureAwait(true);
			Assert.True(counts.GetProperty("total").GetInt64() >= 4);

			Assert.Equal(HttpStatusCode.OK, (await scenario.SendAsync(admin, HttpMethod.Get, $"workflows/{PAYROLL_APPROVE}").ConfigureAwait(true)).Status);
			Assert.Equal(1, (await scenario.GetJsonAsync(admin, $"workflows/{ORDERS_PARENT}/children").ConfigureAwait(true)).GetProperty("instances").GetArrayLength());
			Assert.True((await scenario.GetJsonAsync(admin, "runs?name=PayrollApprove").ConfigureAwait(true)).GetProperty("runs").GetArrayLength() > 0);
			Assert.Equal(2, (await scenario.GetJsonAsync(admin, "approvals").ConfigureAwait(true)).GetProperty("approvals").GetArrayLength());
			Assert.Equal(2, (await scenario.GetJsonAsync(admin, "entities").ConfigureAwait(true)).GetProperty("entities").GetArrayLength());

			List<string> definitions = Names(await scenario.GetJsonAsync(admin, "definitions").ConfigureAwait(true));
			Assert.Contains("PayrollApprove", definitions);
			Assert.Contains("OrdersApprove", definitions);
		}
		finally
		{
			await scenario.Worker.StopAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		}
	}

	[Fact]
	public async Task RestrictedKey_SeesOnlyOrders_AnswersPayrollAsMissing_AndChangesNothing()
	{
		using Scenario scenario = await StartScenarioAsync().ConfigureAwait(true);
		try
		{
			Caller admin = scenario.Admin;
			Caller restricted = await scenario.CreateKeyAsync("orders-only", _workScopes, """["Orders*"]""").ConfigureAwait(true);

			// The key is listed with its patterns.
			JsonElement keys = await scenario.GetJsonAsync(admin, "admin/keys").ConfigureAwait(true);
			JsonElement listedKey = Assert.Single(keys.EnumerateArray(), static key => key.GetProperty("name").GetString() == "orders-only");
			Assert.Equal(["Orders*"], listedKey.GetProperty("workflowNames").EnumerateArray().Select(static item => item.GetString()!));

			// Lists, totals, counts and trend.
			{
				(HttpStatusCode status, string body, HttpResponseHeaders headers) = await scenario.SendAsync(restricted, HttpMethod.Get, "workflows?includeTotal=true").ConfigureAwait(true);
				Assert.Equal(HttpStatusCode.OK, status);
				List<string> names = Names(JsonDocument.Parse(body).RootElement.GetProperty("instances"));
				Assert.NotEmpty(names);
				Assert.All(names, static name => Assert.StartsWith("Orders", name, StringComparison.Ordinal));
				Assert.Equal(names.Count.ToString(CultureInfo.InvariantCulture), Assert.Single(headers.GetValues("X-Total-Count")));
			}

			long restrictedTotal = (await scenario.GetJsonAsync(restricted, "workflows/counts").ConfigureAwait(true)).GetProperty("total").GetInt64();
			long fullTotal = (await scenario.GetJsonAsync(admin, "workflows/counts").ConfigureAwait(true)).GetProperty("total").GetInt64();
			Assert.True(restrictedTotal > 0 && restrictedTotal < fullTotal, $"restricted {restrictedTotal}, full {fullTotal}");

			string trendQuery = $"workflows/counts/trend?from={Uri.EscapeDataString(DateTime.UtcNow.AddHours(-1).ToString("O", CultureInfo.InvariantCulture))}&to={Uri.EscapeDataString(DateTime.UtcNow.AddHours(1).ToString("O", CultureInfo.InvariantCulture))}&bucket=01:00:00";
			long Created(JsonElement trend) => trend.GetProperty("buckets").EnumerateArray().Sum(static bucket => bucket.GetProperty("created").GetInt64());
			long restrictedCreated = Created(await scenario.GetJsonAsync(restricted, trendQuery).ConfigureAwait(true));
			long fullCreated = Created(await scenario.GetJsonAsync(admin, trendQuery).ConfigureAwait(true));
			Assert.True(restrictedCreated > 0 && restrictedCreated < fullCreated, $"restricted {restrictedCreated}, full {fullCreated}");

			// The instance of each family: Orders is read, Payroll answers as an id that does not exist.
			Assert.Equal(HttpStatusCode.OK, (await scenario.SendAsync(restricted, HttpMethod.Get, $"workflows/{ORDERS_APPROVE}").ConfigureAwait(true)).Status);
			JsonElement payroll = await scenario.GetJsonAsync(admin, $"workflows/{PAYROLL_APPROVE}").ConfigureAwait(true);
			string payrollExecution = payroll.GetProperty("executionId").GetString()!;
			JsonElement orders = await scenario.GetJsonAsync(admin, $"workflows/{ORDERS_APPROVE}").ConfigureAwait(true);
			string ordersExecution = orders.GetProperty("executionId").GetString()!;
			foreach (string suffix in new[] { string.Empty, "/executions", "/pending", "/children" })
			{
				await AssertAsMissingAsync(scenario, restricted, $"workflows/{PAYROLL_APPROVE}{suffix}", $"workflows/{MISSING}{suffix}").ConfigureAwait(true);
			}

			await AssertAsMissingAsync(scenario, restricted, $"workflows/{PAYROLL_APPROVE}/executions/{payrollExecution}/history", $"workflows/{MISSING}/executions/{payrollExecution}/history").ConfigureAwait(true);
			await AssertAsMissingAsync(scenario, restricted, $"workflows/{PAYROLL_APPROVE}/executions/{payrollExecution}/logs", $"workflows/{MISSING}/executions/{payrollExecution}/logs").ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.OK, (await scenario.SendAsync(restricted, HttpMethod.Get, $"workflows/{ORDERS_APPROVE}/executions/{ordersExecution}/history").ConfigureAwait(true)).Status);
			Assert.Equal(HttpStatusCode.OK, (await scenario.SendAsync(restricted, HttpMethod.Get, $"workflows/{ORDERS_APPROVE}/pending").ConfigureAwait(true)).Status);

			// Children: the parent is an Orders workflow, its child a Payroll one, so the page is empty for the restricted caller only.
			Assert.Equal(0, (await scenario.GetJsonAsync(restricted, $"workflows/{ORDERS_PARENT}/children").ConfigureAwait(true)).GetProperty("instances").GetArrayLength());
			Assert.Equal(1, (await scenario.GetJsonAsync(admin, $"workflows/{ORDERS_PARENT}/children").ConfigureAwait(true)).GetProperty("instances").GetArrayLength());

			// Recent runs.
			Assert.Equal(0, (await scenario.GetJsonAsync(restricted, "runs?name=PayrollApprove").ConfigureAwait(true)).GetProperty("runs").GetArrayLength());
			Assert.True((await scenario.GetJsonAsync(restricted, "runs?name=OrdersApprove").ConfigureAwait(true)).GetProperty("runs").GetArrayLength() > 0);

			// Approvals.
			JsonElement approvals = (await scenario.GetJsonAsync(restricted, "approvals").ConfigureAwait(true)).GetProperty("approvals");
			JsonElement onlyApproval = Assert.Single(approvals.EnumerateArray());
			Assert.Equal(ORDERS_APPROVE, onlyApproval.GetProperty("instanceId").GetString());
			JsonElement allApprovals = (await scenario.GetJsonAsync(admin, "approvals").ConfigureAwait(true)).GetProperty("approvals");
			string payrollApprovalId = allApprovals.EnumerateArray().Single(static approval => approval.GetProperty("instanceId").GetString() == PAYROLL_APPROVE).GetProperty("approvalId").GetString()!;
			await AssertAsMissingAsync(scenario, restricted, $"approvals/{payrollApprovalId}", $"approvals/{Guid.NewGuid():N}").ConfigureAwait(true);
			// A decision is a signed-in person's, so a key never decides; a bearer caller restricted to the same names gets the plain 404.
			(HttpStatusCode keyDecided, _, _) = await scenario.SendAsync(restricted, HttpMethod.Post, $"approvals/{payrollApprovalId}/decision", """{"decision":"Approve"}""").ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.Unauthorized, keyDecided);
			scenario.Authorizer.Patterns = ["Orders*"];
			(HttpStatusCode decided, _, _) = await scenario.SendAsync(admin, HttpMethod.Post, $"approvals/{payrollApprovalId}/decision", """{"decision":"Approve"}""").ConfigureAwait(true);
			scenario.Authorizer.Patterns = ["*"];
			Assert.Equal(HttpStatusCode.NotFound, decided);

			// Entities.
			JsonElement entities = (await scenario.GetJsonAsync(restricted, "entities").ConfigureAwait(true)).GetProperty("entities");
			Assert.Contains("OrdersCounter", Assert.Single(entities.EnumerateArray()).GetProperty("instanceId").GetString(), StringComparison.Ordinal);
			await AssertAsMissingAsync(scenario, restricted, "entities/PayrollCounter/k1", "entities/NoSuchCounter/k1").ConfigureAwait(true);
			(HttpStatusCode signalled, _, _) = await scenario.SendAsync(restricted, HttpMethod.Post, "entities/PayrollCounter/signal/k1", """{"operation":"add","input":5}""").ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.NotFound, signalled);
			(HttpStatusCode ownSignal, _, _) = await scenario.SendAsync(restricted, HttpMethod.Post, "entities/OrdersCounter/signal/k1", """{"operation":"add","input":1}""").ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.Accepted, ownSignal);

			// The registry: only definitions of the family, and workers with their definitions cut the same way.
			List<string> definitions = Names(await scenario.GetJsonAsync(restricted, "definitions").ConfigureAwait(true));
			Assert.NotEmpty(definitions);
			Assert.All(definitions, static name => Assert.StartsWith("Orders", name, StringComparison.Ordinal));

			// Writes: a Payroll workflow cannot be started; a Payroll instance cannot be controlled or purged.
			(HttpStatusCode started, _, _) = await scenario.SendAsync(restricted, HttpMethod.Post, "workflows", """{"name":"PayrollApprove","version":"V1","instanceId":"payroll-by-restricted","input":{}}""").ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.Forbidden, started);
			Assert.Equal(HttpStatusCode.NotFound, (await scenario.SendAsync(admin, HttpMethod.Get, "workflows/payroll-by-restricted").ConfigureAwait(true)).Status);
			(HttpStatusCode ordersStarted, _, _) = await scenario.SendAsync(restricted, HttpMethod.Post, "workflows", """{"name":"OrdersApprove","version":"V1","instanceId":"orders-by-restricted","input":{}}""").ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.Created, ordersStarted);

			(HttpStatusCode terminated, _, _) = await scenario.SendAsync(restricted, HttpMethod.Post, $"workflows/{PAYROLL_APPROVE}/terminate", """{"reason":"no"}""").ConfigureAwait(true);
			(HttpStatusCode suspended, _, _) = await scenario.SendAsync(restricted, HttpMethod.Post, $"workflows/{PAYROLL_APPROVE}/suspend", """{"reason":"no"}""").ConfigureAwait(true);
			(HttpStatusCode purged, _, _) = await scenario.SendAsync(restricted, HttpMethod.Delete, $"workflows/{PAYROLL_APPROVE}").ConfigureAwait(true);
			(HttpStatusCode bulk, string bulkBody, _) = await scenario.SendAsync(restricted, HttpMethod.Post, "workflows/terminate", $$"""{"instanceIds":["{{PAYROLL_APPROVE}}"],"reason":"no"}""").ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.NotFound, terminated);
			Assert.Equal(HttpStatusCode.NotFound, suspended);
			Assert.Equal(HttpStatusCode.NotFound, purged);
			Assert.Equal(HttpStatusCode.OK, bulk);
			Assert.DoesNotContain("Accepted", bulkBody, StringComparison.OrdinalIgnoreCase);

			// Nothing changed: the Payroll instance and entity are as they were, read through the unrestricted caller.
			JsonElement after = await scenario.GetJsonAsync(admin, $"workflows/{PAYROLL_APPROVE}").ConfigureAwait(true);
			Assert.Equal("Running", after.GetProperty("status").GetString());
			Assert.Equal("Pending", Assert.Single((await scenario.GetJsonAsync(admin, "approvals?status=Pending").ConfigureAwait(true)).GetProperty("approvals").EnumerateArray(), approval => approval.GetProperty("instanceId").GetString() == PAYROLL_APPROVE).GetProperty("status").GetString());
			JsonElement payrollEntity = await scenario.GetJsonAsync(admin, "entities/PayrollCounter/k1").ConfigureAwait(true);
			Assert.Contains("\"value\":1", payrollEntity.GetProperty("state").GetString(), StringComparison.Ordinal);

			// The planes are refused to it.
			(HttpStatusCode store, _, _) = await scenario.SendAsync(restricted, HttpMethod.Get, "store/state/x1").ConfigureAwait(true);
			(HttpStatusCode adminPlane, _, _) = await scenario.SendAsync(restricted, HttpMethod.Get, "admin/keys").ConfigureAwait(true);
			// An API key is never an administrator, and a key holds no store scope, so both are refused before any handler.
			Assert.Equal(HttpStatusCode.Unauthorized, adminPlane);
			Assert.True(store is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized, $"store plane answered {(int)store}");
			// A bearer caller restricted to the same names, with the admin scope, is refused by the name gate itself.
			scenario.Authorizer.Patterns = ["Orders*"];
			(HttpStatusCode gatedAdmin, _, _) = await scenario.SendAsync(admin, HttpMethod.Get, "admin/keys").ConfigureAwait(true);
			(HttpStatusCode gatedCreate, _, _) = await scenario.SendAsync(admin, HttpMethod.Post, "admin/keys", """{"name":"x","scopes":"workflow.workflows.list"}""").ConfigureAwait(true);
			scenario.Authorizer.Patterns = ["*"];
			Assert.Equal(HttpStatusCode.Forbidden, gatedAdmin);
			Assert.Equal(HttpStatusCode.Forbidden, gatedCreate);
		}
		finally
		{
			await scenario.Worker.StopAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		}
	}

	[Fact]
	public async Task KeyCreation_RefusesWhatCouldNeverWork_AndALegacyKeyIsUnrestricted()
	{
		using Scenario scenario = await StartScenarioAsync().ConfigureAwait(true);
		try
		{
			int before = (await scenario.GetJsonAsync(scenario.Admin, "admin/keys").ConfigureAwait(true)).GetArrayLength();

			foreach (string body in new[]
			{
				"""{"name":"bad","scopes":"workflow.store","workflowNames":["Orders*"]}""",
				"""{"name":"bad","scopes":"workflow.workflows.list workflow.admin","workflowNames":["Orders*"]}""",
				"""{"name":"bad","scopes":"workflow.workflows.list","workflowNames":[]}""",
				"""{"name":"bad","scopes":"workflow.workflows.list","workflowNames":["Orders*",""]}""",
			})
			{
				(HttpStatusCode status, _, _) = await scenario.SendAsync(scenario.Admin, HttpMethod.Post, "admin/keys", body).ConfigureAwait(true);
				Assert.Equal(HttpStatusCode.BadRequest, status);
			}

			Assert.Equal(before, (await scenario.GetJsonAsync(scenario.Admin, "admin/keys").ConfigureAwait(true)).GetArrayLength());

			Caller legacy = await scenario.CreateKeyAsync("legacy", _workScopes, namesJson: null).ConfigureAwait(true);
			JsonElement keys = await scenario.GetJsonAsync(scenario.Admin, "admin/keys").ConfigureAwait(true);
			JsonElement listed = Assert.Single(keys.EnumerateArray(), static key => key.GetProperty("name").GetString() == "legacy");
			Assert.Equal(["*"], listed.GetProperty("workflowNames").EnumerateArray().Select(static item => item.GetString()!));

			List<string> names = Names((await scenario.GetJsonAsync(legacy, "workflows").ConfigureAwait(true)).GetProperty("instances"));
			Assert.Contains("PayrollApprove", names);
			Assert.Equal(2, (await scenario.GetJsonAsync(legacy, "approvals").ConfigureAwait(true)).GetProperty("approvals").GetArrayLength());
		}
		finally
		{
			await scenario.Worker.StopAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		}
	}

	[Fact]
	public async Task CallerWithAnEmptyList_SeesNothingAnywhere()
	{
		using Scenario scenario = await StartScenarioAsync().ConfigureAwait(true);
		try
		{
			Caller reader = new(scenario.Admin.Bearer, null);
			scenario.Authorizer.Patterns = [];

			Assert.Equal(0, (await scenario.GetJsonAsync(reader, "workflows").ConfigureAwait(true)).GetProperty("instances").GetArrayLength());
			Assert.Equal(0, (await scenario.GetJsonAsync(reader, "workflows/counts").ConfigureAwait(true)).GetProperty("total").GetInt64());
			Assert.Equal(0, (await scenario.GetJsonAsync(reader, "approvals").ConfigureAwait(true)).GetProperty("approvals").GetArrayLength());
			Assert.Equal(0, (await scenario.GetJsonAsync(reader, "entities").ConfigureAwait(true)).GetProperty("entities").GetArrayLength());
			Assert.Equal(0, (await scenario.GetJsonAsync(reader, "definitions").ConfigureAwait(true)).GetArrayLength());
			Assert.Equal(0, (await scenario.GetJsonAsync(reader, "runs?name=OrdersApprove").ConfigureAwait(true)).GetProperty("runs").GetArrayLength());
			await AssertAsMissingAsync(scenario, reader, $"workflows/{ORDERS_APPROVE}", $"workflows/{MISSING}").ConfigureAwait(true);
			await AssertAsMissingAsync(scenario, reader, "entities/OrdersCounter/k1", "entities/NoSuchCounter/k1").ConfigureAwait(true);

			(HttpStatusCode started, _, _) = await scenario.SendAsync(reader, HttpMethod.Post, "workflows", """{"name":"OrdersApprove","version":"V1","instanceId":"orders-by-empty","input":{}}""").ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.Forbidden, started);

			scenario.Authorizer.Patterns = ["*"];
			Assert.Equal(HttpStatusCode.NotFound, (await scenario.SendAsync(scenario.Admin, HttpMethod.Get, "workflows/orders-by-empty").ConfigureAwait(true)).Status);
			Assert.Equal(2, (await scenario.GetJsonAsync(scenario.Admin, "approvals").ConfigureAwait(true)).GetProperty("approvals").GetArrayLength());
		}
		finally
		{
			await scenario.Worker.StopAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		}
	}
}
