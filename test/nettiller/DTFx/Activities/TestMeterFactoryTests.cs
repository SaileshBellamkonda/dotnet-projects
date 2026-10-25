// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Tests of <see cref="TestMeterFactory"/>: one meter per name, also when several threads ask at once.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TestMeterFactoryTests
{
	/// <summary>
	/// Verifies that a repeated name gets the meter that exists, and that another name gets a meter of its own.
	/// </summary>
	[Fact]
	public void Create_WithARepeatedName_ReturnsTheExistingMeter()
	{
		// Arrange
		using TestMeterFactory factory = new();

		// Act
		Meter first = factory.Create(new MeterOptions("one"));
		Meter again = factory.Create(new MeterOptions("one"));
		Meter other = factory.Create(new MeterOptions("two"));

		// Assert
		Assert.Same(first, again);
		Assert.NotSame(first, other);
		Assert.Equal([first, other], factory.Meters);
	}

	/// <summary>
	/// Verifies that threads that ask for the same names at once get one meter per name, and that the factory lists each of them once.
	/// </summary>
	[Fact]
	public async Task Create_FromSeveralThreads_MakesOneMeterPerName()
	{
		// Arrange
		const int WORKERS = 8;
		const int NAMES = 500;
		using TestMeterFactory factory = new();
		using Barrier start = new(WORKERS);
		Meter[][] created = new Meter[WORKERS][];

		// Act: dedicated threads, so that all of them are at the barrier at once whatever the thread pool does.
		await Task.WhenAll(Enumerable.Range(0, WORKERS).Select(worker => Task.Factory.StartNew(
			() =>
			{
				start.SignalAndWait(TestContext.Current.CancellationToken);
				created[worker] = [.. Enumerable.Range(0, NAMES).Select(name => factory.Create(new MeterOptions($"meter-{name}")))];
			},
			TestContext.Current.CancellationToken,
			TaskCreationOptions.LongRunning,
			TaskScheduler.Default)));

		// Assert
		Assert.Equal(NAMES, factory.Meters.Count);
		Assert.All(created, meters => Assert.Equal(created[0], meters));
	}
}
