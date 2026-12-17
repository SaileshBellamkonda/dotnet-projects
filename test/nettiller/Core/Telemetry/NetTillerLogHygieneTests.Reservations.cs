// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Telemetry;

public sealed partial class NetTillerLogHygieneTests
{
	/// <summary>
	/// Verifies that the blocks that a package can see are exactly the blocks that this assembly owns, as plain ranges: no row that is set aside for a plugin, and no owner or holder of the internal registry.
	/// </summary>
	[Fact]
	public void LogEventBlocks_Core_IsTheCoreRowsOfTheRegistry_AsPlainRanges()
	{
		// Arrange
		LogEventRange[] expected = [.. NetTillerLogEvents.Ranges.Where(static range => range.Owner == LogEventOwner.Core).Select(static range => new LogEventRange(range.Area, range.First, range.Last))];

		// Act
		IReadOnlyList<LogEventRange> core = LogEventBlocks.Core;

		// Assert
		Assert.Equal(_pinnedRanges.Count(static pinned => pinned.Owner == LogEventOwner.Core), core.Count);
		Assert.Equal(expected, core);
		Assert.All(core, static block => Assert.Equal(typeof(LogEventRange), block.GetType()));
		Assert.IsNotType<LogEventRange[]>(core);
		Assert.Same(core, LogEventBlocks.Core);
	}

	/// <summary>
	/// Verifies that a block that shares an id with a block of this assembly is refused with the fixed text, wherever it touches the block. A block inside the block (the whole block, its first id, its last id, the inside) is refused with that text alone, because no package
	/// can hold an id there. A block that runs over an edge, or over both, is refused with that text first and may also meet a block that a package reserved in the plugin row next to it, so the only other reason that is allowed is the one for a reserved block.
	/// </summary>
	[Fact]
	public void Check_RefusesAnyBlock_ThatSharesAnIdWithACoreBlock_WithTheFixedText()
	{
		Assert.NotEmpty(LogEventBlocks.Core);
		foreach (LogEventRange core in LogEventBlocks.Core)
		{
			// Arrange
			LogEventRange[] inside =
			[
				ProbeBlock(core.First, core.Last),
				ProbeBlock(core.First, core.First),
				ProbeBlock(core.Last, core.Last),
				ProbeBlock(core.First + 1, core.Last - 1),
			];
			LogEventRange[] straddling =
			[
				ProbeBlock(core.First - 5, core.First),
				ProbeBlock(core.Last, core.Last + 5),
				ProbeBlock(core.First - 5, core.Last + 5),
			];

			// Act and Assert
			foreach (LogEventRange probe in inside)
			{
				string[] violations = [.. LogEventBlocks.Check(OWNER_ONE, probe)];
				Assert.True(violations.SequenceEqual([LogEventBlocks.OVERLAPS_CORE_MESSAGE]), $"'{core.Area}' ({core.First}-{core.Last}): the block {probe.First}-{probe.Last}, inside the block, was not refused with the text of the overlap with a block of this assembly alone.");
			}

			foreach (LogEventRange probe in straddling)
			{
				string[] violations = [.. LogEventBlocks.Check(OWNER_ONE, probe)];
				bool refused = violations.Length > 0 && violations[0] == LogEventBlocks.OVERLAPS_CORE_MESSAGE && violations.Skip(1).All(static violation => violation == LogEventBlocks.OVERLAPS_RESERVED_MESSAGE);
				Assert.True(refused, $"'{core.Area}' ({core.First}-{core.Last}): the block {probe.First}-{probe.Last} was not refused first with the text of the overlap with a block of this assembly.");
			}
		}
	}

	/// <summary>
	/// Verifies that an id that a message of this assembly uses cannot be taken by a package: a block of that one id is refused, so the ids that exist are covered by the refusal and not only the blocks around them.
	/// </summary>
	[Fact]
	public void Check_RefusesTheIdOfEveryMessageOfTheCore()
	{
		// Arrange
		List<LogMessage> messages = Messages();

		// Act and Assert
		Assert.NotEmpty(messages);
		Assert.All(messages, message => Assert.Equal([LogEventBlocks.OVERLAPS_CORE_MESSAGE], LogEventBlocks.Check(OWNER_TWO, ProbeBlock(message.EventId, message.EventId))));
	}

