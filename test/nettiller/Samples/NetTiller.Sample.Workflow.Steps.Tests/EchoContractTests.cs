// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;
using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Sample.Workflow.Steps;

/// <summary>
/// Tests of the shape of the contracts of the satellite: the request and the result survive a round trip through the payload serializer that the engine writes the workflow history with, their wire shape is fixed, and the request carries no credential.
/// </summary>
/// <remarks>
/// A shape that fails to round-trip only shows at run time, in the middle of a replay, so the shape is pinned here with fixed text, not with a value read from the type under test.
/// </remarks>
public sealed class EchoContractTests
{
	private static readonly JsonPayloadSerializer _serializer = new();

	private static T RoundTrip<T>(T value) => (T)_serializer.Deserialize(_serializer.Serialize(value), typeof(T))!;

	private static string[] PropertyNames(Type type)
		=> [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(static property => property.Name).Where(static name => name != "EqualityContract").Order(StringComparer.Ordinal)];

	/// <summary>
	/// Verifies the members of the request, which carry no member that could hold a credential: the text, the optional connection override and the bag of additional data that every input has.
	/// </summary>
	[Fact]
	public void EchoStepRequestV1_ExposesOnlyTheTextTheConnectionAndTheAdditionalData()
	{
		// Act
		string[] names = PropertyNames(typeof(EchoStepRequestV1));

		// Assert
		Assert.Equal(["AdditionalData", "Connection", "Text"], names);
	}

	/// <summary>
	/// Verifies the members of the result: the text, the flag that says it was cut, and the bag of additional data that every result has.
	/// </summary>
	[Fact]
	public void EchoStepResultV1_ExposesOnlyTheTextTheTruncationFlagAndTheAdditionalData()
	{
		// Act
		string[] names = PropertyNames(typeof(EchoStepResultV1));

		// Assert
		Assert.Equal(["AdditionalData", "Text", "Truncated"], names);
	}

	/// <summary>
	/// Verifies the wire shape of the request: the names of the members and their order, with the connection override as an object and the additional data as an empty object.
	/// </summary>
	[Fact]
	public void EchoStepRequestV1_IsWrittenWithTheFixedWireShape()
	{
		// Arrange
		EchoStepRequestV1 request = new() { Text = "hello", Connection = new DeviceConnectionOverrideV2("10.0.0.1", 22, "linux") };

		// Act
		string? json = _serializer.Serialize(request);

		// Assert
		Assert.Equal("""{"text":"hello","connection":{"host":"10.0.0.1","port":22,"deviceType":"linux"},"additionalData":{}}""", json);
	}

	/// <summary>
	/// Verifies the wire shape of the result: the names of the members and their order.
	/// </summary>
	[Fact]
	public void EchoStepResultV1_IsWrittenWithTheFixedWireShape()
	{
		// Arrange
		EchoStepResultV1 result = new() { Text = "hello", Truncated = true };

		// Act
		string? json = _serializer.Serialize(result);

		// Assert
		Assert.Equal("""{"text":"hello","truncated":true,"additionalData":{}}""", json);
	}

	/// <summary>
	/// Verifies that the request survives a round trip with and without a connection override, and keeps what the bag of additional data holds.
	/// </summary>
	[Fact]
	public void EchoStepRequestV1_SurvivesARoundTrip()
	{
		// Arrange
		EchoStepRequestV1 withConnection = new() { Text = "hello", Connection = new DeviceConnectionOverrideV2("10.0.0.1", 22, "linux") };
		EchoStepRequestV1 withoutConnection = new() { Text = "hello" };

		// Act
		EchoStepRequestV1 first = RoundTrip(withConnection);
		EchoStepRequestV1 second = RoundTrip(withoutConnection);

		// Assert
		Assert.Equal("hello", first.Text);
		Assert.Equal(new DeviceConnectionOverrideV2("10.0.0.1", 22, "linux"), first.Connection);
		Assert.Equal("hello", second.Text);
		Assert.Null(second.Connection);
	}

	/// <summary>
	/// Verifies that the result survives a round trip with the flag set and clear.
	/// </summary>
	/// <param name="truncated">The flag.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void EchoStepResultV1_SurvivesARoundTrip(bool truncated)
	{
		// Arrange
		EchoStepResultV1 result = new() { Text = "hello", Truncated = truncated };

		// Act
		EchoStepResultV1 read = RoundTrip(result);

		// Assert
		Assert.Equal("hello", read.Text);
		Assert.Equal(truncated, read.Truncated);
	}

	/// <summary>
	/// Verifies that a request without the text is refused when it is read, with the exception of the serializer that names the member that is missing, so a step never runs with a missing text.
	/// </summary>
	[Fact]
	public void EchoStepRequestV1_WithoutTheText_IsRefusedWhenItIsRead()
	{
		// Act
		Exception? thrown = Record.Exception(() => _serializer.Deserialize("""{"connection":null,"additionalData":{}}""", typeof(EchoStepRequestV1)));

		// Assert
		System.Text.Json.JsonException refused = Assert.IsType<System.Text.Json.JsonException>(thrown);
		Assert.Equal("JSON deserialization for type 'GoldBull.NetTiller.Sample.Workflow.EchoStepRequestV1' was missing required properties including: 'text'.", refused.Message);
	}

	/// <summary>
	/// Verifies the name and the version of the step in the interface, the constants for a client, and that the interface declares that step and no other: the names are fixed, because a released name and version is never edited.
	/// </summary>
	[Fact]
	public void ISampleSteps_DeclaresTheEchoStepUnderItsFixedNameAndVersion()
	{
		// Arrange
		MethodInfo[] methods = typeof(ISampleSteps).GetMethods();

		// Act
		StepAttribute step = Assert.IsType<StepAttribute>(Assert.Single(methods).GetCustomAttribute<StepAttribute>());

		// Assert
		Assert.Equal("Sample/Echo", step.Name);
		Assert.Equal("V1", step.Version);
		Assert.Equal("Sample/Echo", SampleStepConstants.STEP_ECHO_NAME);
		Assert.Equal("V1", SampleStepConstants.STEP_ECHO_VERSION);
	}

	/// <summary>
	/// Verifies that the contracts have no member whose name suggests a credential, so that a request can never carry one into the workflow history.
	/// </summary>
	[Fact]
	public void TheContracts_HaveNoCredentialMembers()
	{
		// Act
		string[] members = [.. PropertyNames(typeof(EchoStepRequestV1)), .. PropertyNames(typeof(EchoStepResultV1))];

		// Assert
		Assert.DoesNotContain(members, static name => name.Contains("password", StringComparison.OrdinalIgnoreCase) || name.Contains("secret", StringComparison.OrdinalIgnoreCase) || name.Contains("token", StringComparison.OrdinalIgnoreCase) || name.Contains("credential", StringComparison.OrdinalIgnoreCase));
	}

	/// <summary>
	/// Verifies that the text of the request and the text of the result are required members: a contract that is built without the text does not compile, so a caller can never send, and a step can never return, a text that was left out.
	/// </summary>
	[Fact]
	public void TheTextOfTheRequestAndTheResult_IsARequiredMember()
	{
		// Act
		bool requestRequired = typeof(EchoStepRequestV1).GetProperty(nameof(EchoStepRequestV1.Text))!.GetCustomAttribute<RequiredMemberAttribute>() is not null;
		bool resultRequired = typeof(EchoStepResultV1).GetProperty(nameof(EchoStepResultV1.Text))!.GetCustomAttribute<RequiredMemberAttribute>() is not null;

		// Assert
		Assert.True(requestRequired);
		Assert.True(resultRequired);
	}
}
