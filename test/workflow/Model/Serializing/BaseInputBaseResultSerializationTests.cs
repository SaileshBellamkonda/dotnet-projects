// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Serializing;

/// <summary>
/// Proves the <c>AdditionalData</c> bag of <see cref="BaseInput"/> and <see cref="BaseResult"/> survives a round trip through <see cref="JsonPayloadSerializer"/> as a nested
/// <c>additionalData</c> object, is never <see langword="null"/> after a read, and that members the type does not map are ignored rather than captured.
/// </summary>
/// <remarks>
/// <strong>This lives against the real serializer on purpose.</strong> A get-only dictionary property is skipped by System.Text.Json on read, and
/// <see cref="JsonObjectCreationHandling.Populate"/> throws on a type with a parameterized constructor (the positional records the step DTOs are), so the bag has an <see langword="init"/>
/// accessor. The step that wrote a result and the workflow that reads it are separate serializations, so a bag that is lost on read is lost between them, and nothing throws when that happens.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BaseInputBaseResultSerializationTests
{
	private static readonly JsonPayloadSerializer _serializer = new();

	private sealed record SampleInput(string Name) : BaseInput;

	private sealed record SampleResult(string Name) : BaseResult;

	private static T Read<T>(string json) => (T)_serializer.Deserialize(json, typeof(T))!;

	private static string Write<T>(T value) => _serializer.Serialize(value)!;

	[Fact]
	public void Deserialize_ResultWithAPopulatedBag_RestoresTheBag()
	{
		// Arrange
		SampleResult original = new("run");
		original.AdditionalData["warning"] = "slow product";
		original.AdditionalData["attempts"] = 2;
		original.AdditionalData["succeeded"] = true;

		// Act
		SampleResult roundTripped = Read<SampleResult>(Write(original));

		// Assert
		Assert.Equal(3, roundTripped.AdditionalData.Count);
		Assert.Equal("slow product", Assert.IsType<JsonElement>(roundTripped.AdditionalData["warning"]).GetString());
		Assert.Equal(2, Assert.IsType<JsonElement>(roundTripped.AdditionalData["attempts"]).GetInt32());
		Assert.True(Assert.IsType<JsonElement>(roundTripped.AdditionalData["succeeded"]).GetBoolean());
		Assert.Equal("run", roundTripped.Name);
	}

	[Fact]
	public void Deserialize_InputWithAPopulatedBag_RestoresTheBag()
	{
		// Arrange
		SampleInput original = new("run");
		original.AdditionalData["feature"] = "on";
		original.AdditionalData["limits"] = new Dictionary<string, int> { ["max"] = 5 };

		// Act
		SampleInput roundTripped = Read<SampleInput>(Write(original));

		// Assert
		Assert.Equal(2, roundTripped.AdditionalData.Count);
		Assert.Equal("on", Assert.IsType<JsonElement>(roundTripped.AdditionalData["feature"]).GetString());
		Assert.Equal(5, Assert.IsType<JsonElement>(roundTripped.AdditionalData["limits"]).GetProperty("max").GetInt32());
		Assert.Equal("run", roundTripped.Name);
	}

	[Fact]
	public void Serialize_ABagThatWasReadBack_WritesTheSameTextAgain()
	{
		// Arrange
		SampleResult original = new("run");
		original.AdditionalData["warning"] = "slow product";
		original.AdditionalData["attempts"] = 2;
		original.AdditionalData["detail"] = new Dictionary<string, object> { ["items"] = new[] { 1, 2, 3 } };
		string first = Write(original);

		// Act
		string second = Write(Read<SampleResult>(first));

		// Assert
		Assert.Equal(first, second);
	}

	[Fact]
	public void Serialize_AnEmptyBag_WritesAnEmptyNestedObject()
	{
		// Act + Assert -- byte-identical to what the get-only property wrote before it was made to round-trip, so the frozen wire contract and its goldens are unchanged.
		Assert.Equal("""{"name":"run","additionalData":{}}""", Write(new SampleResult("run")));
		Assert.Equal("""{"name":"run","additionalData":{}}""", Write(new SampleInput("run")));
	}

	[Fact]
	public void Deserialize_AdditionalDataNull_LeavesAnEmptyBagAndDoesNotThrow()
	{
		// Act
		SampleResult result = Read<SampleResult>("""{"name":"run","additionalData":null}""");
		SampleInput input = Read<SampleInput>("""{"name":"run","additionalData":null}""");

		// Assert
		Assert.NotNull(result.AdditionalData);
		Assert.Empty(result.AdditionalData);
		Assert.NotNull(input.AdditionalData);
		Assert.Empty(input.AdditionalData);
	}

	[Fact]
	public void AdditionalData_SetToNull_GivesAnEmptyBag()
	{
		// Act
		SampleResult result = new("run") { AdditionalData = null! };
		SampleInput input = new("run") { AdditionalData = null! };

		// Assert
		Assert.NotNull(result.AdditionalData);
		Assert.Empty(result.AdditionalData);
		Assert.NotNull(input.AdditionalData);
		Assert.Empty(input.AdditionalData);
	}

	[Fact]
	public void Deserialize_WithoutTheMember_LeavesAnEmptyBag()
	{
		// Act
		SampleResult result = Read<SampleResult>("""{"name":"run"}""");
		SampleInput input = Read<SampleInput>("""{"name":"run"}""");

		// Assert
		Assert.NotNull(result.AdditionalData);
		Assert.Empty(result.AdditionalData);
		Assert.NotNull(input.AdditionalData);
		Assert.Empty(input.AdditionalData);
	}

	[Fact]
	public void Deserialize_UnmappedTopLevelMembers_AreIgnoredNotCaptured()
	{
		// Act
		SampleResult result = Read<SampleResult>("""{"name":"run","futureMember":{"nested":[1,2,3]},"another":"x"}""");
		SampleInput input = Read<SampleInput>("""{"futureMember":1,"name":"run"}""");

		// Assert -- the bag holds only what was written to the nested additionalData object.
		Assert.Equal("run", result.Name);
		Assert.Empty(result.AdditionalData);
		Assert.Equal("run", input.Name);
		Assert.Empty(input.AdditionalData);
	}

	[Fact]
	public void Deserialize_UnmappedTopLevelMembersBesideABag_KeepOnlyTheBagEntries()
	{
		// Act
		SampleResult result = Read<SampleResult>("""{"name":"run","futureMember":"x","additionalData":{"kept":1}}""");

		// Assert
		Assert.Equal(["kept"], result.AdditionalData.Keys);
	}

	[Fact]
	public void Deserialize_TwoReads_GiveIndependentBags()
	{
		// Arrange
		const string json = """{"name":"run","additionalData":{"kept":1}}""";

		// Act
		SampleResult first = Read<SampleResult>(json);
		SampleResult second = Read<SampleResult>(json);
		first.AdditionalData["added"] = 2;

		// Assert
		Assert.NotSame(first.AdditionalData, second.AdditionalData);
		Assert.Single(second.AdditionalData);
	}
}