	/// <summary>
	/// Verifies that the rows that are set aside for plugin packages are not blocks of this assembly: a package reserves a block inside every row without a refusal, which is how the packages that exist take over the rows that carry their name, and a block that runs from a block
	/// of this assembly into the block that was reserved in the row next to it is refused for both reasons. The reserved block is narrow and in the middle of its row, so that the rest of the row stays free for the other tests of the process.
	/// </summary>
	[Fact]
	public void Check_AcceptsABlockInsideAPluginRow_AndRefusesOneThatRunsIntoACoreBlock()
	{
		// Arrange
		List<NetTillerLogEventRange> rows = [.. NetTillerLogEvents.Ranges.Where(static range => range.Owner == LogEventOwner.Plugin)];
		int spanning = 0;

		// Act and Assert
		Assert.NotEmpty(rows);
		foreach (NetTillerLogEventRange row in rows)
		{
			int middle = row.First + ((row.Last - row.First) / 2);
			LogEventRange interior = ProbeBlock(middle, middle + 9);
			Assert.Empty(LogEventBlocks.Check(OWNER_PLUGINS, interior));

			foreach (LogEventRange core in LogEventBlocks.Core.Where(neighbour => neighbour.Last + 1 == row.First || row.Last + 1 == neighbour.First))
			{
				LogEventRange across = core.Last < row.First ? ProbeBlock(core.Last, interior.Last) : ProbeBlock(interior.First, core.First);
				Assert.Equal([LogEventBlocks.OVERLAPS_CORE_MESSAGE, LogEventBlocks.OVERLAPS_RESERVED_MESSAGE], LogEventBlocks.Check(OWNER_TWO, across));
				spanning++;
			}
		}

		Assert.True(spanning > 0, "No plugin row has a block of this assembly next to it.");
	}

	/// <summary>
	/// Verifies that a block from the region of the packages is accepted and recorded under its owner, and that the registry holds it once.
	/// </summary>
	[Fact]
	public void Check_AcceptsABlock_InTheRegionOfThePackages_AndRecordsItOnce()
	{
		// Arrange
		LogEventRange block = ProbeBlock(19950, 19959);

		// Act
		IReadOnlyList<string> first = LogEventBlocks.Check(OWNER_ONE, block);
		IReadOnlyList<string> second = LogEventBlocks.Check(OWNER_ONE, block);

		// Assert
		Assert.Empty(first);
		Assert.Empty(second);
		Assert.Single(LogEventBlocks.Reserved(), static entry => entry.Owner == OWNER_ONE && entry.Block.First == 19950 && entry.Block.Last == 19959);
	}

	/// <summary>
	/// Verifies that a block that shares an id with a block that a package reserved earlier is refused with the fixed text, whichever way the two overlap (either edge, the inside, a block that holds it, the same block, a single shared id), and that the owner of the first block is refused too when it asks for another block that overlaps.
	/// </summary>
	[Fact]
	public void Check_RefusesAnyBlock_ThatSharesAnIdWithAReservedBlock_WithTheFixedText()
	{
		// Arrange
		Assert.Empty(LogEventBlocks.Check(OWNER_ONE, ProbeBlock(19800, 19899)));
		LogEventRange[] probes =
		[
			ProbeBlock(19790, 19800),
			ProbeBlock(19899, 19910),
			ProbeBlock(19800, 19899),
			ProbeBlock(19820, 19830),
			ProbeBlock(19790, 19910),
			ProbeBlock(19800, 19800),
			ProbeBlock(19899, 19899),
		];

		// Act and Assert
		foreach (LogEventRange probe in probes)
		{
			string[] violations = [.. LogEventBlocks.Check(OWNER_TWO, probe)];
			Assert.True(violations.SequenceEqual([LogEventBlocks.OVERLAPS_RESERVED_MESSAGE]), $"The block {probe.First}-{probe.Last} was not refused with the text of the overlap with a reserved block.");
		}

		Assert.Equal([LogEventBlocks.OVERLAPS_RESERVED_MESSAGE], LogEventBlocks.Check(OWNER_ONE, ProbeBlock(19850, 19910)));
	}

