// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// Tests of the log-event block that a package outside NetTiller reserves: Acme names its block and its owner, the public check finds the block free and outside the blocks of NetTiller.Core, its own log methods use ids inside the block, and a block
/// that overlaps a block of NetTiller.Core or the block of another package is refused with fixed text.
/// </summary>
public sealed class AcmeLogBlockTests
{
	private const string OVERLAPS_CORE_TEXT = "The log-event block overlaps a block that NetTiller.Core keeps for itself. Choose a block outside the blocks of NetTiller.Core, in the range that was set aside for the package.";

	private const string OVERLAPS_RESERVED_TEXT = "The log-event block overlaps a block that a package reserved earlier in this process. Each package keeps its event ids in a block of its own; choose the block that was set aside for the package.";

	private const string FABRIKAM = "Fabrikam.NetTiller.Probe";

	private const string CONTOSO = "Contoso.NetTiller.Probe";

	private const string LITWARE = "Litware.NetTiller.Probe";

	private const int CONTENDERS = 8;

	private const int ROUNDS = 200;

	private const int ROUNDS_FIRST = 19500;

	private static readonly TimeSpan _contentionTimeout = TimeSpan.FromSeconds(60);

	/// <summary>
	/// Verifies that the block of the package is free: the public check accepts it under the owner constant of the package, it shares no id with a block of NetTiller.Core, and it lies in the region of the test packages.
	/// </summary>
	[Fact]
	public void Block_OfThePackage_IsAccepted_AndOutsideEveryCoreBlock()
	{
		// Act
		IReadOnlyList<string> violations = LogEventBlocks.Check(AcmeLogBlock.OWNER, AcmeLogBlock.Block);

		// Assert
		Assert.Empty(violations);
		Assert.NotEmpty(LogEventBlocks.Core);
		Assert.DoesNotContain(LogEventBlocks.Core, static core => core.Overlaps(AcmeLogBlock.Block));
		Assert.Equal((19000, 19099), (AcmeLogBlock.Block.First, AcmeLogBlock.Block.Last));
		Assert.Equal(AcmeVerbs.OWNER, AcmeLogBlock.OWNER);
	}

	/// <summary>
	/// Verifies, as the test of a package does, that every id of the log methods of the package lies inside its block, is explicit and unique, and that the check bites: the same methods against a block that does not hold their ids are reported.
	/// </summary>
	[Fact]
	public void Ids_OfThePackageLogMethods_LieInsideItsBlock()
	{
		// Arrange
		int methods = typeof(AcmeLogBlock).GetMethods(BindingFlags.Static | BindingFlags.NonPublic).Count(static method => method.GetCustomAttribute<LoggerMessageAttribute>() is not null);

		// Act
		IReadOnlyList<string> inside = LogEventRangeValidator.ValidateEventIds([typeof(AcmeLogBlock)], [AcmeLogBlock.Block]);
		IReadOnlyList<string> elsewhere = LogEventRangeValidator.ValidateEventIds([typeof(AcmeLogBlock)], [new LogEventRange("Elsewhere", 19200, 19299)]);

		// Assert
		Assert.Equal(2, methods);
		Assert.Empty(inside);
		Assert.Equal(methods, elsewhere.Count);
	}

	/// <summary>
	/// Verifies that the log methods of the package log inside the block: the ids that reach a logger are the ids of the block, with the names that the package gave them.
	/// </summary>
	[Fact]
	public void LogMethods_LogInsideTheBlock()
	{
		// Arrange
		RecordingLogger logger = new();

		// Act
		AcmeLogBlock.WidgetShown(logger, 3);
		AcmeLogBlock.WidgetRefused(logger, "duplicate");

		// Assert
		Assert.Equal([AcmeLogBlock.WIDGET_SHOWN, AcmeLogBlock.WIDGET_REFUSED], logger.Entries.Select(static entry => entry.Id.Id));
		Assert.Equal(["AcmeWidgetShown", "AcmeWidgetRefused"], logger.Entries.Select(static entry => entry.Id.Name));
	}

