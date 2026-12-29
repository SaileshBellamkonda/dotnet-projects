// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>The status changes of a connector version, and the limits of a hub.</summary>
public abstract partial class WorkflowStoreConformanceTests
{
	/// <summary>A version moves forward, and the change records who and when without touching the rest.</summary>
	/// <param name="from">The status the version has.</param>
	/// <param name="to">The status it moves to.</param>
	[Theory]
	[InlineData(WorkflowConnectorStatus.Active, WorkflowConnectorStatus.Retired)]
	[InlineData(WorkflowConnectorStatus.Active, WorkflowConnectorStatus.Blocked)]
	[InlineData(WorkflowConnectorStatus.Retired, WorkflowConnectorStatus.Blocked)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SetConnectorStatusAsync_MovesAVersionForward(WorkflowConnectorStatus from, WorkflowConnectorStatus to)
	{
		IWorkflowConnectorPublishingStore publisher = RequireConnectorPublisher();
		await PublishAsync(publisher, Publication("crm", 1, "kept")).ConfigureAwait(false);
		await SetStatusAsync(publisher, "crm", 1, from).ConfigureAwait(false);
		WorkflowConnectorVersion before = Assert.IsType<WorkflowConnectorVersion>(await GetAsync(publisher, "crm", 1).ConfigureAwait(false));

		WorkflowConnectorVersion changed = Assert.IsType<WorkflowConnectorVersion>(
			await SetStatusAsync(publisher, "crm", 1, to, "carl").ConfigureAwait(false));
		WorkflowConnectorVersion after = Assert.IsType<WorkflowConnectorVersion>(await GetAsync(publisher, "crm", 1).ConfigureAwait(false));

		Assert.Equal(to, after.Status);
		Assert.Equal("carl", after.UpdatedBy);
		Assert.True(after.UpdatedAt >= before.UpdatedAt);
		Assert.Equal(before with { Status = to, UpdatedAt = after.UpdatedAt, UpdatedBy = "carl" }, after);
		Assert.Equal(after with { Document = null }, changed);
	}

	/// <summary>A version never moves back.</summary>
	/// <param name="from">The status the version has.</param>
	/// <param name="to">The earlier status it is asked to take.</param>
	[Theory]
	[InlineData(WorkflowConnectorStatus.Retired, WorkflowConnectorStatus.Active)]
	[InlineData(WorkflowConnectorStatus.Blocked, WorkflowConnectorStatus.Active)]
	[InlineData(WorkflowConnectorStatus.Blocked, WorkflowConnectorStatus.Retired)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SetConnectorStatusAsync_Backwards_IsRefused_AndChangesNothing(WorkflowConnectorStatus from, WorkflowConnectorStatus to)
	{
		IWorkflowConnectorPublishingStore publisher = RequireConnectorPublisher();
		await PublishAsync(publisher, Publication("crm", 1)).ConfigureAwait(false);
		await SetStatusAsync(publisher, "crm", 1, from).ConfigureAwait(false);
		WorkflowConnectorVersion before = Assert.IsType<WorkflowConnectorVersion>(await GetAsync(publisher, "crm", 1).ConfigureAwait(false));

		await Assert.ThrowsAsync<WorkflowConnectorStatusConflictException>(
			() => SetStatusAsync(publisher, "crm", 1, to, "carl")).ConfigureAwait(false);

		Assert.Equal(before, await GetAsync(publisher, "crm", 1).ConfigureAwait(false));
	}

	/// <summary>Asking for the status a version has succeeds and records nothing, so that a call can be repeated.</summary>
	/// <param name="status">The status the version has.</param>
	[Theory]
	[InlineData(WorkflowConnectorStatus.Active)]
	[InlineData(WorkflowConnectorStatus.Retired)]
	[InlineData(WorkflowConnectorStatus.Blocked)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SetConnectorStatusAsync_ToTheStatusItHas_ChangesNothing(WorkflowConnectorStatus status)
	{
		IWorkflowConnectorPublishingStore publisher = RequireConnectorPublisher();
		await PublishAsync(publisher, Publication("crm", 1)).ConfigureAwait(false);
		await SetStatusAsync(publisher, "crm", 1, status).ConfigureAwait(false);
		WorkflowConnectorVersion before = Assert.IsType<WorkflowConnectorVersion>(await GetAsync(publisher, "crm", 1).ConfigureAwait(false));

		WorkflowConnectorVersion again = Assert.IsType<WorkflowConnectorVersion>(
			await SetStatusAsync(publisher, "crm", 1, status, "carl").ConfigureAwait(false));

		Assert.Equal(before with { Document = null }, again);
		Assert.Equal(before, await GetAsync(publisher, "crm", 1).ConfigureAwait(false));
	}

	/// <summary>There is nothing to change for a version the hub does not have, and no status outside the defined ones.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SetConnectorStatusAsync_OfAnUnknownVersionOrStatus_ChangesNothing()
	{
		IWorkflowConnectorPublishingStore publisher = RequireConnectorPublisher();
		await PublishAsync(publisher, Publication("crm", 1)).ConfigureAwait(false);

		Assert.Null(await SetStatusAsync(publisher, "crm", 2, WorkflowConnectorStatus.Blocked).ConfigureAwait(false));
		Assert.Null(await SetStatusAsync(publisher, "erp", 1, WorkflowConnectorStatus.Blocked).ConfigureAwait(false));
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
			() => SetStatusAsync(publisher, "crm", 1, (WorkflowConnectorStatus)3)).ConfigureAwait(false);

		WorkflowConnectorVersion kept = Assert.Single(await ListAsync(publisher).ConfigureAwait(false));
		Assert.Equal(WorkflowConnectorStatus.Active, kept.Status);
	}

	/// <summary>
	/// The active versions of a hub stay within the steps and schema bytes a publication allows, and a retired or blocked
	/// version no longer counts.
	/// </summary>
	/// <param name="leaving">The status by which a version leaves the active ones.</param>
	[Theory]
	[InlineData(WorkflowConnectorStatus.Retired)]
	[InlineData(WorkflowConnectorStatus.Blocked)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PublishConnectorAsync_CountsTheStepsAndSchemaBytesOfActiveVersions(WorkflowConnectorStatus leaving)
	{
		IWorkflowConnectorPublishingStore publisher = RequireConnectorPublisher();
		static WorkflowConnectorPublication Bounded(string name, int steps, int bytes)
			=> Publication(name, 1) with { StepCount = steps, SchemaBytes = bytes, MaxActiveSteps = 10, MaxActiveSchemaBytes = 100 };

		await PublishAsync(publisher, Bounded("first", 6, 30)).ConfigureAwait(false);
		await PublishAsync(publisher, Bounded("second", 3, 60)).ConfigureAwait(false);

		await Assert.ThrowsAsync<WorkflowConnectorLimitExceededException>(
			() => PublishAsync(publisher, Bounded("third", 2, 0))).ConfigureAwait(false);
		await Assert.ThrowsAsync<WorkflowConnectorLimitExceededException>(
			() => PublishAsync(publisher, Bounded("third", 0, 11))).ConfigureAwait(false);
		Assert.Null(await GetAsync(publisher, "third", 1).ConfigureAwait(false));

		// Exactly the maxima is within them.
		await PublishAsync(publisher, Bounded("third", 1, 10)).ConfigureAwait(false);

		await SetStatusAsync(publisher, "first", 1, leaving).ConfigureAwait(false);

		await PublishAsync(publisher, Bounded("fourth", 6, 30)).ConfigureAwait(false);
		await Assert.ThrowsAsync<WorkflowConnectorLimitExceededException>(
			() => PublishAsync(publisher, Bounded("fifth", 1, 0))).ConfigureAwait(false);
	}

	/// <summary>Of publishers whose versions together pass a maximum, only as many succeed as it has room for.</summary>
	/// <param name="steps">The steps of each version.</param>
	/// <param name="bytes">The schema bytes of each version.</param>
	[Theory]
	[InlineData(3, 0)]
	[InlineData(0, 3)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PublishConnectorAsync_AtOnce_DoesNotPassAMaximumTogether(int steps, int bytes)
	{
		IWorkflowConnectorPublishingStore publisher = RequireConnectorPublisher();

		bool[] published = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(async () =>
		{
			try
			{
				await PublishAsync(
					publisher,
					Publication($"connector{i}", 1) with { StepCount = steps, SchemaBytes = bytes, MaxActiveSteps = 5, MaxActiveSchemaBytes = 5 }).ConfigureAwait(false);
				return true;
			}
			catch (WorkflowConnectorLimitExceededException)
			{
				return false;
			}
		}, TestContext.Current.CancellationToken))).ConfigureAwait(false);

		Assert.Single(published, result => result);
		Assert.Single(await ListAsync(publisher).ConfigureAwait(false));
	}

	/// <summary>A hub holds a fixed number of versions, of any status.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PublishConnectorAsync_BeyondTheMostVersionsOfAHub_IsRefused()
	{
		IWorkflowConnectorPublishingStore publisher = RequireConnectorPublisher();
		for (int version = 1; version <= WorkflowConnectorLimits.MAX_VERSIONS_PER_HUB; version++)
		{
			await PublishAsync(publisher, Publication("crm", version)).ConfigureAwait(false);
		}

		// A retired or blocked version is still stored.
		await SetStatusAsync(publisher, "crm", 1, WorkflowConnectorStatus.Retired).ConfigureAwait(false);
		await SetStatusAsync(publisher, "crm", 2, WorkflowConnectorStatus.Blocked).ConfigureAwait(false);

		await Assert.ThrowsAsync<WorkflowConnectorLimitExceededException>(
			() => PublishAsync(publisher, Publication("erp", 1))).ConfigureAwait(false);
		await Assert.ThrowsAsync<WorkflowConnectorAlreadyExistsException>(
			() => PublishAsync(publisher, Publication("crm", 1))).ConfigureAwait(false);
		Assert.Equal(WorkflowConnectorLimits.MAX_VERSIONS_PER_HUB, (await ListAsync(publisher).ConfigureAwait(false)).Count);
	}
}
