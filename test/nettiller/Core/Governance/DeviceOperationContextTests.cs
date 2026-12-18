// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of <see cref="DeviceOperationContext"/>: what a filter may know about an operation, and that it never prints the device.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceOperationContextTests
{
	private static DeviceOperationContext Create(DeviceOperationKind kind = DeviceOperationKind.SendCommand) =>
		new(kind, "sw01.example.test", 22, "linux", "sw01.example.test:22", deviceKey: "cmdb-1", credentialDomain: "lab", transportName: "ssh", commandCount: 3);

	/// <summary>
	/// Verifies that the context reports what it was created with.
	/// </summary>
	[Fact]
	public void Constructor_KeepsTheValuesItWasGiven()
	{
		// Act
		DeviceOperationContext context = Create(DeviceOperationKind.SendConfig);

		// Assert
		Assert.Equal(DeviceOperationKind.SendConfig, context.Kind);
		Assert.Equal("sw01.example.test", context.Host);
		Assert.Equal(22, context.Port);
		Assert.Equal("linux", context.DeviceType);
		Assert.Equal("sw01.example.test:22", context.Identity);
		Assert.Equal("cmdb-1", context.DeviceKey);
		Assert.Equal("lab", context.CredentialDomain);
		Assert.Equal("ssh", context.TransportName);
		Assert.Equal(3, context.CommandCount);
	}

	/// <summary>
	/// Verifies that a context of the management kind is accepted, that the new members default to nothing, and that the dry-run flag is public.
	/// </summary>
	[Fact]
	public void ManagementKind_IsAccepted_AndTheNewMembersDefaultToNothing()
	{
		// Act
		DeviceOperationContext context = Create(DeviceOperationKind.Management);
		DeviceOperationContext dryRun = new(DeviceOperationKind.SendCommand, "sw01.example.test", 22, "linux", "sw01.example.test:22") { IsDryRun = true };

		// Assert
		Assert.Equal(DeviceOperationKind.Management, context.Kind);
		Assert.Null(context.OperationName);
		Assert.Equal(DeviceOperationAccess.Unspecified, context.Access);
		Assert.Null(context.Protocol);
		Assert.False(context.IsDryRun);
		Assert.True(dryRun.IsDryRun);
	}

	/// <summary>
	/// Verifies the grammar of the operation name and of the protocol: a value outside it is refused when it is set, and the message does not quote it.
	/// </summary>
	/// <param name="value">The value that is refused.</param>
	[Theory]
	[InlineData("")]
	[InlineData("Upper")]
	[InlineData("has space")]
	[InlineData("under_score")]
	public void OperationNameAndProtocol_OutsideTheirGrammar_AreRefused(string value)
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentException>(() => new DeviceOperationContext(DeviceOperationKind.Management, "h", 22, "linux", "h:22") { OperationName = value });
		ArgumentException protocol = Assert.ThrowsAny<ArgumentException>(() => new DeviceOperationContext(DeviceOperationKind.Management, "h", 22, "linux", "h:22") { Protocol = value });
		Assert.DoesNotContain("'" + value + "'", protocol.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a well-formed operation name is kept, including the longest one.
	/// </summary>
	[Fact]
	public void OperationName_InsideTheGrammar_IsKept()
	{
		// Act
		DeviceOperationContext context = new(DeviceOperationKind.Management, "h", 22, "linux", "h:22") { OperationName = new string('a', 64) };

		// Assert
		Assert.Equal(64, context.OperationName!.Length);
		_ = Assert.Throws<ArgumentException>(() => new DeviceOperationContext(DeviceOperationKind.Management, "h", 22, "linux", "h:22") { OperationName = new string('a', 65) });
	}

	/// <summary>
	/// Verifies that an operation without a name and without a protocol can say so: <see langword="null"/> is kept and checked against no grammar.
	/// </summary>
	[Fact]
	public void OperationNameAndProtocol_SetToNull_StayNull()
	{
		// Act
		DeviceOperationContext context = new(DeviceOperationKind.Management, "h", 22, "linux", "h:22") { OperationName = null, Protocol = null };

		// Assert
		Assert.Null(context.OperationName);
		Assert.Null(context.Protocol);
	}

	/// <summary>
	/// Verifies that the context carries the actor it was created with, the same instance, and that the text of the context does not print it.
	/// </summary>
	[Fact]
	public void Constructor_WithAnActor_KeepsIt_AndToStringDoesNotPrintIt()
	{
		// Arrange
		OperationActor actor = new("alice", ["operator"]);

		// Act
		DeviceOperationContext context = new(DeviceOperationKind.SendCommand, "sw01.example.test", 22, "linux", "sw01.example.test:22", actor: actor);

		// Assert
		Assert.Same(actor, context.Actor);
		Assert.DoesNotContain("alice", context.ToString(), StringComparison.Ordinal);
		Assert.Equal("DeviceOperationContext { SendCommand, linux }", context.ToString());
	}

	/// <summary>
	/// Verifies that a context made without an actor has none, as every context did before the actor existed.
	/// </summary>
	[Fact]
	public void Constructor_WithoutAnActor_HasNone()
	{
		// Act
		DeviceOperationContext context = Create();

		// Assert
		Assert.Null(context.Actor);
	}

	/// <summary>
	/// Verifies the defaults of the optional members.
	/// </summary>
	[Fact]
	public void Constructor_WithOnlyTheRequiredValues_HasNoKeyDomainOrTransportAndNoCommands()
	{
		// Act
		DeviceOperationContext context = new(DeviceOperationKind.TestConnection, "h", 22, "linux", "h:22");

		// Assert
		Assert.Null(context.DeviceKey);
		Assert.Null(context.CredentialDomain);
		Assert.Null(context.TransportName);
		Assert.Equal(0, context.CommandCount);
	}

	/// <summary>
	/// Verifies that the bag starts empty, is the same instance every time, and compares keys by ordinal comparison.
	/// </summary>
	[Fact]
	public void Items_StartEmptyAndKeepWhatIsStoredOrdinally()
	{
		// Arrange
		DeviceOperationContext context = Create();

		// Act
		Assert.Empty(context.Items);
		context.Items["audit.id"] = 7;

		// Assert
		Assert.Same(context.Items, context.Items);
		Assert.Equal(7, context.Items["audit.id"]);
		Assert.False(context.Items.ContainsKey("AUDIT.ID"));
	}

	/// <summary>
	/// Verifies that the text of the context names the operation and the device type and nothing that identifies the device.
	/// </summary>
	[Fact]
	public void ToString_NamesTheKindAndTheDeviceTypeOnly()
	{
		// Act
		string text = Create(DeviceOperationKind.GetConfig).ToString();

		// Assert
		Assert.Equal("DeviceOperationContext { GetConfig, linux }", text);
		Assert.DoesNotContain("sw01", text, StringComparison.Ordinal);
		Assert.DoesNotContain("cmdb-1", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a kind that is not defined is refused.
	/// </summary>
	[Fact]
	public void Constructor_WithAnUndefinedKind_Throws()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentOutOfRangeException>(static () => new DeviceOperationContext((DeviceOperationKind)99, "h", 22, "linux", "h:22"));
	}

	/// <summary>
	/// Verifies that every blank text, an out-of-range port and a negative command count are refused.
	/// </summary>
	[Fact]
	public void Constructor_WithInvalidValues_Throws()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentException>(static () => new DeviceOperationContext(DeviceOperationKind.SendCommand, " ", 22, "linux", "h:22"));
		_ = Assert.Throws<ArgumentNullException>(static () => new DeviceOperationContext(DeviceOperationKind.SendCommand, null!, 22, "linux", "h:22"));
		_ = Assert.Throws<ArgumentOutOfRangeException>(static () => new DeviceOperationContext(DeviceOperationKind.SendCommand, "h", 0, "linux", "h:0"));
		_ = Assert.Throws<ArgumentOutOfRangeException>(static () => new DeviceOperationContext(DeviceOperationKind.SendCommand, "h", 65536, "linux", "h:65536"));
		_ = Assert.Throws<ArgumentException>(static () => new DeviceOperationContext(DeviceOperationKind.SendCommand, "h", 22, "", "h:22"));
		_ = Assert.Throws<ArgumentException>(static () => new DeviceOperationContext(DeviceOperationKind.SendCommand, "h", 22, "linux", ""));
		_ = Assert.Throws<ArgumentOutOfRangeException>(static () => new DeviceOperationContext(DeviceOperationKind.SendCommand, "h", 22, "linux", "h:22", commandCount: -1));
	}

	/// <summary>
	/// Verifies that the ports at the ends of the range are accepted.
	/// </summary>
	/// <param name="port">A port at an end of the range.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(65535)]
	public void Constructor_WithAPortAtTheEndOfTheRange_Succeeds(int port)
	{
		// Act
		DeviceOperationContext context = new(DeviceOperationKind.SendCommand, "h", port, "linux", "h");

		// Assert
		Assert.Equal(port, context.Port);
	}
}