	/// <summary>
	/// Verifies that a block that touches a block of this assembly and a block that a package reserved gets both refusals, the one for this assembly first. Both come from blocks that can never change hands: the block of this assembly is the first one of the registry, and the reserved
	/// block sits at the edge of the plugin row that follows it, which this assembly must not use (space that is not in a row would be free for this assembly to take later, and a reservation there would then refuse a block that this test needs to be free).
	/// </summary>
	[Fact]
	public void Check_GivesBothRefusals_ForABlockThatOverlapsACoreBlockAndAReservedOne()
	{
		// Arrange
		LogEventRange core = LogEventBlocks.Core[0];
		NetTillerLogEventRange row = NetTillerLogEvents.Ranges.Single(range => range.Owner == LogEventOwner.Plugin && range.First == core.Last + 1);
		Assert.Empty(LogEventBlocks.Check(OWNER_TWO, ProbeBlock(row.First, row.First + 9)));

		// Act
		IReadOnlyList<string> violations = LogEventBlocks.Check(OWNER_THREE, ProbeBlock(core.Last - 9, row.First + 4));

		// Assert
		Assert.Equal([LogEventBlocks.OVERLAPS_CORE_MESSAGE, LogEventBlocks.OVERLAPS_RESERVED_MESSAGE], violations);
	}

	/// <summary>
	/// Verifies that blocks that touch without sharing an id are accepted: the block below and the block above a reserved block, which is how a package takes the next free block.
	/// </summary>
	[Fact]
	public void Check_AcceptsBlocks_ThatAreAdjacentButDisjoint()
	{
		// Arrange
		Assert.Empty(LogEventBlocks.Check(OWNER_ONE, ProbeBlock(19710, 19719)));

		// Act
		IReadOnlyList<string> below = LogEventBlocks.Check(OWNER_TWO, ProbeBlock(19700, 19709));
		IReadOnlyList<string> above = LogEventBlocks.Check(OWNER_THREE, ProbeBlock(19720, 19729));

		// Assert
		Assert.Empty(below);
		Assert.Empty(above);
	}

	/// <summary>
	/// Verifies that a reservation that is made again with the same owner and the same ids is accepted and changes nothing, so a test that checks its block in every test, or in a second run of the process, is not refused by its own earlier check.
	/// </summary>
	[Fact]
	public void Check_AcceptsTheSameReservationAgain_FromTheSameOwner()
	{
		// Arrange
		LogEventRange block = ProbeBlock(19730, 19739);
		Assert.Empty(LogEventBlocks.Check(OWNER_ONE, block));

		// Act
		IReadOnlyList<string> again = LogEventBlocks.Check(OWNER_ONE, ProbeBlock(19730, 19739));
		IReadOnlyList<string> byAnother = LogEventBlocks.Check(OWNER_TWO, block);

		// Assert
		Assert.Empty(again);
		Assert.Equal([LogEventBlocks.OVERLAPS_RESERVED_MESSAGE], byAnother);
		Assert.Single(LogEventBlocks.Reserved(), static entry => entry.Block.First == 19730 && entry.Block.Last == 19739);
	}

	/// <summary>
	/// Verifies that a refused block is not recorded: a block that overlaps only the refused request, and nothing that was reserved, is accepted afterwards.
	/// </summary>
	[Fact]
	public void Check_DoesNotRecordARefusedBlock()
	{
		// Arrange
		Assert.Empty(LogEventBlocks.Check(OWNER_ONE, ProbeBlock(19740, 19759)));
		Assert.Equal([LogEventBlocks.OVERLAPS_RESERVED_MESSAGE], LogEventBlocks.Check(OWNER_TWO, ProbeBlock(19750, 19779)));

		// Act
		IReadOnlyList<string> violations = LogEventBlocks.Check(OWNER_THREE, ProbeBlock(19760, 19779));

		// Assert
		Assert.Empty(violations);
		Assert.DoesNotContain(LogEventBlocks.Reserved(), static entry => entry.Block.First == 19750);
	}

