// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Groups every test class that shares <see cref="PostgreSqlContainerFixture"/>'s single container, so xUnit
/// starts exactly one PostgreSQL instance for the whole collection instead of one per test class.
/// </summary>
[CollectionDefinition(nameof(PostgreSqlCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit collection-definition marker type; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix",
	Justification = "xUnit's own convention for a collection-definition marker type is an '*Collection' suffix.")]
public sealed class PostgreSqlCollection : ICollectionFixture<PostgreSqlContainerFixture>;

/// <summary>
/// Runs the entire provider-agnostic conformance kit (<see cref="WorkflowStoreConformanceTests"/>) against the real
/// PostgreSQL provider, at zero additional cost beyond supplying <see cref="PostgreSqlWorkflowStoreFactory"/>.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class PostgreSqlWorkflowStoreConformanceTests(PostgreSqlContainerFixture fixture)
	: WorkflowStoreConformanceTests(new PostgreSqlWorkflowStoreFactory(fixture.DataSource))
{
	/// <inheritdoc/>
	protected override bool SupportsWeightedFairness => false;

	/// <summary>
	/// Ends the server session that holds the change feed's <c>LISTEN</c> connection, which is how a lost connection looks
	/// from the store's side.
	/// </summary>
	/// <param name="cancellationToken">A token to observe while ending it.</param>
	/// <returns><see langword="true"/> once a session was ended; the test fails, and does not skip, when none was found.</returns>
	/// <remarks>
	/// The session is found by the last statement it ran, which on a connection that only listens is its own
	/// <c>LISTEN</c> (a keepalive round trip replaces it only after thirty quiet seconds, far beyond this test).
	/// </remarks>
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
		Justification = "The executed text is a fixed statement; the channel name is a bind parameter derived from an MD5 hash.")]
	protected override async Task<bool> TryDropChangeListenerAsync(CancellationToken cancellationToken)
	{
		string channel = ChangeNotifications.ComputeChannelName(((PostgreSqlWorkflowStore)Store).HubName);

		NpgsqlCommand terminate = fixture.DataSource.CreateCommand("SELECT COUNT(PG_TERMINATE_BACKEND(PID)) FROM PG_STAT_ACTIVITY WHERE PID <> PG_BACKEND_PID() AND QUERY LIKE @P_QUERY");
		await using (terminate.ConfigureAwait(false))
		{
			terminate.Parameters.AddWithValue("P_QUERY", $"LISTEN \"{channel}\"%");
			long terminated = Convert.ToInt64(await terminate.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false), System.Globalization.CultureInfo.InvariantCulture);

			// The watch is live, so a session holds this channel. Finding none means this lookup no longer matches how the
			// listener opens it, which must fail the test rather than let it skip: a skipped drop proves nothing.
			Assert.True(terminated > 0, "No server session was running LISTEN on the change channel although the watch was live.");
			return true;
		}
	}
}
