// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// Tests of <see cref="DeviceInventoryEntry.EnterSequence"/>: how an entry carries it to the target, how it takes part in the value of the entry, and that the inventory sources of the core read it as an optional member.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceInventoryEntryEnterSequenceTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceInventoryEntry Entry(string? enterSequence) => new() { Name = "edge-1", Host = "10.0.0.1", EnterSequence = enterSequence };

	/// <summary>
	/// Verifies that the target of an entry carries the sequence as characters, whether the entry holds characters or a name, and none when the entry has none.
	/// </summary>
	/// <param name="value">The sequence of the entry.</param>
	/// <param name="expected">The sequence of the target.</param>
	[Theory]
	[InlineData(null, null)]
	[InlineData("\r", "\r")]
	[InlineData("CR", "\r")]
	[InlineData("crlf", "\r\n")]
	public void ToTarget_CarriesTheSequence(string? value, string? expected)
	{
		// Act
		DeviceTarget target = Entry(value).ToTarget();

		// Assert
		Assert.Equal(expected, target.EnterSequence);
		Assert.Equal("10.0.0.1", target.Host);
	}

	/// <summary>
	/// Verifies that an entry whose sequence is not valid is not convertible, and that the conversion refuses it.
	/// </summary>
	[Fact]
	public void ToTarget_WithAnInvalidSequence_IsRefused()
	{
		// Arrange
		DeviceInventoryEntry entry = Entry("zz-secret");

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(entry.ToTarget);

		// Assert
		Assert.DoesNotContain("zz-secret", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the sequence takes part in equality and in the hash code.
	/// </summary>
	[Fact]
	public void Equality_ComparesTheSequence()
	{
		// Assert
		Assert.Equal(Entry("CR"), Entry("CR"));
		Assert.Equal(Entry("CR").GetHashCode(), Entry("CR").GetHashCode());
		Assert.NotEqual(Entry("CR"), Entry("LF"));
		Assert.NotEqual(Entry(null), Entry("CR"));
	}

	/// <summary>
	/// Verifies that the configuration source reads the member, ignoring the case of its name, and refuses an entry whose sequence is not valid with the fixed text of an invalid entry.
	/// </summary>
	[Fact]
	public async Task ConfigurationSource_ReadsTheMember()
	{
		// Arrange
		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
		{
			["Inventory:0:Name"] = "edge-1",
			["Inventory:0:Host"] = "10.0.0.1",
			["Inventory:0:enterSequence"] = "CRLF",
			["Inventory:1:Name"] = "edge-2",
			["Inventory:1:Host"] = "10.0.0.2",
		}).Build();
		ConfigurationDeviceInventorySource source = new(configuration, new DeviceInventoryConfigurationOptions { SectionPath = "Inventory" });
		List<DeviceInventoryEntry> entries = [];

		// Act
		await foreach (DeviceInventoryEntry entry in source.ListAsync(Ct))
		{
			entries.Add(entry);
		}

		// Assert
		Assert.Equal("CRLF", entries[0].EnterSequence);
		Assert.Equal("\r\n", entries[0].ToTarget().EnterSequence);
		Assert.Null(entries[1].EnterSequence);
	}

	/// <summary>
	/// Verifies that the configuration source refuses an invalid sequence like any other invalid entry.
	/// </summary>
	[Fact]
	public async Task ConfigurationSource_WithAnInvalidSequence_IsRefused()
	{
		// Arrange
		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
		{
			["Inventory:0:Name"] = "edge-1",
			["Inventory:0:Host"] = "10.0.0.1",
			["Inventory:0:EnterSequence"] = "zz-secret",
		}).Build();
		ConfigurationDeviceInventorySource source = new(configuration, new DeviceInventoryConfigurationOptions { SectionPath = "Inventory" });

		// Act
		InvalidDataException failure = await Assert.ThrowsAsync<InvalidDataException>(async () =>
		{
			await foreach (DeviceInventoryEntry entry in source.ListAsync(Ct))
			{
				_ = entry;
			}
		});

		// Assert
		Assert.Equal(FileDeviceInventorySource.ENTRY_INVALID_MESSAGE, failure.Message);
		Assert.DoesNotContain("zz-secret", failure.Message, StringComparison.Ordinal);
	}
}