	/// <summary>
	/// Verifies that an owner that is not a name is refused with an exception, and so is a block that is not there: the reservation is a call of a package author, and a call that cannot mean anything fails at once.
	/// </summary>
	[Fact]
	public void Check_WithoutAnOwnerOrABlock_Throws()
	{
		// Arrange
		LogEventRange block = ProbeBlock(19990, 19991);

		// Act and Assert
		Assert.Throws<ArgumentNullException>("owner", () => LogEventBlocks.Check(null!, block));
		Assert.Throws<ArgumentException>("owner", () => LogEventBlocks.Check(string.Empty, block));
		Assert.Throws<ArgumentException>("owner", () => LogEventBlocks.Check("   ", block));
		Assert.Throws<ArgumentNullException>("block", () => LogEventBlocks.Check(OWNER_ONE, null!));
		Assert.DoesNotContain(LogEventBlocks.Reserved(), static entry => entry.Block.First == 19990);
	}

	/// <summary>
	/// Verifies the order of the checks of the arguments: a call with neither a usable owner nor a block is reported for the owner, with the kind of exception that the owner calls for, and not for the block.
	/// </summary>
	[Fact]
	public void Check_WithNeitherAnOwnerNorABlock_ReportsTheOwnerFirst()
	{
		// Act and Assert
		Assert.Throws<ArgumentException>("owner", () => LogEventBlocks.Check(string.Empty, null!));
		Assert.Throws<ArgumentException>("owner", () => LogEventBlocks.Check("   ", null!));
		Assert.Throws<ArgumentNullException>("owner", () => LogEventBlocks.Check(null!, null!));
	}

	/// <summary>
	/// Verifies that the owner is compared as it is written: two owners that differ only in case are two owners, so the owner that asks for the same ids in the other case is refused as a package that comes second, and the first owner is still accepted.
	/// </summary>
	[Fact]
	public void Check_ComparesTheOwnerAsWritten_SoAnOwnerInAnotherCaseIsAnotherOwner()
	{
		// Arrange
		Assert.Empty(LogEventBlocks.Check("Hygiene.Case.Owner", ProbeBlock(19960, 19969)));

		// Act
		IReadOnlyList<string> otherCase = LogEventBlocks.Check("hygiene.case.owner", ProbeBlock(19960, 19969));
		IReadOnlyList<string> sameCase = LogEventBlocks.Check("Hygiene.Case.Owner", ProbeBlock(19960, 19969));

		// Assert
		Assert.Equal([LogEventBlocks.OVERLAPS_RESERVED_MESSAGE], otherCase);
		Assert.Empty(sameCase);
	}

	/// <summary>
	/// Verifies, round after round, that many packages that reserve overlapping blocks at the same moment are decided one by one: in every round exactly one is accepted and recorded, and every other one is refused with the fixed text. A round has its own ids, so a block that was
	/// accepted in an earlier round never decides a later one, and a check that reads the reservations outside the lock that guards the write is caught in the rounds in which two threads read before either writes.
	/// </summary>
	[Fact]
	public async Task Check_UnderContention_AcceptsExactlyOneOfManyOverlappingBlocks()
	{
		for (int round = 0; round < ROUNDS; round++)
		{
			// Arrange
			int first = OVERLAPPING_ROUNDS_FIRST + (2 * round);

			// Act
			IReadOnlyList<string>[] results = await ContendAsync(contender => ($"{CONTENDER_PREFIX}{round}.{contender}", ProbeBlock(first, first + (contender % 2))));

			// Assert
			int accepted = results.Count(static result => result.Count == 0);
			Assert.True(accepted == 1, $"Round {round}: {accepted} of {CONTENDERS} overlapping blocks were accepted, not one.");
			Assert.All(results.Where(static result => result.Count != 0), static result => Assert.Equal([LogEventBlocks.OVERLAPS_RESERVED_MESSAGE], result));
			int recorded = LogEventBlocks.Reserved().Count(entry => entry.Block.First == first);
			Assert.True(recorded == 1, $"Round {round}: {recorded} blocks were recorded for the ids {first} to {first + 1}, not one.");
		}
	}

