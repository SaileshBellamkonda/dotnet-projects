// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the log-event block that the Cisco package reserves for itself: the block and its owner are pinned, the public check finds the block free and outside the blocks of NetTiller.Core, every log message of the assembly lies inside
/// the block, and the id and name that a dashboard or an alert rule filters on are unchanged.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoLogBlockTests
{
	private const BindingFlags LOG_METHOD_FLAGS = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

	/// <summary>The events of the package as they are pinned: the id and the name of every log message, in order of the id. A new message is added here, never edited in place.</summary>
	private static readonly (int Id, string Name)[] _pinnedEvents =
	[
		(14200, "IgnoredFailure"),
	];

	private static MethodInfo[] LogMethods() =>
	[
		.. typeof(CiscoLogBlock).Assembly.GetTypes()
			.SelectMany(static type => type.GetMethods(LOG_METHOD_FLAGS))
			.Where(static method => method.GetCustomAttribute<LoggerMessageAttribute>() is not null),
	];

	/// <summary>
	/// Verifies that the block of the package is the one that was set aside for it: from 14200 to 14299, under the area name that the registry of blocks shows.
	/// </summary>
	[Fact]
	public void Block_OfThePackage_IsPinned()
	{
		// Act and Assert
		Assert.Equal(("Drivers (Cisco)", 14200, 14299), (CiscoLogBlock.Block.Area, CiscoLogBlock.Block.First, CiscoLogBlock.Block.Last));
	}

	/// <summary>
	/// Verifies that the owner of the block is the full name of the assembly of the package, as the owner of every verb of the package is.
	/// </summary>
	[Fact]
	public void Owner_OfTheBlock_IsTheNameOfTheAssembly()
	{
		// Act and Assert
		Assert.Equal("GoldBull.NetTiller.Drivers.Cisco", CiscoLogBlock.OWNER);
		Assert.Equal("GoldBull.NetTiller.Drivers.Cisco", typeof(CiscoLogBlock).Assembly.GetName().Name);
	}

	/// <summary>
	/// Verifies that the block is free: the public check accepts it under the owner of the package, and it shares no id with a block of NetTiller.Core.
	/// </summary>
	[Fact]
	public void Block_OfThePackage_IsAccepted_AndOutsideEveryCoreBlock()
	{
		// Act
		IReadOnlyList<string> violations = LogEventBlocks.Check(CiscoLogBlock.OWNER, CiscoLogBlock.Block);

		// Assert
		Assert.Empty(violations);
		Assert.DoesNotContain(LogEventBlocks.Core, static core => core.First <= CiscoLogBlock.Block.Last && CiscoLogBlock.Block.First <= core.Last);
	}

	/// <summary>
	/// Verifies that every id of every log message of the assembly is explicit, unique and inside the block of the package, as the test of a package that reserves a block does.
	/// </summary>
	[Fact]
	public void Ids_OfEveryLogMessageOfTheAssembly_LieInsideTheBlock()
	{
		// Arrange
		Type[] logTypes = [.. LogMethods().Select(static method => method.DeclaringType!).Distinct()];

		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.ValidateEventIds(logTypes, [CiscoLogBlock.Block]);

		// Assert
		Assert.NotEmpty(logTypes);
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that the log messages of the assembly are exactly the pinned events, with the id and the name that a dashboard or an alert rule filters on.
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
