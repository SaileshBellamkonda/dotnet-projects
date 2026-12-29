// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>Tests of the mapping of <c>rpc-error</c> to the failures of the library (RFC 6241 appendix A).</summary>
public sealed class NetConfErrorMapperTests
{
	private static NetConfRpcError Error(string tag, NetConfErrorSeverity severity = NetConfErrorSeverity.Error) => new() { Tag = tag, Severity = severity, Message = "device-text-canary", Path = "/path-canary" };

	/// <summary>Every tag of the appendix, and an unknown one.</summary>
	/// <param name="tag">The tag.</param>
	/// <param name="failure">The type of the failure.</param>
	/// <param name="retriable">Whether it may be tried again.</param>
	/// <param name="impact">What it says of the device.</param>
	[Theory]
	[InlineData("in-use", typeof(DeviceBusyException), true, DeviceStateImpact.None)]
	[InlineData("lock-denied", typeof(DeviceBusyException), true, DeviceStateImpact.None)]
	[InlineData("resource-denied", typeof(DeviceBusyException), true, DeviceStateImpact.None)]
	[InlineData("access-denied", typeof(DeviceAuthorizationException), false, DeviceStateImpact.None)]
	[InlineData("operation-not-supported", typeof(DeviceUnsupportedException), false, DeviceStateImpact.None)]
	[InlineData("invalid-value", typeof(DeviceConfigException), false, DeviceStateImpact.None)]
	[InlineData("bad-element", typeof(DeviceConfigException), false, DeviceStateImpact.None)]
	[InlineData("unknown-element", typeof(DeviceConfigException), false, DeviceStateImpact.None)]
	[InlineData("unknown-namespace", typeof(DeviceConfigException), false, DeviceStateImpact.None)]
	[InlineData("bad-attribute", typeof(DeviceConfigException), false, DeviceStateImpact.None)]
	[InlineData("unknown-attribute", typeof(DeviceConfigException), false, DeviceStateImpact.None)]
	[InlineData("missing-attribute", typeof(DeviceConfigException), false, DeviceStateImpact.None)]
	[InlineData("missing-element", typeof(DeviceConfigException), false, DeviceStateImpact.None)]
	[InlineData("data-exists", typeof(DeviceConfigException), false, DeviceStateImpact.None)]
	[InlineData("data-missing", typeof(DeviceConfigException), false, DeviceStateImpact.None)]
	[InlineData("operation-failed", typeof(DeviceConfigException), false, DeviceStateImpact.None)]
	[InlineData("malformed-message", typeof(DeviceConfigException), false, DeviceStateImpact.None)]
	[InlineData("too-big", typeof(DeviceOutputLimitExceededException), false, DeviceStateImpact.None)]
	[InlineData("rollback-failed", typeof(DeviceCommitOutcomeUnknownException), false, DeviceStateImpact.Unknown)]
	[InlineData("partial-operation", typeof(DeviceCommitOutcomeUnknownException), false, DeviceStateImpact.Unknown)]
	[InlineData("tag-canary", typeof(DeviceProtocolException), false, DeviceStateImpact.None)]
	public void Map_EachTag(string tag, Type failure, bool retriable, DeviceStateImpact impact)
	{
		NetTillerException mapped = NetConfErrorMapper.Map([Error(tag)], "read");

		Assert.IsType(failure, mapped);
		Assert.Equal((retriable, impact), (mapped.IsRetriable, mapped.DeviceStateImpact));
		Assert.DoesNotContain("canary", mapped.Message, StringComparison.Ordinal);
		Assert.Equal(tag, Assert.Single(mapped.GetNetConfErrors()).Tag);
	}

	/// <summary>Several errors: the most severe kind; the message holds at most eight tags.</summary>
	/// <param name="first">A tag.</param>
	/// <param name="second">Another tag.</param>
	/// <param name="failure">The type of the failure.</param>
	[Theory]
	[InlineData("invalid-value", "rollback-failed", typeof(DeviceCommitOutcomeUnknownException))]
	[InlineData("in-use", "access-denied", typeof(DeviceAuthorizationException))]
	[InlineData("invalid-value", "in-use", typeof(DeviceBusyException))]
	[InlineData("operation-not-supported", "data-missing", typeof(DeviceConfigException))]
	public void Map_SeveralErrors(string first, string second, Type failure)
	{
		Assert.IsType(failure, NetConfErrorMapper.Map([Error(first), Error(second)], "read"));
		Assert.IsType(failure, NetConfErrorMapper.Map([Error(second), Error(first)], "read"));
		Assert.Equal(8, NetConfErrorMapper.Map([.. Enumerable.Repeat(Error("in-use"), 20)], "read").Message.Split("in-use").Length - 1);
	}

	/// <summary>A warning does not decide the kind.</summary>
	[Fact]
	public void Map_IgnoresTheKindOfAWarning() =>
		Assert.IsType<DeviceBusyException>(NetConfErrorMapper.Map([Error("rollback-failed", NetConfErrorSeverity.Warning), Error("in-use")], "read"));

	/// <summary>A refusal of an operation that may have applied a part says that the state is unknown.</summary>
	[Fact]
	public void Map_OfAnOperationThatMayHaveApplied()
	{
		NetTillerException mapped = NetConfErrorMapper.Map([Error("invalid-value")], "change", mayHaveApplied: true);

		Assert.Equal((false, DeviceStateImpact.Unknown), (mapped.IsRetriable, mapped.DeviceStateImpact));
	}

	/// <summary>The session id of a lock owner is a number on the failure and not in its message.</summary>
	[Fact]
	public void TheLockOwner_IsKeptAsANumber()
	{
		NetTillerException mapped = NetConfErrorMapper.Map([Error("lock-denied") with { LockOwner = 454 }], "lock");

		Assert.Equal(454u, mapped.GetNetConfLockOwner());
		Assert.DoesNotContain("454", mapped.Message, StringComparison.Ordinal);
		Assert.Null(new DeviceBusyException("other").GetNetConfLockOwner());
	}
}
