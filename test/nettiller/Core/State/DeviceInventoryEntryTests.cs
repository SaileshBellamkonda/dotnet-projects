// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// Tests of <see cref="DeviceInventoryEntry"/>: the conversion to a <see cref="DeviceTarget"/> with fixed-text refusals, the copy of the attribute map, and the value equality of the record.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceInventoryEntryTests
{
	private static DeviceInventoryEntry Entry() => new() { Name = "edge-1", Host = "10.0.0.1" };

	#region ToTarget

	/// <summary>
	/// Verifies that every field that a device target holds is carried over and that the credentials stay empty.
	/// </summary>
	[Fact]
	public void ToTarget_CarriesEveryFieldOfTheTarget()
	{
		// Arrange
		DeviceInventoryEntry entry = new()
		{
			Name = "edge-1",
			Host = "10.0.0.1",
			Port = 2222,
			DeviceType = "cisco_ios",
			CredentialDomain = "lab",
			DeviceKey = "cmdb-1",
			Attributes = new Dictionary<string, string> { ["site"] = "ams" },
		};

		// Act
		DeviceTarget target = entry.ToTarget();

		// Assert
		Assert.Equal(new DeviceTarget("10.0.0.1", 2222, "cisco_ios", "edge-1", null, "cmdb-1"), target);
		Assert.Null(target.Credentials);
	}

	/// <summary>
	/// Verifies that an entry with a name and a host only converts, leaving the optional fields of the target empty.
	/// </summary>
	[Fact]
	public void ToTarget_WithANameAndAHostOnly_LeavesTheOptionalFieldsEmpty()
	{
		// Act
		DeviceTarget target = Entry().ToTarget();

		// Assert
		Assert.Equal(new DeviceTarget("10.0.0.1", null, null, "edge-1"), target);
	}

	/// <summary>
	/// Verifies that the ends of the port range and a key of exactly the longest length convert.
	/// </summary>
	/// <param name="port">The port.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(65535)]
	public void ToTarget_AtTheEdgesOfThePortRange_Converts(int port)
	{
		// Act
		DeviceTarget target = (Entry() with { Port = port, DeviceKey = new string('k', 512) }).ToTarget();

		// Assert
		Assert.Equal(port, target.Port);
		Assert.Equal(512, target.DeviceKey!.Length);
	}

	/// <summary>
	/// Verifies that an entry that cannot be a device target is refused with one fixed text that does not quote a value.
	/// </summary>
	/// <param name="field">The field that is made bad.</param>
	/// <param name="value">The bad value.</param>
	[Theory]
	[InlineData("Name", "")]
	[InlineData("Name", "   ")]
	[InlineData("Name", "edge\n1")]
	[InlineData("Name", "edge\u20281")]
	[InlineData("Name", "edge\u20291")]
	[InlineData("Name", " edge")]
	[InlineData("Name", "edge ")]
	[InlineData("Host", "")]
	[InlineData("Host", " ")]
	[InlineData("Host", "10.0.0.1\r\nx")]
	[InlineData("Host", "10.0.0.1\u2028x")]
	[InlineData("Host", "10.0.0.1\u2029x")]
	[InlineData("Host", " 10.0.0.1")]
	[InlineData("Host", "10.0.0.1 ")]
	[InlineData("Port", "0")]
	[InlineData("Port", "-5")]
	[InlineData("Port", "65536")]
	[InlineData("DeviceType", " ")]
	[InlineData("DeviceType", "cisco\tios")]
	[InlineData("DeviceType", "cisco\u2028ios")]
	[InlineData("DeviceType", "cisco_ios ")]
	[InlineData("CredentialDomain", "")]
	[InlineData("CredentialDomain", "la\u0007b")]
	[InlineData("CredentialDomain", "la\u2029b")]
	[InlineData("CredentialDomain", " lab")]
	[InlineData("DeviceKey", " ")]
	[InlineData("DeviceKey", "key\u007f")]
	[InlineData("DeviceKey", "key\u2028x")]
	[InlineData("DeviceKey", " cmdb")]
	public void ToTarget_WithAFieldThatIsNotValid_ThrowsFixedText(string field, string value)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(field);
		ArgumentNullException.ThrowIfNull(value);
		DeviceInventoryEntry entry = field switch
		{
			"Name" => Entry() with { Name = value },
			"Host" => Entry() with { Host = value },
			"Port" => Entry() with { Port = int.Parse(value, CultureInfo.InvariantCulture) },
			"DeviceType" => Entry() with { DeviceType = value },
			"CredentialDomain" => Entry() with { CredentialDomain = value },
			_ => Entry() with { DeviceKey = value },
		};

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(entry.ToTarget);

		// Assert
		Assert.Equal(DeviceInventoryEntry.NOT_CONVERTIBLE_MESSAGE, failure.Message);
		Assert.DoesNotContain(value.Trim().Length == 0 ? "\0" : value.Trim(), failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a device key longer than the limit of a device target is refused.
	/// </summary>
	[Fact]
	public void ToTarget_WithADeviceKeyOverTheLimit_ThrowsFixedText()
	{
		// Arrange
		DeviceInventoryEntry entry = Entry() with { DeviceKey = new string('k', 513) };

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(entry.ToTarget);

		// Assert
		Assert.Equal(DeviceInventoryEntry.NOT_CONVERTIBLE_MESSAGE, failure.Message);
	}

	#endregion

	#region Attributes

	/// <summary>
	/// Verifies that an entry without attributes has an empty map, not a null one.
	/// </summary>
	[Fact]
	public void Attributes_ByDefault_AreEmpty()
	{
		// Assert
		Assert.Empty(Entry().Attributes);
	}

	/// <summary>
	/// Verifies that the map is copied when it is assigned, so the dictionary the creator keeps cannot change the entry, and that the copy is read-only and compares keys exactly.
	/// </summary>
	[Fact]
	public void Attributes_AreCopiedAndReadOnly()
	{
		// Arrange
		Dictionary<string, string> source = new() { ["site"] = "ams" };
		DeviceInventoryEntry entry = Entry() with { Attributes = source };

		// Act
		source["site"] = "changed";
		source["extra"] = "x";

		// Assert
		Assert.Equal("ams", entry.Attributes["site"]);
		Assert.Single(entry.Attributes);
		Assert.False(entry.Attributes.ContainsKey("SITE"));
		IDictionary<string, string> asDictionary = Assert.IsAssignableFrom<IDictionary<string, string>>(entry.Attributes);
		Assert.True(asDictionary.IsReadOnly);
	}

	/// <summary>
	/// Verifies that a null map is refused.
	/// </summary>
	[Fact]
	public void Attributes_AssignedNull_Throws()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => Entry() with { Attributes = null! });
	}

	#endregion

	#region Equality

	/// <summary>
	/// Verifies that two entries with the same fields and the same attributes are equal and hash alike, though they hold different map instances.
	/// </summary>
	[Fact]
	public void Equals_WithTheSameFieldsAndAttributes_IsTrue()
	{
		// Arrange
		DeviceInventoryEntry first = Entry() with { Port = 22, DeviceType = "linux", CredentialDomain = "lab", DeviceKey = "k", Attributes = new Dictionary<string, string> { ["a"] = "1", ["b"] = "2" } };
		DeviceInventoryEntry second = Entry() with { Port = 22, DeviceType = "linux", CredentialDomain = "lab", DeviceKey = "k", Attributes = new Dictionary<string, string> { ["b"] = "2", ["a"] = "1" } };

		// Assert
		Assert.Equal(first, second);
		Assert.True(first == second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
		Assert.True(first.Equals(first));
		Assert.False(first.Equals(null));
		Assert.False(first.Equals((object?)"edge-1"));
	}

	/// <summary>
	/// Verifies that entries that differ in a scalar field, in the value of an attribute, in the name of an attribute or in the number of attributes are not equal.
	/// </summary>
	[Fact]
	public void Equals_WithADifferentFieldOrAttribute_IsFalse()
	{
		// Arrange
		DeviceInventoryEntry baseline = Entry() with { Port = 22, DeviceType = "linux", CredentialDomain = "lab", DeviceKey = "k", Attributes = new Dictionary<string, string> { ["a"] = "1" } };

		// Assert
		Assert.NotEqual(baseline, baseline with { Name = "edge-2" });
		Assert.NotEqual(baseline, baseline with { Host = "10.0.0.2" });
		Assert.NotEqual(baseline, baseline with { Port = 23 });
		Assert.NotEqual(baseline, baseline with { DeviceType = "junos" });
		Assert.NotEqual(baseline, baseline with { CredentialDomain = "prod" });
		Assert.NotEqual(baseline, baseline with { DeviceKey = "other" });
		Assert.NotEqual(baseline, baseline with { Attributes = new Dictionary<string, string> { ["a"] = "2" } });
		Assert.NotEqual(baseline, baseline with { Attributes = new Dictionary<string, string> { ["z"] = "1" } });
		Assert.NotEqual(baseline, baseline with { Attributes = new Dictionary<string, string> { ["a"] = "1", ["b"] = "2" } });
	}

	#endregion
}
