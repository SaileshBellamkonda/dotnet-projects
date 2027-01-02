// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Security;

using Refit;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Holds the hand-written Refit clients to the API's published contract.
/// </summary>
/// <remarks>
/// <strong>This is what makes hand-writing the client defensible.</strong> The repository mandates Refit
/// attributes on every HTTP interface and no OpenAPI generator emits them, so the client cannot be generated — but
/// an un-generated client can drift from the server silently in either direction: a route the client declares but
/// the server no longer publishes fails at runtime as a 404; a route the server publishes but the client never
/// grew a method for ships silently unreachable from this client. Both directions are checked against the same
/// golden the server's own snapshot test guards.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class ClientContractParityTests
{
	[Theory]
	[InlineData(typeof(IWorkflowApiClient))]
	[InlineData(typeof(IWorkflowAdminApiClient))]
	[InlineData(typeof(IWorkflowApprovalApiClient))]
	[InlineData(typeof(IWorkflowScheduleApiClient))]
	[InlineData(typeof(IWorkflowLimitApiClient))]
	[InlineData(typeof(IWorkflowConnectorApiClient))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EveryClientOperation_ExistsInThePublishedContract(Type client)
	{
		ArgumentNullException.ThrowIfNull(client);

		HashSet<string> published = await PublishedOperationsAsync().ConfigureAwait(true);

		List<string> unknown = [.. ClientOperations(client)
			.Where(operation => !published.Contains(operation.Route))
			.Select(operation => $"{operation.Method} -> {operation.Route}")];

		Assert.True(
			unknown.Count == 0,
			$"Client declares routes the API does not publish:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", unknown)}"
			+ $"{Environment.NewLine}Published:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", published.Order(StringComparer.Ordinal))}");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EveryPublishedOperation_HasAClientMethod()
	{
		HashSet<string> clientRoutes = new(ClientOperations(typeof(IWorkflowApiClient)).Select(operation => operation.Route), StringComparer.Ordinal);

		List<string> missing = [.. (await PublishedOperationsAsync().ConfigureAwait(true))
			.Where(IsControlPlaneRoute)
			.Where(route => !clientRoutes.Contains(route))
			.Order(StringComparer.Ordinal)];

		Assert.True(
			missing.Count == 0,
			$"IWorkflowApiClient is missing a method for a published route:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", missing)}");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EveryPublishedAdminOperation_HasAnAdminClientMethod()
	{
		HashSet<string> clientRoutes = new(ClientOperations(typeof(IWorkflowAdminApiClient)).Select(operation => operation.Route), StringComparer.Ordinal);

		List<string> published = [.. (await PublishedOperationsAsync().ConfigureAwait(true)).Where(IsAdminPlaneRoute).Order(StringComparer.Ordinal)];
		List<string> missing = [.. published.Where(route => !clientRoutes.Contains(route))];

		// The golden has to name admin routes at all, or the check below would pass on nothing.
		Assert.NotEmpty(published);
		Assert.True(
			missing.Count == 0,
			$"IWorkflowAdminApiClient is missing a method for a published route:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", missing)}");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EveryPublishedApprovalOperation_HasAnApprovalClientMethod()
	{
		HashSet<string> clientRoutes = new(ClientOperations(typeof(IWorkflowApprovalApiClient)).Select(operation => operation.Route), StringComparer.Ordinal);

		List<string> published = [.. (await PublishedOperationsAsync().ConfigureAwait(true)).Where(IsApprovalRoute).Order(StringComparer.Ordinal)];
		List<string> missing = [.. published.Where(route => !clientRoutes.Contains(route))];

		// The routes are opt-in, so the golden has to name them at all, or the check below would pass on nothing.
		Assert.Equal(3, published.Count);
		Assert.True(
			missing.Count == 0,
			$"IWorkflowApprovalApiClient is missing a method for a published route:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", missing)}");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EveryPublishedScheduleOperation_HasAScheduleClientMethod()
	{
		HashSet<string> clientRoutes = new(ClientOperations(typeof(IWorkflowScheduleApiClient)).Select(operation => operation.Route), StringComparer.Ordinal);

		List<string> published = [.. (await PublishedOperationsAsync().ConfigureAwait(true)).Where(IsScheduleRoute).Order(StringComparer.Ordinal)];
		List<string> missing = [.. published.Where(route => !clientRoutes.Contains(route))];

		// The routes are opt-in, so the golden has to name them at all, or the check below would pass on nothing.
		Assert.Equal(11, published.Count);
		Assert.True(
			missing.Count == 0,
			$"IWorkflowScheduleApiClient is missing a method for a published route:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", missing)}");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EveryPublishedLimitOperation_HasALimitClientMethod()
	{
		HashSet<string> clientRoutes = new(ClientOperations(typeof(IWorkflowLimitApiClient)).Select(operation => operation.Route), StringComparer.Ordinal);

		List<string> published = [.. (await PublishedOperationsAsync().ConfigureAwait(true)).Where(IsLimitRoute).Order(StringComparer.Ordinal)];
		List<string> missing = [.. published.Where(route => !clientRoutes.Contains(route))];

		// The routes are opt-in, so the golden has to name them at all, or the check below would pass on nothing.
		Assert.Equal(9, published.Count);
		Assert.True(
			missing.Count == 0,
			$"IWorkflowLimitApiClient is missing a method for a published route:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", missing)}");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EveryPublishedConnectorOperation_HasAConnectorClientMethod()
	{
		HashSet<string> clientRoutes = new(ClientOperations(typeof(IWorkflowConnectorApiClient)).Select(operation => operation.Route), StringComparer.Ordinal);

		List<string> published = [.. (await PublishedOperationsAsync().ConfigureAwait(true)).Where(IsConnectorRoute).Order(StringComparer.Ordinal)];
		List<string> missing = [.. published.Where(route => !clientRoutes.Contains(route))];

		// The routes are opt-in, so the golden has to name them at all, or the check below would pass on nothing.
		Assert.Equal(8, published.Count);
		Assert.True(
			missing.Count == 0,
			$"IWorkflowConnectorApiClient is missing a method for a published route:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", missing)}");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ClientOperations_AreFound_SoTheParityCheckIsNotVacuous()
	{
		// The guard the parity test needs: a reflection query that matched nothing would pass it forever.
		int control = ClientOperations(typeof(IWorkflowApiClient)).Count;
		int admin = ClientOperations(typeof(IWorkflowAdminApiClient)).Count;

		Assert.True(control >= 12, $"Expected the client to declare most of the API surface, found {control}.");
		Assert.True(admin >= 6, $"Expected the admin client to declare the admin plane, found {admin}.");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowApiPolicyNames_MatchesThePublishedPolicySet()
	{
		// WorkflowApiPolicies is internal to the server project, so the client keeps its own copy of the same
		// names for EntrypointResponse.Authorized's keys - see WorkflowApiPolicyNames' remarks. This is what keeps
		// that copy from silently drifting: a policy renamed, added, or removed server-side without a matching
		// client edit fails here instead of surfacing as every client mis-keying its authorization lookups.
		Assert.Equal(
			WorkflowApiPolicies.All.Order(StringComparer.Ordinal),
			WorkflowApiPolicyNames.All.Order(StringComparer.Ordinal));
	}

	/// <summary>Reads the verb-and-route pairs the API's contract golden records.</summary>
	private static async Task<HashSet<string>> PublishedOperationsAsync()
	{
		string golden = Path.Combine(AppContext.BaseDirectory, "Goldens/OpenApiContract.txt");
		Assert.True(File.Exists(golden), $"Contract golden missing at '{golden}'.");

		HashSet<string> routes = new(StringComparer.Ordinal);
		foreach (string line in await File.ReadAllLinesAsync(golden, TestContext.Current.CancellationToken).ConfigureAwait(true))
		{
			Match match = Regex.Match(line, @"^(?<verb>[A-Z]+)\s+(?<route>\S+)\s+->", RegexOptions.None, TimeSpan.FromSeconds(5));
			if (match.Success)
			{
				routes.Add($"{match.Groups["verb"].Value} {match.Groups["route"].Value}");
			}
		}

		return routes;
	}

	/// <summary>
	/// Whether a published route falls within <see cref="IWorkflowApiClient"/>'s documented remit — the control
	/// plane — rather than the store plane's internal <c>IWorkflowStoreApiClient</c>, the admin plane, which
	/// <see cref="IWorkflowAdminApiClient"/> covers, the approval routes, which
	/// <see cref="IWorkflowApprovalApiClient"/> covers, the schedule routes, which
	/// <see cref="IWorkflowScheduleApiClient"/> covers, the limit and fairness routes, which
	/// <see cref="IWorkflowLimitApiClient"/> covers, or the webhook route, which no client calls.
	/// </summary>
	private static bool IsControlPlaneRoute(string route)
		=> !route.Contains("/store/", StringComparison.Ordinal) && !IsAdminPlaneRoute(route) && !IsApprovalRoute(route) && !IsScheduleRoute(route) && !IsLimitRoute(route) && !IsConnectorRoute(route) && !IsWebhookRoute(route);

	/// <summary>Whether a published route receives webhooks or chat callbacks, which outside senders call and no client of this API does.</summary>
	private static bool IsWebhookRoute(string route)
		=> route.Contains("/{taskHub}/webhooks", StringComparison.Ordinal) || route.Contains("/api/chat/", StringComparison.Ordinal);

	/// <summary>Whether a published route belongs to the admin plane.</summary>
	private static bool IsAdminPlaneRoute(string route)
		=> route.Contains("/{taskHub}/admin", StringComparison.Ordinal);

	/// <summary>Whether a published route is one of the opt-in approval routes.</summary>
	private static bool IsApprovalRoute(string route)
		=> route.Contains("/{taskHub}/approvals", StringComparison.Ordinal);

	/// <summary>Whether a published route is one of the opt-in schedule routes.</summary>
	private static bool IsScheduleRoute(string route)
		=> route.Contains("/{taskHub}/schedules", StringComparison.Ordinal);

	/// <summary>Whether a published route is one of the opt-in limit and fairness routes.</summary>
	private static bool IsLimitRoute(string route)
		=> route.Contains("/{taskHub}/limits", StringComparison.Ordinal) || route.Contains("/{taskHub}/fairness", StringComparison.Ordinal);

	/// <summary>Whether a published route is one of the opt-in connector routes. The store plane's are under <c>/store/</c>.</summary>
	private static bool IsConnectorRoute(string route)
		=> route.Contains("/{taskHub}/connectors", StringComparison.Ordinal);

	/// <summary>Reads the verb-and-route pairs a Refit interface declares.</summary>
	private static List<(string Method, string Route)> ClientOperations(Type client)
	{
		List<(string, string)> operations = [];
		foreach (MethodInfo method in client.GetMethods())
		{
			foreach (HttpMethodAttribute attribute in method.GetCustomAttributes<HttpMethodAttribute>())
			{
				// The golden records the catch-all key as an ordinary parameter, because that is how it reaches the
				// OpenAPI document; the client spells it the same way, so no normalization is needed beyond the verb.
				// A query written into the path selects what a route answers, so it is no part of the route.
				operations.Add(($"{method.Name}", $"{attribute.Method.Method} {attribute.Path.Split('?')[0]}"));
			}
		}

		return operations;
	}
}
