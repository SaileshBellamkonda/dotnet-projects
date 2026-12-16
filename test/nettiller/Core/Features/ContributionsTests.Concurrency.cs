// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

public sealed partial class ContributionsTests
{
	/// <summary>
	/// Verifies that the record is made after the engine call succeeded: a call that throws is not recorded, the exception reaches the caller as it is, and another package can still take the pack and the names.
	/// </summary>
	[Fact]
	public void TryRegister_WhenTheEngineCallThrows_RecordsNothing_AndLetsTheExceptionThrough()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		InvalidOperationException boom = new("The engine refused.");

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Step(services, scope, PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1)], register: () => throw boom));
		bool otherOwner = Step(services, scope, PACK, OWNER_B, typeof(IAlphaSteps), [(ECHO, V1)]);
		bool repeated = Step(services, scope, PACK, OWNER_B, typeof(IAlphaSteps), [(ECHO, V1)]);

		// Assert
		Assert.Same(boom, exception);
		Assert.True(otherOwner);
		Assert.False(repeated);
	}

	/// <summary>
	/// Verifies that the engine call is the last step: the names are recorded only after it ran, so a call of the engine that looks at the ledger by registering in the same ledger is refused with fixed text, and the outer call is not recorded.
	/// </summary>
	[Fact]
	public void TryRegister_FromTheEngineCallOfTheSameCollection_ThrowsAndRecordsNothing()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Step(services, scope, PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1)], register: () => Step(services, scope, "Beta", OWNER_B, typeof(IBetaSteps), [("Beta/Echo", V1)])));
		bool outer = Acme(services, scope);
		bool inner = Step(services, scope, "Beta", OWNER_B, typeof(IBetaSteps), [("Beta/Echo", V1)]);

		// Assert
		Assert.Equal(REENTRY, exception.Message);
		Assert.True(outer);
		Assert.True(inner);
	}

	/// <summary>
	/// Verifies that the engine call may register in the ledger of another collection, which is another lock.
	/// </summary>
	[Fact]
	public void TryRegister_FromTheEngineCallOfAnotherCollection_Registers()
	{
		// Arrange
		ServiceCollection outer = new();
		ServiceCollection inner = new();
		bool innerRegistered = false;

		// Act
		bool outerRegistered = Step(outer, new object(), PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1)], register: () => innerRegistered = Acme(inner, new object()));

		// Assert
		Assert.True(outerRegistered);
		Assert.True(innerRegistered);
	}

	/// <summary>
	/// Verifies the atomicity of the first call: many callers of one key, started together on a fresh collection, register once between them, run the engine call once, and the others get <see langword="false"/>. A second ledger made by the race
	/// would register once more, so this also proves that the collection has one ledger.
	/// </summary>
	/// <returns>A task that completes when the rounds are done.</returns>
	[Fact]
	public async Task TryRegister_OfOneKeyFromManyThreads_RegistersOnce_AcrossManyFreshCollections()
	{
		// Arrange
		const int CALLERS = 8;
		const int ROUNDS = 60;

		for (int round = 0; round < ROUNDS; round++)
		{
			ServiceCollection services = new();
			object scope = new();
			int calls = 0;
			using Barrier start = new(CALLERS);

			// Act
			Task<bool>[] callers = [.. Enumerable.Range(0, CALLERS).Select(_ => Task.Factory.StartNew(
				() =>
				{
					Assert.True(start.SignalAndWait(TimeSpan.FromSeconds(30)));
					return Step(services, scope, PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1)], register: () =>
					{
						_ = Interlocked.Increment(ref calls);
						Widen();
					});
				},
				TestContext.Current.CancellationToken,
				TaskCreationOptions.LongRunning,
				TaskScheduler.Default))];
			bool[] results = await Task.WhenAll(callers).WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken).ConfigureAwait(true);

			// Assert
			Assert.Equal(1, results.Count(static result => result));
			Assert.Equal(1, calls);
			Assert.False(Acme(services, scope));
		}
	}

	/// <summary>
	/// Verifies the atomicity of the pack: many owners that ask for one pack together, on a fresh collection, give one winner, who runs the engine call once, and every other owner is refused naming the winner.
	/// </summary>
	/// <returns>A task that completes when the rounds are done.</returns>
	[Fact]
	public async Task TryRegister_OfOnePackFromManyOwners_HasOneWinner_AcrossManyFreshCollections()
	{
		// Arrange
		const int CALLERS = 8;
		const int ROUNDS = 60;

		for (int round = 0; round < ROUNDS; round++)
		{
			ServiceCollection services = new();
			object scope = new();
			int calls = 0;
			using Barrier start = new(CALLERS);

			// Act
			Task<(string Owner, Exception? Failure, bool Registered)>[] callers = [.. Enumerable.Range(0, CALLERS).Select(index => Task.Factory.StartNew(
				() =>
				{
					string owner = $"Contoso.NetTiller.Owner{index}";
					Assert.True(start.SignalAndWait(TimeSpan.FromSeconds(30)));
					try
					{
						return (owner, (Exception?)null, Step(services, scope, PACK, owner, typeof(IAlphaSteps), [(ECHO, V1)], register: () =>
						{
							_ = Interlocked.Increment(ref calls);
							Widen();
						}));
					}
					catch (InvalidOperationException exception)
					{
						return (owner, exception, false);
					}
				},
				TestContext.Current.CancellationToken,
				TaskCreationOptions.LongRunning,
				TaskScheduler.Default))];
			(string Owner, Exception? Failure, bool Registered)[] results = await Task.WhenAll(callers).WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken).ConfigureAwait(true);

			// Assert
			(string Owner, Exception? Failure, bool Registered) winner = Assert.Single(results, static result => result.Registered);
			Assert.Equal(1, calls);
			Assert.Equal(CALLERS - 1, results.Count(static result => result.Failure is not null));
			Assert.All(results.Where(static result => result.Failure is not null), result => Assert.Equal(PackOwner(PACK, winner.Owner, result.Owner), result.Failure!.Message));
		}
	}

	/// <summary>
	/// Verifies the atomicity of the operation: two packs that derive one operation, asked for together, give one winner and one refusal that names both, whichever came first, so the check of the operation and the record of the name are one step.
	/// </summary>
	/// <returns>A task that completes when the rounds are done.</returns>
	[Fact]
	public async Task TryRegister_OfTwoNamesThatDeriveOneOperation_FromTwoThreads_HasOneWinner_AcrossManyFreshCollections()
	{
		// Arrange
		const int ROUNDS = 100;

		for (int round = 0; round < ROUNDS; round++)
		{
			ServiceCollection services = new();
			using Barrier start = new(2);

			// Act
			Task<InvalidOperationException?> Race(string pack, string owner, Type contract) => Task.Factory.StartNew(
				() =>
				{
					Assert.True(start.SignalAndWait(TimeSpan.FromSeconds(30)));
					try
					{
						_ = Step(services, new object(), pack, owner, contract, [(pack + "/Echo", V1)], register: Widen);
						return null;
					}
					catch (InvalidOperationException exception)
					{
						return exception;
					}
				},
				TestContext.Current.CancellationToken,
				TaskCreationOptions.LongRunning,
				TaskScheduler.Default);

			InvalidOperationException?[] failures = await Task.WhenAll(Race("Sample", OWNER_A, typeof(IAlphaSteps)), Race("sample", OWNER_B, typeof(IBetaSteps))).WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken).ConfigureAwait(true);

			// Assert
			InvalidOperationException failure = Assert.Single(failures.OfType<InvalidOperationException>());
			Assert.Contains("'sample.echo'", failure.Message, StringComparison.Ordinal);
			Assert.Contains(OWNER_A, failure.Message, StringComparison.Ordinal);
			Assert.Contains(OWNER_B, failure.Message, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that registrations that do not meet are not lost to each other: many packs registered together on one collection and one scope, in several rounds on fresh collections, are all recorded, and each is a repeat afterwards.
	/// </summary>
	/// <returns>A task that completes when the rounds are done.</returns>
	[Fact]
	public async Task TryRegister_OfManyPacksFromManyThreads_RecordsEveryPack_AcrossManyFreshCollections()
	{
		// Arrange
		const int CALLERS = 8;
		const int ROUNDS = 30;
		string[] packs = [.. Enumerable.Range(0, CALLERS).Select(static index => $"Pack{index}")];

		for (int round = 0; round < ROUNDS; round++)
		{
			ServiceCollection services = new();
			object scope = new();
			using Barrier start = new(CALLERS);

			// Act
			Task<bool>[] callers = [.. packs.Select(pack => Task.Factory.StartNew(
				() =>
				{
					Assert.True(start.SignalAndWait(TimeSpan.FromSeconds(30)));
					return Step(services, scope, pack, OWNER_A, typeof(IAlphaSteps), [(pack + "/Echo", V1)], register: Widen);
				},
				TestContext.Current.CancellationToken,
				TaskCreationOptions.LongRunning,
				TaskScheduler.Default))];
			bool[] first = await Task.WhenAll(callers).WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken).ConfigureAwait(true);
			bool[] again = [.. packs.Select(pack => Step(services, scope, pack, OWNER_A, typeof(IAlphaSteps), [(pack + "/Echo", V1)]))];

			// Assert
			Assert.All(first, Assert.True);
			Assert.All(again, Assert.False);
		}
	}
}
