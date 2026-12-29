// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>Tests <see cref="InMemoryWorkflowChatMessageStore"/> against the contract of <see cref="IWorkflowChatMessageStore"/>.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryWorkflowChatMessageStoreTests
{
	/// <summary>Verifies that of many callers that reserve one approval at the same time exactly one wins.</summary>
	[Fact]
	public async Task TryReserveAsync_ConcurrentCallers_GivesOneWinner()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		InMemoryWorkflowChatMessageStore store = new();

		for (int round = 0; round < 50; round++)
		{
			string approvalId = $"approval-{round}";
			using Barrier barrier = new(8);
			Task<bool>[] callers = [.. Enumerable.Range(0, 8).Select(_ => Task.Factory.StartNew(
				() =>
				{
					barrier.SignalAndWait(ct);
					return store.TryReserveAsync("slack", approvalId, ct);
				},
				ct,
				TaskCreationOptions.LongRunning,
				TaskScheduler.Default).Unwrap())];

			bool[] results = await Task.WhenAll(callers);

			Assert.Single(results, static won => won);
		}
	}

	/// <summary>Verifies that each provider has its own entry for one approval id.</summary>
	[Fact]
	public async Task TryReserveAsync_OtherProvider_HasItsOwnEntry()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		InMemoryWorkflowChatMessageStore store = new();

		Assert.True(await store.TryReserveAsync("slack", "a1", ct));
		Assert.True(await store.TryReserveAsync("teams", "a1", ct));
		Assert.True(await store.SetAsync("slack", "a1", "slack-message", ct));

		Assert.Equal("slack-message", await store.ReadAsync("slack", "a1", ct));
		Assert.Null(await store.ReadAsync("teams", "a1", ct));
	}

	/// <summary>Verifies the life of an entry: reserved without a reference, then set, then removed and free again.</summary>
	[Fact]
	public async Task Entry_ReservedSetAndRemoved_ReadsWhatWasSet()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		InMemoryWorkflowChatMessageStore store = new();

		Assert.True(await store.TryReserveAsync("slack", "a1", ct));
		Assert.Null(await store.ReadAsync("slack", "a1", ct));

		Assert.True(await store.SetAsync("slack", "a1", "first", ct));
		Assert.True(await store.SetAsync("slack", "a1", "second", ct));
		Assert.Equal("second", await store.ReadAsync("slack", "a1", ct));
		Assert.False(await store.TryReserveAsync("slack", "a1", ct));

		await store.RemoveAsync("slack", "a1", ct);
		await store.RemoveAsync("slack", "a1", ct);

		Assert.Null(await store.ReadAsync("slack", "a1", ct));
		Assert.True(await store.TryReserveAsync("slack", "a1", ct));
		Assert.Null(await store.ReadAsync("slack", "a1", ct));
	}

	/// <summary>Verifies that a reference for an approval without a reservation is not kept, so nothing stays behind a close.</summary>
	[Fact]
	public async Task SetAsync_WithoutReservation_StoresNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		InMemoryWorkflowChatMessageStore store = new();

		Assert.False(await store.SetAsync("slack", "a1", "message", ct));

		Assert.Null(await store.ReadAsync("slack", "a1", ct));
		Assert.True(await store.TryReserveAsync("slack", "a1", ct));
	}

	/// <summary>Verifies that a full store drops its oldest entry and keeps the others.</summary>
	[Fact]
	public async Task TryReserveAsync_PastTheCapacity_DropsTheOldestEntry()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		InMemoryWorkflowChatMessageStore store = new(capacity: 2);
		foreach (string id in (string[])["a1", "a2", "a3"])
		{
			Assert.True(await store.TryReserveAsync("slack", id, ct));
			Assert.True(await store.SetAsync("slack", id, $"message-{id}", ct));
		}

		Assert.Null(await store.ReadAsync("slack", "a1", ct));
		Assert.Equal("message-a2", await store.ReadAsync("slack", "a2", ct));
		Assert.Equal("message-a3", await store.ReadAsync("slack", "a3", ct));
		Assert.False(await store.SetAsync("slack", "a1", "late", ct));
	}

	/// <summary>Verifies that a removed entry makes room, so no other entry is dropped for it.</summary>
	[Fact]
	public async Task RemoveAsync_FullStore_MakesRoom()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		InMemoryWorkflowChatMessageStore store = new(capacity: 2);
		Assert.True(await store.TryReserveAsync("slack", "a1", ct));
		Assert.True(await store.TryReserveAsync("slack", "a2", ct));

		await store.RemoveAsync("slack", "a2", ct);
		Assert.True(await store.TryReserveAsync("slack", "a3", ct));

		Assert.False(await store.TryReserveAsync("slack", "a1", ct));
		Assert.False(await store.TryReserveAsync("slack", "a3", ct));
	}

	/// <summary>Verifies that a store that could hold nothing is refused.</summary>
	/// <param name="capacity">The capacity.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void Constructor_CapacityBelowOne_Throws(int capacity)
		=> Assert.Throws<ArgumentOutOfRangeException>(() => new InMemoryWorkflowChatMessageStore(capacity));

	/// <summary>Verifies that every member refuses a missing provider, approval id and reference.</summary>
	/// <param name="missing">The missing text.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public async Task Members_MissingArgument_Throw(string? missing)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		InMemoryWorkflowChatMessageStore store = new();

		await Assert.ThrowsAnyAsync<ArgumentException>(() => store.TryReserveAsync(missing!, "a1", ct));
		await Assert.ThrowsAnyAsync<ArgumentException>(() => store.TryReserveAsync("slack", missing!, ct));
		await Assert.ThrowsAnyAsync<ArgumentException>(() => store.SetAsync(missing!, "a1", "message", ct));
		await Assert.ThrowsAnyAsync<ArgumentException>(() => store.SetAsync("slack", missing!, "message", ct));
		await Assert.ThrowsAnyAsync<ArgumentException>(() => store.SetAsync("slack", "a1", missing!, ct));
		await Assert.ThrowsAnyAsync<ArgumentException>(() => store.ReadAsync(missing!, "a1", ct));
		await Assert.ThrowsAnyAsync<ArgumentException>(() => store.ReadAsync("slack", missing!, ct));
		await Assert.ThrowsAnyAsync<ArgumentException>(() => store.RemoveAsync(missing!, "a1", ct));
		await Assert.ThrowsAnyAsync<ArgumentException>(() => store.RemoveAsync("slack", missing!, ct));
	}

	/// <summary>Verifies that a canceled call changes nothing.</summary>
	[Fact]
	public async Task TryReserveAsync_Canceled_ReservesNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		InMemoryWorkflowChatMessageStore store = new();
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.TryReserveAsync("slack", "a1", canceled.Token));

		Assert.True(await store.TryReserveAsync("slack", "a1", ct));
	}
}
