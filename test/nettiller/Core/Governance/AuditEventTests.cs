// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of <see cref="AuditEvent"/>: it is data with init-only properties, it holds the fixed set of fields and no free text, so that "no secrets" holds by construction.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuditEventTests
{
	// The members that are strings: each is configuration or the target of the call (where the call went), the identifier of the actor (validated and bounded when the actor is created) or a reason code (bounded by its grammar),
	// never text that a device, an exception or a command supplied.
	private static readonly string[] _stringMembers = ["Actor", "CredentialDomain", "DeviceType", "Host", "Identity", "OperationName", "Protocol", "ReasonCode", "TransportName"];

	private static readonly Type[] _allowedTypes =
	[
		typeof(DateTimeOffset),
		typeof(DeviceOperationKind),
		typeof(string),
		typeof(int),
		typeof(long),
		typeof(bool),
		typeof(AuditOutcome),
		typeof(NetTillerFailureKind?),
		typeof(DeviceOperationAccess?),
		typeof(TimeSpan),
	];

	private static AuditEvent Sample() => new()
	{
		Timestamp = new DateTimeOffset(2026, 10, 31, 12, 0, 0, TimeSpan.Zero),
		Kind = DeviceOperationKind.SendCommand,
		Host = "device.example.com",
		Port = 22,
		DeviceType = "linux",
		Identity = "device.example.com:22",
		Outcome = AuditOutcome.Succeeded,
		Duration = TimeSpan.FromMilliseconds(250),
	};

	/// <summary>
	/// Verifies that the only members of the event that are strings are the nine named ones, which name the device and the way to it, the protocol and the operation (both bounded by a grammar), the actor and the reason code of a refusal: no member can carry a command, an output, a message or a secret.
	/// </summary>
	[Fact]
	public void StringMembers_AreTheFixedSet()
	{
		// Arrange
		PropertyInfo[] properties = typeof(AuditEvent).GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

		// Act
		string[] strings = [.. properties.Where(static property => property.PropertyType == typeof(string)).Select(static property => property.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(_stringMembers, strings);
	}

	/// <summary>
	/// Verifies that the three members that a later message protocol sets are optional, empty by default, and bounded: the protocol is a protocol key, the operation name is 1 to 64 lower-case letters, digits, dots or hyphens, so neither can carry free text.
	/// </summary>
	[Fact]
	public void ProtocolOperationNameAndAccess_AreOptionalAndBounded()
	{
		// Act
		AuditEvent empty = Sample();
		AuditEvent set = Sample() with { Protocol = "message-protocol", OperationName = "interface.set-state", Access = DeviceOperationAccess.Control };

		// Assert
		Assert.Null(empty.Protocol);
		Assert.Null(empty.OperationName);
		Assert.Null(empty.Access);
		Assert.Equal("message-protocol", set.Protocol);
		Assert.Equal("interface.set-state", set.OperationName);
		Assert.Equal(DeviceOperationAccess.Control, set.Access);
		_ = Assert.Throws<ArgumentException>(static () => Sample() with { Protocol = "Not A Key" });
		_ = Assert.Throws<ArgumentException>(static () => Sample() with { OperationName = "show version" });
		_ = Assert.Throws<ArgumentException>(static () => Sample() with { OperationName = new string('a', 65) });
	}

	/// <summary>
	/// Verifies that the numbers of the appended values are fixed: the management kind 9, the operation write kind 7 and the five access values.
	/// </summary>
	[Fact]
	public void TheAppendedValues_HaveTheirFixedNumbers()
	{
		// Assert
		Assert.Equal(9, (int)DeviceOperationKind.Management);
		Assert.Equal(7, (int)WriteKind.Operation);
		Assert.Equal(
			[(DeviceOperationAccess.Unspecified, 0), (DeviceOperationAccess.Read, 1), (DeviceOperationAccess.Write, 2), (DeviceOperationAccess.Control, 3), (DeviceOperationAccess.Subscribe, 4)],
			Enum.GetValues<DeviceOperationAccess>().Select(static access => (access, (int)access)));
	}

	/// <summary>
	/// Verifies that every public member of the event has a type from the closed list of the plain values (time, enumerations, numbers, the flag of a dry run and the seven strings): no object, exception, dictionary or collection.
	/// </summary>
	[Fact]
	public void EveryMember_HasAPlainType()
	{
		// Arrange
		PropertyInfo[] properties = typeof(AuditEvent).GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
		FieldInfo[] fields = typeof(AuditEvent).GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

		// Assert
		Assert.NotEmpty(properties);
		Assert.Empty(fields);
		Assert.All(properties, property => Assert.Contains(property.PropertyType, _allowedTypes));
	}

	/// <summary>
	/// Verifies that the event is not positional (a record with a constructor of its members would break its callers when a member is added): every property is init-only and there is no public constructor with parameters.
	/// </summary>
	[Fact]
	public void Properties_AreInitOnly_AndTheEventHasNoPositionalConstructor()
	{
		// Arrange
		PropertyInfo[] properties = typeof(AuditEvent).GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

		// Assert
		Assert.All(properties, property =>
		{
			Assert.NotNull(property.SetMethod);
			MethodInfo setter = property.SetMethod!;
			Assert.Contains(setter.ReturnParameter.GetRequiredCustomModifiers(), static modifier => modifier == typeof(IsExternalInit));
		});
		Assert.All(typeof(AuditEvent).GetConstructors(), static constructor => Assert.Empty(constructor.GetParameters()));
	}

	/// <summary>
	/// Verifies that the fields of the call are required where an event is meaningless without them, and optional where the call has no value (the domain, the transport, the classification of a success).
	/// </summary>
	[Fact]
	public void RequiredMembers_AreTheOnesEveryEventHas()
	{
		// Arrange
		string[] required =
		[
			.. typeof(AuditEvent).GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
				.Where(static property => property.GetCustomAttribute<RequiredMemberAttribute>() is not null)
				.Select(static property => property.Name)
				.Order(StringComparer.Ordinal),
		];

		// Assert
		Assert.Equal(["DeviceType", "Duration", "Host", "Identity", "Kind", "Outcome", "Port", "Timestamp"], required);
	}

	/// <summary>
	/// Verifies the defaults of the optional members and that the event is a value that compares by its members and can be copied with a changed member.
	/// </summary>
	[Fact]
	public void Event_HasDefaultsForTheOptionalMembers_AndIsAValue()
	{
		// Arrange
		AuditEvent first = Sample();
		AuditEvent second = Sample();

		// Act
		AuditEvent failed = first with { Outcome = AuditOutcome.Failed, FailureKind = NetTillerFailureKind.ConnectTimeout, CredentialDomain = "lab", TransportName = "ssh", CommandCount = 3 };

		// Assert
		Assert.Null(first.CredentialDomain);
		Assert.Null(first.TransportName);
		Assert.Null(first.FailureKind);
		Assert.Equal(0, first.CommandCount);
		Assert.Equal(first, second);
		Assert.NotEqual(first, failed);
		Assert.Equal(NetTillerFailureKind.ConnectTimeout, failed.FailureKind);
		Assert.Equal("lab", failed.CredentialDomain);
	}

	/// <summary>
	/// Verifies that the marker of a dry run is off by default and takes part in the equality of the event, so that the event of a plan is not equal to the event of a change that is otherwise the same.
	/// </summary>
	[Fact]
	public void IsDryRun_IsOffByDefault_AndTakesPartInTheEquality()
	{
		// Arrange
		AuditEvent real = Sample();

		// Act
		AuditEvent planned = real with { IsDryRun = true };

		// Assert
		Assert.False(real.IsDryRun);
		Assert.True(planned.IsDryRun);
		Assert.NotEqual(real, planned);
		Assert.Equal(real, planned with { IsDryRun = false });
	}

	/// <summary>
	/// Verifies that the outcome has the four values of the contract.
	/// </summary>
	[Fact]
	public void Outcome_HasTheFourValuesOfTheContract() =>
		Assert.Equal(["Succeeded", "Failed", "Denied", "Started"], Enum.GetNames<AuditOutcome>());
}
