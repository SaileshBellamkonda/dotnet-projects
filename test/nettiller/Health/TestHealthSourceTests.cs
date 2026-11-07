// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// Tests of <see cref="TestHealthSource"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TestHealthSourceTests
{
	/// <summary>
	/// Verifies that reads from several threads at once, as a health check service makes them, are all remembered.
	/// </summary>
	[Fact]
	public async Task Read_FromSeveralThreads_RemembersEveryWindow()
	{
		// Arrange
		const int WORKERS = 8;
		const int READS = 20_000;
		TestHealthSource source = new(new ManualTimeProvider());
		using Barrier start = new(WORKERS);

		// Act: dedicated threads, so that all of them are at the barrier at once whatever the thread pool does.
		await Task.WhenAll(Enumerable.Range(0, WORKERS).Select(worker => Task.Factory.StartNew(
			() =>
			{
				start.SignalAndWait(TestContext.Current.CancellationToken);
				for (int read = 0; read < READS; read++)
				{
					_ = source.Read(TimeSpan.FromMinutes(1));
				}
			},
			TestContext.Current.CancellationToken,
			TaskCreationOptions.LongRunning,
			TaskScheduler.Default)));

		// Assert
		Assert.Equal(WORKERS * READS, source.Windows.Count);
	}
}