	/// <summary>
	/// Verifies that a block that shares an id with a block of NetTiller.Core is refused with fixed text, for every block that the core publishes, whether the block is the same or only touches it at its last id.
	/// </summary>
	[Fact]
	public void Check_RefusesABlock_ThatOverlapsACoreBlock_WithFixedText()
	{
		// Act and Assert
		Assert.NotEmpty(LogEventBlocks.Core);
		Assert.All(LogEventBlocks.Core, core =>
		{
			Assert.Equal([OVERLAPS_CORE_TEXT], LogEventBlocks.Check(CONTOSO, new LogEventRange("Elsewhere", core.First, core.Last)));
			Assert.Equal([OVERLAPS_CORE_TEXT], LogEventBlocks.Check(CONTOSO, new LogEventRange("Elsewhere", core.Last, core.Last + 10)));
		});
	}

	/// <summary>
	/// Verifies that a block that shares an id with the block of the Acme package is refused with fixed text when another package asks for it, however the two overlap, and that the block of the Acme package is still accepted afterwards.
	/// </summary>
	[Fact]
	public void Check_RefusesABlock_ThatOverlapsTheBlockOfAnotherPackage_WithFixedText()
	{
		// Arrange
		Assert.Empty(LogEventBlocks.Check(AcmeLogBlock.OWNER, AcmeLogBlock.Block));
		LogEventRange[] overlapping =
		[
			new("Elsewhere", 19050, 19150),
			new("Elsewhere", 18950, 19000),
			new("Elsewhere", 19099, 19099),
			new("Elsewhere", 19000, 19099),
			new("Elsewhere", 19010, 19020),
			new("Elsewhere", 18900, 19200),
		];

		// Act and Assert
		Assert.All(overlapping, probe => Assert.Equal([OVERLAPS_RESERVED_TEXT], LogEventBlocks.Check(CONTOSO, probe)));
		Assert.Empty(LogEventBlocks.Check(AcmeLogBlock.OWNER, AcmeLogBlock.Block));
	}

	/// <summary>
	/// Verifies that blocks that touch without sharing an id are accepted, on both sides of a reserved block, and that a package that checks its block again is not refused by its own earlier check.
	/// </summary>
	[Fact]
	public void Check_AcceptsBlocks_ThatAreAdjacentButDisjoint_AndTheSameReservationAgain()
	{
		// Arrange
		LogEventRange fabrikam = new("Fabrikam (stand-in package)", 19100, 19199);

		// Act
		IReadOnlyList<string> fabrikamBlock = LogEventBlocks.Check(FABRIKAM, fabrikam);
		IReadOnlyList<string> contosoAbove = LogEventBlocks.Check(CONTOSO, new LogEventRange("Contoso (stand-in package)", 19200, 19299));
		IReadOnlyList<string> acmeBlock = LogEventBlocks.Check(AcmeLogBlock.OWNER, AcmeLogBlock.Block);
		IReadOnlyList<string> fabrikamAgain = LogEventBlocks.Check(FABRIKAM, new LogEventRange("Fabrikam (stand-in package)", 19100, 19199));

		// Assert
		Assert.Empty(fabrikamBlock);
		Assert.Empty(contosoAbove);
		Assert.Empty(acmeBlock);
		Assert.Empty(fabrikamAgain);
	}

