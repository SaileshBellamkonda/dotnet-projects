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
	/// Verifies the registry of blocks itself: sorted, no overlap, the two rows after the connection block of this assembly are set aside for packages, and the engine blocks are reserved for this assembly.
	/// </summary>
	[Fact]
	public void Ranges_AreSorted_DoNotOverlap_AndSetAsideTheRowsOfThePackages()
	{
		// Arrange
		IReadOnlyList<NetTillerLogEventRange> ranges = NetTillerLogEvents.Ranges;

		// Act and Assert
		Assert.Empty(LogEventRangeValidator.Validate(ranges));

		NetTillerLogEventRange firstRow = Assert.Single(ranges, static range => range.First == 1100);
		NetTillerLogEventRange secondRow = Assert.Single(ranges, static range => range.First == 1200);
		Assert.Equal((1199, LogEventOwner.Plugin), (firstRow.Last, firstRow.Owner));
		Assert.Equal((1299, LogEventOwner.Plugin), (secondRow.Last, secondRow.Owner));
		Assert.Contains(ranges, static range => range.First == 2000 && range.Last == 2999 && range.Owner == LogEventOwner.Core);
		Assert.Contains(ranges, static range => range.First == 3000 && range.Last == 3999 && range.Owner == LogEventOwner.Core);
	}

	/// <summary>
	/// Verifies that the rows that are set aside for packages name no protocol and no package: the area and the holder of every such row are neutral text, so a package takes its block through its own reservation and this assembly keeps no knowledge of what a package carries.
	/// </summary>
	[Fact]
	public void RowsOfThePackages_NameNoProtocolAndNoPackage()
	{
		// Arrange
		string[] forbiddenWords = ["ssh", "telnet", "netconf", "restconf", "snmp", "gnmi", "scp", "sftp", "nettiller"];

		// Act
		List<NetTillerLogEventRange> rows = [.. NetTillerLogEvents.Ranges.Where(static range => range.Owner == LogEventOwner.Plugin)];

		// Assert
		foreach (NetTillerLogEventRange row in rows)
		{
			foreach (string word in forbiddenWords)
			{
				Assert.DoesNotContain(word, row.Area, StringComparison.OrdinalIgnoreCase);
				Assert.DoesNotContain(word, row.Holder, StringComparison.OrdinalIgnoreCase);
			}
		}
	}

	/// <summary>
	/// Verifies that the rows that named a transport, a management protocol or a family of protocols hold the one neutral phrase that says the block is free for a package, at the same ids as before.
	/// </summary>
	[Fact]
	public void RowsOfThePackages_ThatOnceNamedAProtocol_AreReservedForPackages_AtTheSameIds()
	{
		// Arrange
		(int First, int Last)[] extents = [(1100, 1199), (1200, 1299), (1300, 1999), (7000, 7999), (12000, 12999)];

		// Act
		List<NetTillerLogEventRange> rows = [.. extents.Select(extent => Assert.Single(NetTillerLogEvents.Ranges, range => range.First == extent.First && range.Last == extent.Last))];

		// Assert
		Assert.All(rows, static row => Assert.Equal(("reserved for packages", LogEventOwner.Plugin), (row.Holder, row.Owner)));
	}

	/// <summary>
	/// Verifies that the block from 10000 to 10999 is named for the feature model and belongs to this assembly.
	/// </summary>
	[Fact]
	public void Ranges_NameTheFeaturesBlock_AndItBelongsToThisAssembly()
	{
		// Arrange
		NetTillerLogEventRange block = Assert.Single(NetTillerLogEvents.Ranges, static range => range.First == 10000);

		// Assert
		Assert.Equal((10999, LogEventOwner.Core), (block.Last, block.Owner));
		Assert.StartsWith("Features", block.Area, StringComparison.Ordinal);
		Assert.DoesNotContain("Plugin", block.Area, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the id of the log message of a call to a gate or to a guard that did not answer within its time bound is pinned: inside the governance block, next to the ids that are already there, with a name of its own and at Warning.
	/// </summary>
	[Fact]
	public void TheGovernanceCallTimeout_HasItsPinnedId_InsideTheGovernanceBlock()
	{
		// Arrange
		NetTillerLogEventRange block = Assert.Single(NetTillerLogEvents.Ranges, static range => range.First == 11000);
		LogMessage message = Assert.Single(Messages(), static message => message.EventId == 11020);

		// Assert
		Assert.Equal(11020, NetTillerLogEvents.Governance.CALL_TIMED_OUT);
		Assert.InRange(NetTillerLogEvents.Governance.CALL_TIMED_OUT, block.First, block.Last);
		Assert.Equal(LogEventOwner.Core, block.Owner);
		Assert.Equal("GovernanceCallTimedOut", message.EventName);
		Assert.Equal(LogLevel.Warning, message.Level);
		Assert.Contains("11020", block.Holder, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the ids the registry names are the ids the messages use: a constant of the registry is used by exactly one message.
	/// </summary>
	[Fact]
	public void RegistryConstants_AreUsedByExactlyOneMessageEach()
	{
		// Arrange
		List<LogMessage> messages = Messages();
		List<int> constants =
		[
			.. typeof(NetTillerLogEvents).GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public)
				.SelectMany(static type => type.GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public))
				.Where(static field => field is { IsLiteral: true } && field.FieldType == typeof(int))
				.Select(static field => (int)field.GetRawConstantValue()!),
		];

		// Act and Assert
		Assert.NotEmpty(constants);
		Assert.All(constants, id => Assert.Single(messages, message => message.EventId == id));
	}

	/// <summary>
	/// Verifies that the blocks of the registry are the ones that are pinned, in order: the first id, the last id and the owner of every block, so a block cannot move, shrink, grow or change hands without this table changing.
	/// </summary>
	[Fact]
	public void Ranges_ArePinned_ByFirstId_LastId_AndOwner()
	{
		// Arrange
		(int First, int Last, LogEventOwner Owner)[] actual = [.. NetTillerLogEvents.Ranges.Select(static range => (range.First, range.Last, range.Owner))];

		// Assert
		Assert.Equal(_pinnedRanges, actual);
	}

	/// <summary>
	/// Verifies that every event id that exists is still the id that the table pins, so a dashboard or an alert rule that filters on an id keeps working.
	/// </summary>
	[Fact]
	public void EventIds_OfTheRegistry_AreUnchanged()
	{
		// Arrange
		Dictionary<string, int> actual = new(StringComparer.Ordinal);
		foreach (Type type in typeof(NetTillerLogEvents).GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public))
		{
			foreach (FieldInfo field in type.GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).Where(static field => field is { IsLiteral: true } && field.FieldType == typeof(int)))
			{
				actual[type.Name + "." + field.Name] = (int)field.GetRawConstantValue()!;
			}
		}

		// Act and Assert
		Assert.All(_pinnedEventIds, pinned => Assert.Equal(pinned.Value, actual.GetValueOrDefault(pinned.Key, -1)));
	}

	/// <summary>
	/// Verifies that the retired id 1002 (the connect retry message, which moved to the block of the resilience package) is held by no constant of the registry and by no log message of this assembly, so the id is never reused
	/// for another event while a dashboard or an alert rule may still filter on it.
	/// </summary>
	[Fact]
	public void TheRetiredEventId_1002_IsUsedByNoConstantAndNoLogMessage()
	{
		// Arrange
		const int retired = 1002;
		List<string> constants =
		[
			.. typeof(NetTillerLogEvents).GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public)
				.SelectMany(static type => type.GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public), static (type, field) => (type, field))
				.Where(static pair => pair.field is { IsLiteral: true } && pair.field.FieldType == typeof(int) && (int)pair.field.GetRawConstantValue()! == retired)
				.Select(static pair => pair.type.Name + "." + pair.field.Name),
		];

		// Act
		List<string> messages = [.. Messages().Where(static message => message.EventId == retired).Select(static message => message.Name)];

		// Assert
		Assert.Empty(constants);
		Assert.Empty(messages);
		Assert.Contains(NetTillerLogEvents.Ranges, static range => range.Owner == LogEventOwner.Core && range.First <= retired && retired <= range.Last);
	}

	/// <summary>
	/// Verifies that no block of the registry reaches the region of the packages, so a package block from that region can never meet a block of this assembly or a block that is set aside for a plugin.
	/// </summary>
	[Fact]
	public void TheBlocksOfTheRegistry_LieBelowTheRegionOfThePackages()
	{
		// Assert
		Assert.All(NetTillerLogEvents.Ranges, static range => Assert.True(range.Last < PACKAGE_REGION_FIRST, $"The block '{range.Area}' reaches {range.Last}, which is in the region of the packages."));
	}
}
