// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0004 // the tests run the experimental event source of streams

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Tests of <see cref="ScriptedEventSource{TEvent}"/>: the events a test scripts, their end, their faults and what the source says about its reader.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScriptedEventSourceTests
{
	private static async Task<List<int>> ReadAsync(ScriptedEventSource<int> source, CancellationToken cancellationToken)
	{
		List<int> read = [];
		await foreach (int item in source.ReadAsync(cancellationToken))
		{
			read.Add(item);
		}

		return read;
	}

	[Fact]
	public async Task ReadAsync_ShouldGiveTheEventsInOrderAndEnd_WhenTheSourceCompletes()
	{
		ScriptedEventSource<int> source = new();
		source.Emit(1, 2);
		source.Emit(3);
		source.Complete();

		List<int> read = await ReadAsync(source, TestContext.Current.CancellationToken);

		Assert.Equal([1, 2, 3], read);
		Assert.True(source.Stopped.IsCompletedSuccessfully);
	}

	[Fact]
	public async Task ReadAsync_ShouldThrowTheFault_AfterTheEventsBeforeIt()
	{
		ScriptedEventSource<int> source = new();
		DeviceReadException fault = new("failure-fake");
		source.Emit(1, 2);
		source.Fail(fault);
		List<int> read = [];

		DeviceReadException thrown = await Assert.ThrowsAsync<DeviceReadException>(async () =>
		{
			await foreach (int item in source.ReadAsync(TestContext.Current.CancellationToken))
			{
				read.Add(item);
			}
		});

		Assert.Same(fault, thrown);
		Assert.Equal([1, 2], read);
		Assert.True(source.Stopped.IsCompletedSuccessfully);
	}

	[Fact]
	public async Task ReadAsync_ShouldWaitUntilItIsCanceled_WhenTheSourceNeverEnds()
	{
		ScriptedEventSource<int> source = new();
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		Task<List<int>> reading = ReadAsync(source, cancel.Token);
		Assert.False(reading.IsCompleted);
		Assert.False(source.Stopped.IsCompleted);

		await cancel.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading);
		await source.Stopped.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
	}

	[Fact]
	public async Task ReadAsync_ShouldHoldABurst_ThatNothingHasReadYet()
	{
		ScriptedEventSource<int> source = new();
		source.Emit([.. Enumerable.Range(0, 1000)]);
		source.Complete();

		List<int> read = await ReadAsync(source, TestContext.Current.CancellationToken);

		Assert.Equal(1000, read.Count);
	}

	[Fact]
	public async Task IsRead_ShouldBeTrue_OnlyOnceTheEventsAreAskedFor()
	{
		ScriptedEventSource<int> source = new();
		IAsyncEnumerable<int> events = source.ReadAsync(TestContext.Current.CancellationToken);
		Assert.False(source.IsRead);
		source.Complete();

		await foreach (int _ in events)
		{
		}

		Assert.True(source.IsRead);
	}

	[Fact]
	public async Task ReadAsync_ShouldRefuseASecondReader()
	{
		ScriptedEventSource<int> source = new();
		source.Complete();
		_ = await ReadAsync(source, TestContext.Current.CancellationToken);

		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => ReadAsync(source, TestContext.Current.CancellationToken));
	}

	[Fact]
	public void Fail_ShouldRefuseAMissingFault() => _ = Assert.Throws<ArgumentNullException>(() => new ScriptedEventSource<int>().Fail(null!));
}
