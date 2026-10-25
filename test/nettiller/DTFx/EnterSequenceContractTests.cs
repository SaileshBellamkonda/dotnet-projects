// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Orchestrations;
using GoldBull.NetTiller.DTFx.Planning;

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Tests of the Enter sequence in the contracts: that it is part of the value of a target, that the override of a connection and the target are validated with a fixed text that never repeats the value, and that a target
/// carries its sequence to the connection override of every request it makes.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EnterSequenceContractTests
{
	private const string REQUIREMENT = "Enter sequence must be CR, LF, CRLF, or one or two carriage return or line feed characters.";

	private const string REFUSED_VALUE = "zz-never-repeated";

	private static DeviceTargetV2 Target(string? enterSequence = null) => new("sw01", "10.0.0.1", 22, "cisco_ios", "campus", "hq", "edge") { EnterSequence = enterSequence };

	/// <summary>
	/// Verifies that the sequence takes part in the equality and the hash code of a target, and that it is none by default.
	/// </summary>
	[Fact]
	public void DeviceTargetV2_EnterSequence_TakesPartInTheValue()
	{
		// Assert
		Assert.Null(Target().EnterSequence);
		Assert.Equal(Target("CR"), Target("CR"));
		Assert.Equal(Target("CR").GetHashCode(), Target("CR").GetHashCode());
		Assert.NotEqual(Target("CR"), Target("LF"));
		Assert.NotEqual(Target("CR"), Target());
	}

	/// <summary>
	/// Verifies that the connection override of a request carries the sequence of the target, and none when the target has none.
	/// </summary>
	[Fact]
	public void ToConnection_CarriesTheEnterSequenceOfTheTarget()
	{
		// Act
		DeviceConnectionOverrideV2 with = NetTillerOrchestrationSupport.ToConnection(Target("CRLF"));
		DeviceConnectionOverrideV2 without = NetTillerOrchestrationSupport.ToConnection(Target());

		// Assert
		Assert.Equal("CRLF", with.EnterSequence);
		Assert.Equal("10.0.0.1", with.Host);
		Assert.Null(without.EnterSequence);
	}

	/// <summary>
	/// Verifies that the names, in any case and with white space around them, and one or two carriage returns and line feeds are valid, in the check of the text and in the validation of a request.
	/// </summary>
	/// <param name="value">The Enter sequence.</param>
	[Theory]
	[InlineData("CR")]
	[InlineData("lf")]
	[InlineData(" CrLf ")]
	[InlineData("\r")]
	[InlineData("\n")]
	[InlineData("\r\n")]
	[InlineData("\n\r")]
	public void EnterSequence_WithAValidValue_ReportsNoProblem(string value)
	{
		// Arrange
		DeviceConnectionOverrideV2 connection = new() { EnterSequence = value };

		// Act and assert
		Assert.True(DeviceRequestValidation.IsEnterSequence(value));
		Assert.Empty(DeviceRequestValidation.ValidateConnection(connection));
		Assert.Empty(DeviceRequestValidation.ValidateCommandRequest(new DeviceCommandRequestV2("show version", connection)));
		Assert.Null(FleetInputValidation.ValidateTarget(Target(value)));
	}

	/// <summary>
	/// Verifies that a value that is not valid is reported with a fixed text in the validation of a connection override and of a target, and that the text never holds the value.
	/// </summary>
	/// <param name="value">The Enter sequence.</param>
	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("\r\n\r")]
	[InlineData("\\r")]
	[InlineData("LFCR")]
	[InlineData("CR LF")]
	[InlineData(REFUSED_VALUE)]
	public void EnterSequence_WithAnInvalidValue_IsReportedWithAFixedText(string value)
	{
		// Act
		IReadOnlyList<string> overrideProblems = DeviceRequestValidation.ValidateConnection(new DeviceConnectionOverrideV2 { EnterSequence = value });
		string? targetProblem = FleetInputValidation.ValidateTarget(Target(value));

		// Assert
		Assert.False(DeviceRequestValidation.IsEnterSequence(value));
		Assert.Equal("The overridden " + REQUIREMENT, Assert.Single(overrideProblems));
		Assert.Equal("The target " + REQUIREMENT, targetProblem);
		Assert.DoesNotContain(REFUSED_VALUE, overrideProblems[0] + targetProblem, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a value that is missing is no problem, so existing payloads stay valid.
	/// </summary>
	[Fact]
	public void EnterSequence_WhenMissing_ReportsNoProblem()
	{
		// Assert
		Assert.False(DeviceRequestValidation.IsEnterSequence(null));
		Assert.Empty(DeviceRequestValidation.ValidateConnection(new DeviceConnectionOverrideV2()));
		Assert.Null(FleetInputValidation.ValidateTarget(Target()));
	}
}