	/// <summary>
	/// Verifies, round after round, that the same reservation made by many threads at the same moment is accepted for every one of them and recorded once. A round has its own id, so only the first check of a round can record the block, and a check that reads the reservations
	/// outside the lock that guards the write is caught in the rounds in which two threads read before either writes.
	/// </summary>
	[Fact]
	public async Task Check_UnderContention_AcceptsTheSameReservationForEveryThread_AndRecordsItOnce()
	{
		for (int round = 0; round < ROUNDS; round++)
		{
			// Arrange
			int id = SAME_BLOCK_ROUNDS_FIRST + round;

			// Act
			IReadOnlyList<string>[] results = await ContendAsync(_ => (OWNER_THREE, ProbeBlock(id, id)));

			// Assert
			Assert.True(results.All(static result => result.Count == 0), $"Round {round}: a thread was refused the block that its owner reserved.");
			int recorded = LogEventBlocks.Reserved().Count(entry => entry.Block.First == id && entry.Block.Last == id);
			Assert.True(recorded == 1, $"Round {round}: the block {id} was recorded {recorded} times, not once.");
		}
	}

	/// <summary>
	/// Verifies, over everything that was reserved in this process, that no reserved block shares an id with a block of this assembly or with another reserved block.
	/// </summary>
	[Fact]
	public void ReservedBlocks_OfTheProcess_NeverShareAnIdWithACoreBlockOrWithEachOther()
	{
		// Arrange
		Assert.Empty(LogEventBlocks.Check(OWNER_ONE, ProbeBlock(19980, 19989)));

		// Act
		IReadOnlyList<(string Owner, LogEventRange Block)> reserved = LogEventBlocks.Reserved();

		// Assert
		Assert.NotEmpty(reserved);
		for (int index = 0; index < reserved.Count; index++)
		{
			LogEventRange block = reserved[index].Block;
			Assert.DoesNotContain(LogEventBlocks.Core, core => core.Overlaps(block));
			for (int other = index + 1; other < reserved.Count; other++)
			{
				Assert.False(block.Overlaps(reserved[other].Block), $"The blocks {block.First}-{block.Last} and {reserved[other].Block.First}-{reserved[other].Block.Last} were both reserved and share an id.");
			}
		}
	}

	private static LogEventRange ProbeBlock(int first, int last) => new("Hygiene probe", first, last);

	/// <summary>Runs one reservation on each of a set of dedicated threads that start at the same moment, and returns what each one was told.</summary>
	/// <param name="reservation">The owner and the block that thread number <c>n</c> reserves.</param>
	/// <returns>The violations that each thread got, by thread number.</returns>
	private static async Task<IReadOnlyList<string>[]> ContendAsync(Func<int, (string Owner, LogEventRange Block)> reservation)
	{
		using Barrier barrier = new(CONTENDERS);
		Task<IReadOnlyList<string>>[] contenders = [.. Enumerable.Range(0, CONTENDERS).Select(contender => Task.Factory.StartNew(
			() =>
			{
				(string owner, LogEventRange block) = reservation(contender);
				return barrier.SignalAndWait(_contentionTimeout) ? LogEventBlocks.Check(owner, block) : throw new TimeoutException("The threads did not all reach the barrier.");
			},
			CancellationToken.None,
			TaskCreationOptions.LongRunning,
			TaskScheduler.Default))];

		return await Task.WhenAll(contenders).WaitAsync(_contentionTimeout, TestContext.Current.CancellationToken);
	}
}