	/// <summary>
	/// Verifies that a refused block is not recorded: a block that overlaps only the refused request, and no block that was reserved, is accepted afterwards.
	/// </summary>
	[Fact]
	public void Check_DoesNotRecordARefusedBlock()
	{
		// Arrange
		Assert.Empty(LogEventBlocks.Check(FABRIKAM, new LogEventRange("Fabrikam (second block)", 19400, 19449)));
		Assert.Equal([OVERLAPS_RESERVED_TEXT], LogEventBlocks.Check(CONTOSO, new LogEventRange("Contoso (refused block)", 19430, 19460)));

		// Act
		IReadOnlyList<string> violations = LogEventBlocks.Check(LITWARE, new LogEventRange("Litware (stand-in package)", 19450, 19470));

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a call that cannot mean anything fails at once: an owner that is not a name, and a block that is not there.
	/// </summary>
	[Fact]
	public void Check_WithoutAnOwnerOrABlock_Throws()
	{
		// Arrange
		LogEventRange block = new("Elsewhere", 19990, 19991);

		// Act and Assert
		Assert.Throws<ArgumentNullException>("owner", () => LogEventBlocks.Check(null!, block));
		Assert.Throws<ArgumentException>("owner", () => LogEventBlocks.Check(string.Empty, block));
		Assert.Throws<ArgumentException>("owner", () => LogEventBlocks.Check("   ", block));
		Assert.Throws<ArgumentNullException>("block", () => LogEventBlocks.Check(FABRIKAM, null!));
		Assert.Throws<ArgumentException>("owner", () => LogEventBlocks.Check(string.Empty, null!));
		Assert.Throws<ArgumentNullException>("owner", () => LogEventBlocks.Check(null!, null!));
	}

	/// <summary>
	/// Verifies that the owner is compared as it is written: the same ids asked for under the owner of the package in the other case are refused as the ids of another package, while the owner of the package is still accepted.
	/// </summary>
	[Fact]
	public void Check_ComparesTheOwnerAsWritten_SoTheOwnerInAnotherCaseIsAnotherOwner()
	{
		// Arrange
		Assert.Empty(LogEventBlocks.Check(AcmeLogBlock.OWNER, AcmeLogBlock.Block));
		string otherCase = AcmeLogBlock.OWNER.ToUpperInvariant();

		// Act
		IReadOnlyList<string> byOtherCase = LogEventBlocks.Check(otherCase, new LogEventRange("Elsewhere", AcmeLogBlock.FIRST, AcmeLogBlock.LAST));
		IReadOnlyList<string> byOwner = LogEventBlocks.Check(AcmeLogBlock.OWNER, AcmeLogBlock.Block);

		// Assert
		Assert.NotEqual(AcmeLogBlock.OWNER, otherCase);
		Assert.Equal([OVERLAPS_RESERVED_TEXT], byOtherCase);
		Assert.Empty(byOwner);
	}

	/// <summary>
	/// Verifies, round after round, that packages that reserve overlapping blocks at the same moment are decided one by one: in every round exactly one is accepted, and every other one is refused with the fixed text. A round has a fresh set of threads and ids of its own,
	/// so a check that reads the reservations outside the lock that guards the write is caught in the rounds in which two threads read before either writes.
	/// </summary>
	[Fact]
	public async Task Check_UnderContention_AcceptsExactlyOneOfManyOverlappingBlocks()
	{
		for (int round = 0; round < ROUNDS; round++)
		{
			// Arrange
			int first = ROUNDS_FIRST + (2 * round);
			using Barrier barrier = new(CONTENDERS);
			Task<IReadOnlyList<string>>[] contenders = [.. Enumerable.Range(0, CONTENDERS).Select(contender => Task.Factory.StartNew(
				() =>
				{
					LogEventRange block = new("Contender", first, first + (contender % 2));
					return barrier.SignalAndWait(_contentionTimeout) ? LogEventBlocks.Check($"Contender.NetTiller.Probe.{round}.{contender}", block) : throw new TimeoutException("The threads did not all reach the barrier.");
				},
				CancellationToken.None,
				TaskCreationOptions.LongRunning,
				TaskScheduler.Default))];

			// Act
			IReadOnlyList<string>[] results = await Task.WhenAll(contenders).WaitAsync(_contentionTimeout, TestContext.Current.CancellationToken);

			// Assert
			int accepted = results.Count(static result => result.Count == 0);
			Assert.True(accepted == 1, $"Round {round}: {accepted} of {CONTENDERS} overlapping blocks were accepted, not one.");
			Assert.All(results.Where(static result => result.Count != 0), static result => Assert.Equal([OVERLAPS_RESERVED_TEXT], result));
		}
	}

	/// <summary>A logger that keeps the event id and the level of what it is told.</summary>
	private sealed class RecordingLogger : ILogger
	{
		public List<(EventId Id, LogLevel Level)> Entries { get; } = [];

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Entries.Add((eventId, logLevel));
	}
}
