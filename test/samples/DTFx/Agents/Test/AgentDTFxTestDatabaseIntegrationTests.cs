// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Agent.DTFx.Test.Models;
using GoldBull.Agent.DTFx.Test.Orchestrators;

using Npgsql;

namespace GoldBull.Agent.DTFx.Test;

/// <summary>
/// End-to-end coverage for the database scenario of the <c>Agent.DTFx.Test</c> scenario: the sample's <c>TestOrchestration1</c> (version V3) counts rows through the database
/// activities and the Npgsql provider, against a real PostgreSQL server in a Testcontainers-hosted container.
/// </summary>
/// <remarks>
/// <para>
/// The Durable Task server is still the in-process one with in-memory storage; only the database the activities query is real. Every test gets a database of its own on the
/// class's container.
/// </para>
/// <para>
/// These tests carry the trait <c>Category=Docker</c>: they skip, with the reason, when no Docker engine answers, and fail when an engine answers but the container cannot be started.
/// On Rancher Desktop for WSL2 set <c>TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1</c> in the environment first.
/// </para>
/// </remarks>
/// <param name="postgres">The PostgreSQL container fixture, injected by xUnit as a class fixture.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AgentDTFxTestDatabaseIntegrationTests(PostgreSqlFixture postgres) : IClassFixture<PostgreSqlFixture>
{
	/// <summary>
	/// Verifies the sample's <c>TestOrchestration1</c> (version V3) against a live server: the scalar query counts the rows whose job name is in the list the orchestration passes as an
	/// array parameter, and the count reaches the history as the activity's result.
	/// </summary>
	[Fact]
	public async Task TestOrchestration1V3_WithTheListedJobsInTheTable_CountsThemThroughTheDatabaseActivity()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string connectionString = await postgres.CreateDatabaseAsync(cancellationToken);
		await ExecuteAsync(
			connectionString,
			"""
			CREATE TABLE autosys_list (job_name text NOT NULL);
			INSERT INTO autosys_list (job_name) VALUES ('job_name_1'), ('job2'), ('job2'), ('some_other_job');
			""",
			cancellationToken);
		await using DurableTaskTestHost host = await SampleHosts.StartWithDatabaseAsync(connectionString, cancellationToken);

		// Act
		OrchestrationInstance instance = await host.StartOrchestrationAsync(nameof(TestOrchestration1), "V3", new TestOrchInput { Start = DateTime.UtcNow });
		OrchestrationState state = await host.WaitForFinishAsync(instance, cancellationToken);

		// Assert
		if (state.OrchestrationStatus != OrchestrationStatus.Completed)
		{
			Assert.Fail($"The orchestration finished as {state.OrchestrationStatus}, not Completed. Output: {state.Output}{Environment.NewLine}History: {await host.GetHistoryAsync(instance)}");
		}

		string result = Assert.Single(await host.GetActivityResultsAsync(instance));
		ActivityResponse<JToken>? response = DurableTaskTestHost.Decode<ActivityResponse<JToken>>(result);
		Assert.NotNull(response);
		Assert.Equal(ActivityCode.Success, response.Code);
		Assert.NotNull(response.Data);
		Assert.Equal(3L, response.Data.Value<long>());
	}

	/// <summary>
	/// Verifies the sample's <c>TestOrchestration1</c> (version V3) when the table it queries does not exist: the database reports the missing relation, the activity fails with that
	/// reason, and the orchestration lets it propagate and ends as failed.
	/// </summary>
	[Fact]
	public async Task TestOrchestration1V3_WithoutTheTable_FailsWithTheDatabaseReason()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string connectionString = await postgres.CreateDatabaseAsync(cancellationToken);
		await using DurableTaskTestHost host = await SampleHosts.StartWithDatabaseAsync(connectionString, cancellationToken);

		// Act
		OrchestrationInstance instance = await host.StartOrchestrationAsync(nameof(TestOrchestration1), "V3", new TestOrchInput { Start = DateTime.UtcNow });
		OrchestrationState state = await host.WaitForFinishAsync(instance, cancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, state.OrchestrationStatus);
		Assert.Contains("autosys_list", state.Output, StringComparison.Ordinal);
		Assert.Empty(await host.GetActivityResultsAsync(instance));
	}

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The statements are literals of this test class, never input.")]
	private static async Task ExecuteAsync(string connectionString, string commandText, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = new(connectionString);
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			NpgsqlCommand command = new(commandText, connection);
			await using (command.ConfigureAwait(false))
			{
				_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
			}
		}
	}
}
