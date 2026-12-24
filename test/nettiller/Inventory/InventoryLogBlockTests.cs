// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// Tests of the log-event block that the inventory package reserves for itself: the block and its owner are pinned, the public check finds the block free, every log message of the assembly lies inside it, and the ids
/// and names that a dashboard or an alert rule filters on are unchanged.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InventoryLogBlockTests
{
	private const BindingFlags LOG_METHOD_FLAGS = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

	/// <summary>The events of the package as they are pinned: the id and the name of every log message, in order of the id. A new message is added here, never edited in place.</summary>
	private static readonly (int Id, string Name)[] _pinnedEvents =
	[
		(15000, "InventorySourceSkipped"),
		(15001, "InventoryListingStale"),
	];

	private static MethodInfo[] LogMethods() =>
	[
		.. typeof(InventoryLog).Assembly.GetTypes()
			.SelectMany(static type => type.GetMethods(LOG_METHOD_FLAGS))
			.Where(static method => method.GetCustomAttribute<LoggerMessageAttribute>() is not null),
	];

	/// <summary>
	/// Verifies that the block of the package is free for its owner, which is the name of the assembly: from 15000 to 15099.
	/// </summary>
	[Fact]
	public void Block_OfThePackage_IsPinnedAndFree()
	{
		// Act
		IReadOnlyList<string> violations = LogEventBlocks.Check(InventoryLog.OWNER, InventoryLog.Block);

		// Assert
		Assert.Empty(violations);
		Assert.Equal((15000, 15099), (InventoryLog.Block.First, InventoryLog.Block.Last));
		Assert.Equal("GoldBull.NetTiller.Inventory", InventoryLog.OWNER);
	}

	/// <summary>
	/// Verifies that every id of every log message of the assembly is explicit, unique and inside the block.
	/// </summary>
	[Fact]
	public void Ids_OfEveryLogMessageOfTheAssembly_LieInsideTheBlock()
	{
		// Arrange
		Type[] logTypes = [.. LogMethods().Select(static method => method.DeclaringType!).Distinct()];

		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.ValidateEventIds(logTypes, [InventoryLog.Block]);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that the log messages of the assembly are exactly the pinned events.
	/// </summary>
	[Fact]
	public void LogMessages_AreExactlyThePinnedEvents()
	{
		// Act
		(int Id, string Name)[] actual = [.. LogMethods().Select(static method => method.GetCustomAttribute<LoggerMessageAttribute>()!).Select(static attribute => (attribute.EventId, attribute.EventName ?? string.Empty)).OrderBy(static pair => pair.EventId)];

		// Assert
		Assert.Equal(_pinnedEvents, actual);
	}
}
