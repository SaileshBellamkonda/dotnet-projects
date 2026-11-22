// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Unit tests of the additive <c>CommitTimeout</c> property of the configuration push and commit requests: default, round trip
/// through the serializer the engine uses for workflow history, and compatibility of the positional contract.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommitTimeoutContractTests
{
	private static readonly JsonPayloadSerializer _serializer = new();

	private static T RoundTrip<T>(T value) => (T)_serializer.Deserialize(_serializer.Serialize(value), typeof(T))!;

	/// <summary>
	/// Verifies that both requests default to no commit timeout, so existing callers keep the driver default.
	/// </summary>
	[Fact]
	public void CommitTimeout_ByDefault_IsNullOnBothRequests()
	{
		// Act
		DeviceConfigRequestV2 push = new(["hostname r1"]);
		DeviceConfigCommitRequestV2 commit = new();

		// Assert
		Assert.Null(push.CommitTimeout);
		Assert.Null(commit.CommitTimeout);
		Assert.Null(RoundTrip(push).CommitTimeout);
		Assert.Null(RoundTrip(commit).CommitTimeout);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceConfigRequestV2.CommitTimeout"/> round-trips, including zero (no limit), next to the members it extends.
	/// </summary>
	/// <param name="seconds">The commit timeout in seconds.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(45)]
	[InlineData(600)]
	public void DeviceConfigRequestV2_WithCommitTimeout_RoundTrips(int seconds)
	{
		// Arrange
		DeviceConfigRequestV2 request = new(["interface Gi0/1", "description uplink"], new DeviceConnectionOverrideV2("fw1.example.net"))
		{
			Options = DeviceConfigOptions.CommitAfter,
			CommitComment = "change 4711",
			ReadTimeout = TimeSpan.FromSeconds(30),
			CommitTimeout = TimeSpan.FromSeconds(seconds),
		};

		// Act
		DeviceConfigRequestV2 result = RoundTrip(request);

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(seconds), result.CommitTimeout);
		Assert.Equal(request.CommitComment, result.CommitComment);
		Assert.Equal(request.ReadTimeout, result.ReadTimeout);
		Assert.Equal(request.Options, result.Options);
		Assert.Equal(request.Commands, result.Commands);
		Assert.Equal(request.Connection, result.Connection);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceConfigCommitRequestV2.CommitTimeout"/> round-trips next to the comment.
	/// </summary>
	[Fact]
	public void DeviceConfigCommitRequestV2_WithCommitTimeout_RoundTrips()
	{
		// Arrange
		DeviceConfigCommitRequestV2 request = new(new DeviceConnectionOverrideV2("fw1.example.net")) { Comment = "nightly", CommitTimeout = TimeSpan.FromMinutes(5) };

		// Act
		DeviceConfigCommitRequestV2 result = RoundTrip(request);

		// Assert
		Assert.Equal(TimeSpan.FromMinutes(5), result.CommitTimeout);
		Assert.Equal("nightly", result.Comment);
		Assert.Equal(request.Connection, result.Connection);
	}

	/// <summary>
	/// Verifies that the positional contract is unchanged: the new member is an init property, not a constructor parameter.
	/// </summary>
	[Fact]
	public void Requests_KeepTheirPositionalParameters()
	{
		// Act
		string[] pushParameters = [.. typeof(DeviceConfigRequestV2).GetConstructors().Single(static c => c.GetParameters().Length > 0 && c.GetParameters()[0].ParameterType == typeof(IReadOnlyList<string>)).GetParameters().Select(static p => p.Name!)];
		string[] commitParameters = [.. typeof(DeviceConfigCommitRequestV2).GetConstructors().Single(static c => c.GetParameters().Length > 0 && c.GetParameters()[0].ParameterType == typeof(DeviceConnectionOverrideV2)).GetParameters().Select(static p => p.Name!)];

		// Assert
		Assert.Equal(["Commands", "Connection"], pushParameters);
		Assert.Equal(["Connection"], commitParameters);
	}
}
