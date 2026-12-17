// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;
using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of <see cref="PolicyContext"/>, the immutable description of a request that a command policy receives: it holds the members of the operation context that the client builds, without the bag of the filters, and
/// prints nothing but the kind and the device type.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PolicyContextTests
{
	/// <summary>
	/// Verifies that the context of a policy carries every member of the operation context it was made from: the kind, the resolved device, the identity, the device key, the credential domain, the transport and the number of commands.
	/// </summary>
	[Fact]
	public void From_CopiesEveryMemberOfTheOperationContext()
	{
		// Arrange
		DeviceOperationContext operation = new(DeviceOperationKind.SendConfig, "r1.example.com", 2222, "cisco_ios", "inventory-r1", deviceKey: "inventory-r1", credentialDomain: "lab", transportName: TestProtocols.SSH, commandCount: 3);

		// Act
		PolicyContext context = PolicyContext.From(operation);

		// Assert
		Assert.Equal(DeviceOperationKind.SendConfig, context.Kind);
		Assert.Equal("r1.example.com", context.Host);
		Assert.Equal(2222, context.Port);
		Assert.Equal("cisco_ios", context.DeviceType);
		Assert.Equal("inventory-r1", context.Identity);
		Assert.Equal("inventory-r1", context.DeviceKey);
		Assert.Equal("lab", context.CredentialDomain);
		Assert.Equal("ssh", context.TransportName);
		Assert.Equal(3, context.CommandCount);
	}

	/// <summary>
	/// Verifies that the context of a policy carries the operation name, the access and the protocol of the operation context.
	/// </summary>
	[Fact]
	public void From_CopiesTheOperationNameTheAccessAndTheProtocol()
	{
		// Arrange
		DeviceOperationContext operation = new(DeviceOperationKind.Management, "r1.example.com", 830, "linux", "r1.example.com:830")
		{
			OperationName = "interface.set-state",
			Access = DeviceOperationAccess.Control,
			Protocol = "message-protocol",
		};

		// Act
		PolicyContext context = PolicyContext.From(operation);

		// Assert
		Assert.Equal(DeviceOperationKind.Management, context.Kind);
		Assert.Equal("interface.set-state", context.OperationName);
		Assert.Equal(DeviceOperationAccess.Control, context.Access);
		Assert.Equal("message-protocol", context.Protocol);
		Assert.Equal(DeviceOperationAccess.Unspecified, PolicyContext.From(new DeviceOperationContext(DeviceOperationKind.SendCommand, "r1.example.com", 22, "linux", "r1.example.com:22")).Access);
	}

	/// <summary>
	/// Verifies that the context of a policy carries the actor of the operation context, the same instance, and that its text does not print the actor.
	/// </summary>
	[Fact]
	public void From_CarriesTheActor_AndToStringDoesNotPrintIt()
	{
		// Arrange
		OperationActor actor = new("alice", ["operator"]);
		DeviceOperationContext operation = new(DeviceOperationKind.SendCommand, "r1.example.com", 22, "linux", "r1.example.com:22", actor: actor);

		// Act
		PolicyContext context = PolicyContext.From(operation);

		// Assert
		Assert.Same(actor, context.Actor);
		Assert.DoesNotContain("alice", context.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a policy context cannot be made without an operation context, and that the refusal names the argument.
	/// </summary>
	[Fact]
	public void From_WithoutAnOperation_Throws() =>
		Assert.Equal("operation", Assert.Throws<ArgumentNullException>(static () => PolicyContext.From(null!)).ParamName);

	/// <summary>
	/// Verifies that the actor of a policy context is null when the operation context has none.
	/// </summary>
	[Fact]
	public void From_WithoutAnActor_HasNone()
	{
		// Act
		PolicyContext context = PolicyContext.From(new DeviceOperationContext(DeviceOperationKind.SendCommand, "r1.example.com", 22, "linux", "r1.example.com:22"));

		// Assert
		Assert.Null(context.Actor);
	}

	/// <summary>
	/// Verifies that the optional members of the operation context stay <see langword="null"/> in the context of a policy, and the count of commands stays zero.
	/// </summary>
	[Fact]
	public void From_WithOnlyTheRequiredMembers_LeavesTheOptionalOnesNull()
	{
		// Arrange
		DeviceOperationContext operation = new(DeviceOperationKind.GetConfig, "r1.example.com", 22, "linux", "r1.example.com:22");

		// Act
		PolicyContext context = PolicyContext.From(operation);

		// Assert
		Assert.Null(context.DeviceKey);
		Assert.Null(context.CredentialDomain);
		Assert.Null(context.TransportName);
		Assert.Equal(0, context.CommandCount);
	}

	/// <summary>
	/// Verifies that the context is a snapshot: a later change to the bag of the operation context does not reach it, and it has no bag of its own.
	/// </summary>
	[Fact]
	public void From_IsASnapshot_AndHasNoBag()
	{
		// Arrange
		DeviceOperationContext operation = new(DeviceOperationKind.SendCommand, "r1.example.com", 22, "linux", "r1.example.com:22");
		PolicyContext context = PolicyContext.From(operation);

		// Act
		operation.Items["state"] = "changed";

		// Assert
		Assert.Null(typeof(PolicyContext).GetProperty("Items"));
		Assert.Equal("linux", context.DeviceType);
	}

	/// <summary>
	/// Verifies that every public member of the context can be set only when the object is created, and that the type cannot be derived from.
	/// </summary>
	[Fact]
	public void PublicMembers_AreInitOnly_AndTheTypeIsSealed()
	{
		// Arrange
		PropertyInfo[] properties = typeof(PolicyContext).GetProperties(BindingFlags.Public | BindingFlags.Instance);

		// Act
		string[] mutable =
		[
			.. properties
				.Where(static property => property.SetMethod is { } setter && !setter.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit)))
				.Select(static property => property.Name),
		];

		// Assert
		Assert.NotEmpty(properties);
		Assert.Empty(mutable);
		Assert.True(typeof(PolicyContext).IsSealed);
	}

	/// <summary>
	/// Verifies that the context is a value: two contexts made from equal operation contexts are equal and have the same hash code, even when the actors are different instances of the same identity and roles, and a difference in
	/// any member makes them unequal.
	/// </summary>
	[Fact]
	public void Equals_WithTheSameMembers_IsTrue_AndAnyDifferenceBreaksIt()
	{
		// Arrange
		static DeviceOperationContext Operation(int commandCount, string identity = "r1.example.com:22") =>
			new(DeviceOperationKind.SendCommands, "r1.example.com", 22, "linux", identity, commandCount: commandCount, actor: new OperationActor("alice", ["operator"]));

		PolicyContext first = PolicyContext.From(Operation(2));
		PolicyContext second = PolicyContext.From(Operation(2));

		// Assert
		Assert.Equal(first, second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
		Assert.NotEqual(first, PolicyContext.From(Operation(3)));
		Assert.NotEqual(first, PolicyContext.From(Operation(2, identity: "inventory-r1")));
	}

	/// <summary>
	/// Verifies that a context can be derived with a <see langword="with"/> expression, which changes the members it names and leaves the original and the other members alone.
	/// </summary>
	[Fact]
	public void With_DerivesAContextWithOneMemberChanged_AndLeavesTheOriginalAlone()
	{
		// Arrange
		PolicyContext original = PolicyContexts.For(DeviceOperationKind.SendCommand);
		OperationActor bob = new("bob", ["auditor"]);

		// Act
		PolicyContext derived = original with { Kind = DeviceOperationKind.SendConfig, Actor = bob };

		// Assert
		Assert.Equal(DeviceOperationKind.SendCommand, original.Kind);
		Assert.Null(original.Actor);
		Assert.Equal(DeviceOperationKind.SendConfig, derived.Kind);
		Assert.Same(bob, derived.Actor);
		Assert.Equal(original.Host, derived.Host);
		Assert.Equal(original.Identity, derived.Identity);
		Assert.NotEqual(original, derived);
	}

	/// <summary>
	/// Verifies that the text of the context names the kind and the device type and nothing else, so that a log line cannot carry the host, the identity or the credential domain.
	/// </summary>
	[Fact]
	public void ToString_PrintsTheKindAndTheDeviceTypeOnly()
	{
		// Arrange
		PolicyContext context = PolicyContexts.For(DeviceOperationKind.SendCommands);

		// Act
		string text = context.ToString();

		// Assert
		Assert.Equal("PolicyContext { SendCommands, linux }", text);
		Assert.DoesNotContain(ClientRig.HOST, text, StringComparison.Ordinal);
	}
}
