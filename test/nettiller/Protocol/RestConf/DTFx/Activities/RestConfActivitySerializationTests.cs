// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities;

/// <summary>
/// Tests of the wire form of the contract: every record and the enumeration is written as the golden file of its twin among the workflow steps says, the file reads back into the type and writes the same JSON, the sample of each record sets every
/// member, and the minimal form of each record and the round trip of the lists are pinned with fixed text.
/// </summary>
/// <remarks>
/// <para>
/// The golden files are the history of the contract: an activity input or result is stored as JSON and read back when an orchestration is replayed, possibly by a later release. The files are those of the workflow satellite (see
/// <see cref="RestConfActivityGolden"/>), so that one file per record pins the wire form of both layers: a record of this contract that serializes to a different JSON than its twin fails here, and a golden file that changes needs a new version of
/// both records, not an edited file. The expectations come from the files that were reviewed with the contract, not from the code under test.
/// </para>
/// </remarks>
public sealed class RestConfActivitySerializationTests
{
	private static readonly TypelessJsonDataConverter _converter = new();

	/// <summary>Gets the names of the contract types, one theory row each.</summary>
	/// <value>The names in ordinal order.</value>
	public static TheoryData<string> TypeNames { get; } = [.. RestConfActivityContracts.TypeNames];

	/// <summary>Gets the names of the contract records, one theory row each.</summary>
	/// <value>The names in ordinal order.</value>
	public static TheoryData<string> RecordNames { get; } = [.. RestConfActivityContracts.RecordNames];

	private static T RoundTrip<T>(T value) => _converter.Deserialize<T>(_converter.Serialize(value));

	/// <summary>
	/// Verifies that a contract type serializes to its committed golden file.
	/// </summary>
	/// <param name="typeName">The name of the record or enumeration.</param>
	[Theory]
	[MemberData(nameof(TypeNames))]
	public void ContractType_Serialized_MatchesItsGoldenFile(string typeName)
	{
		// Arrange
		object sample = RestConfActivityContracts.Create(RestConfActivityContracts.Types[typeName]);

		// Act and Assert
		RestConfActivityGolden.AssertMatches(sample, typeName);
	}

	/// <summary>
	/// Verifies that the golden file of a contract type reads back into the type and writes the stored JSON again, as a stored history entry is read on replay.
	/// </summary>
	/// <param name="typeName">The name of the record or enumeration.</param>
	[Theory]
	[MemberData(nameof(TypeNames))]
	public void ContractType_ReadFromItsGoldenFile_WritesTheStoredJsonAgain(string typeName)
	{
		// Arrange
		Type type = RestConfActivityContracts.Types[typeName];

		// Act
		(object value, string stored) = RestConfActivityGolden.Read(type.IsEnum ? type.MakeArrayType() : type, typeName);
		string written = RestConfActivityGolden.Serialize(value);

		// Assert
		Assert.True(JsonNode.DeepEquals(JsonNode.Parse(stored), JsonNode.Parse(written)), $"'{typeName}' does not write the stored JSON again.{Environment.NewLine}Stored:{Environment.NewLine}{stored}{Environment.NewLine}Written:{Environment.NewLine}{written}");
	}

	/// <summary>
	/// Verifies that the sample of every record sets each member to a non-default value, the members of the records inside it and of its lists included, so that no member of the wire form is left out of a golden file because its sample was empty.
	/// </summary>
	/// <param name="typeName">The name of the record.</param>
	[Theory]
	[MemberData(nameof(RecordNames))]
	public void ContractRecord_Sample_SetsEveryMember(string typeName)
	{
		// Arrange
		Type type = RestConfActivityContracts.Types[typeName];
		List<string> unset = [];

		// Act
		FindUnsetMembers(RestConfActivityContracts.Create(type), type.Name, unset);

		// Assert
		Assert.Empty(unset);
	}

	/// <summary>
	/// Verifies that the contract and the golden files of the workflow twin hold the same set of types: a record that the workflow contract gets without a twin here, and a record here without a twin there, both fail.
	/// </summary>
	[Fact]
	public void GoldenFolder_HasAFileForEveryContractTypeAndNoFileWithoutOne()
	{
		// Act
		string[] files = [.. Directory.GetFiles(RestConfActivityGolden.Folder, "*.json").Select(static path => RestConfActivityGolden.TypeNameOf(Path.GetFileNameWithoutExtension(path))).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(RestConfActivityContracts.TypeNames, files);
	}

	/// <summary>
	/// Verifies the minimal wire form of every request and result: only the members that a caller must give, the members that have a non-null default and the bag of additional data. A member that is <see langword="null"/> is left out.
	/// </summary>
	[Fact]
	public void Records_WithOnlyTheirRequiredMembers_AreWrittenWithTheFixedMinimalWireForm()
	{
		// Arrange
		(object Value, string Expected)[] rows =
		[
			(new RestConfGetActivityRequestV1(), """{"path":"","additionalData":{}}"""),
			(new RestConfPutActivityRequestV1("ietf-interfaces:interfaces", "{}"), """{"path":"ietf-interfaces:interfaces","body":"{}","encoding":"Json","dryRun":false,"additionalData":{}}"""),
			(new RestConfPatchActivityRequestV1("ietf-interfaces:interfaces", "{}"), """{"path":"ietf-interfaces:interfaces","body":"{}","encoding":"Json","dryRun":false,"additionalData":{}}"""),
			(new RestConfPostActivityRequestV1("", "{}"), """{"path":"","body":"{}","encoding":"Json","dryRun":false,"additionalData":{}}"""),
			(new RestConfDeleteActivityRequestV1("ietf-interfaces:interfaces"), """{"path":"ietf-interfaces:interfaces","ignoreMissing":false,"dryRun":false,"additionalData":{}}"""),
			(new RestConfGetCapabilitiesActivityRequestV1(), """{"additionalData":{}}"""),
			(new RestConfGetActivityResultV1(404, false), """{"statusCode":404,"found":false,"additionalData":{}}"""),
			(new RestConfPutActivityResultV1(204, true), """{"statusCode":204,"executed":true,"additionalData":{}}"""),
			(new RestConfPatchActivityResultV1(204, true), """{"statusCode":204,"executed":true,"additionalData":{}}"""),
			(new RestConfPostActivityResultV1(201, true), """{"statusCode":201,"executed":true,"additionalData":{}}"""),
			(new RestConfDeleteActivityResultV1(204, true), """{"statusCode":204,"executed":true,"alreadyMissing":false,"additionalData":{}}"""),
			(new RestConfGetCapabilitiesActivityResultV1(), """{"capabilities":[],"modules":[],"datastores":[],"truncated":false,"additionalData":{}}"""),
		];

		// Act and Assert
		foreach ((object value, string expected) in rows)
		{
			Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(RestConfActivityGolden.Serialize(value))), $"{value.GetType().Name} is written as {RestConfActivityGolden.Serialize(value)}, not as {expected}.");
		}
	}

	/// <summary>
	/// Verifies that a write request survives a round trip with every member set, and that a value that the caller leaves out reads back as its default.
	/// </summary>
	[Fact]
	public void PutRequest_SurvivesARoundTrip_WithAndWithoutTheOptionalMembers()
	{
		// Arrange
		RestConfPutActivityRequestV1 full = new("ietf-interfaces:interfaces/interface=ge-0%2F0", """<interface xmlns="urn:ietf:params:xml:ns:yang:ietf-interfaces"/>""", new DeviceConnectionOverrideV2("10.0.0.1", 443, "generic"))
		{
			Encoding = RestConfActivityEncoding.Xml,
			Datastore = "ietf-datastores:running",
			IfMatch = "\"abc\"",
			DryRun = true,
		};
		RestConfPutActivityRequestV1 minimal = new("a", "{}");

		// Act
		RestConfPutActivityRequestV1 readFull = RoundTrip(full);
		RestConfPutActivityRequestV1 readMinimal = RoundTrip(minimal);

		// Assert
		Assert.Equal(full.Path, readFull.Path);
		Assert.Equal(full.Body, readFull.Body);
		Assert.Equal(full.Connection, readFull.Connection);
		Assert.Equal(RestConfActivityEncoding.Xml, readFull.Encoding);
		Assert.Equal("ietf-datastores:running", readFull.Datastore);
		Assert.Equal("\"abc\"", readFull.IfMatch);
		Assert.True(readFull.DryRun);
		Assert.Null(readMinimal.Connection);
		Assert.Equal(RestConfActivityEncoding.Json, readMinimal.Encoding);
		Assert.Null(readMinimal.Datastore);
		Assert.Null(readMinimal.IfMatch);
		Assert.False(readMinimal.DryRun);
	}

	/// <summary>
	/// Verifies that the capabilities result keeps its lists, the module records inside them and the truncation flag through a round trip, and that a module without a revision or a namespace reads back with neither.
	/// </summary>
	[Fact]
	public void CapabilitiesResult_SurvivesARoundTrip_WithItsModules()
	{
		// Arrange
		RestConfGetCapabilitiesActivityResultV1 result = new()
		{
			Capabilities = ["urn:ietf:params:restconf:capability:depth:1.0"],
			Modules = [new RestConfActivityModuleV1("ietf-interfaces", "2018-02-20", "urn:ietf:params:xml:ns:yang:ietf-interfaces"), new RestConfActivityModuleV1("vendor-extras")],
			Datastores = ["ietf-datastores:operational"],
			YangLibraryVersion = "2019-01-04",
			Truncated = true,
		};

		// Act
		RestConfGetCapabilitiesActivityResultV1 read = RoundTrip(result);

		// Assert
		Assert.Equal(result.Capabilities, read.Capabilities);
		Assert.Equal(result.Modules, read.Modules);
		Assert.Equal(result.Datastores, read.Datastores);
		Assert.Equal("2019-01-04", read.YangLibraryVersion);
		Assert.True(read.Truncated);
		Assert.Null(read.Modules[1].Revision);
		Assert.Null(read.Modules[1].Namespace);
	}

	/// <summary>
	/// Verifies that a result of a missing resource and a result of a dry run read back as they were written: the status, the flags and the planned text.
	/// </summary>
	[Fact]
	public void Results_OfAMissingResourceAndOfADryRun_SurviveARoundTrip()
	{
		// Arrange
		RestConfGetActivityResultV1 missing = new(404, false);
		RestConfDeleteActivityResultV1 dryRun = new(0, false, "DELETE /restconf/data/x");
		RestConfDeleteActivityResultV1 gone = new(404, false) { AlreadyMissing = true };

		// Act
		RestConfGetActivityResultV1 readMissing = RoundTrip(missing);
		RestConfDeleteActivityResultV1 readDryRun = RoundTrip(dryRun);
		RestConfDeleteActivityResultV1 readGone = RoundTrip(gone);

		// Assert
		Assert.Equal(404, readMissing.StatusCode);
		Assert.False(readMissing.Found);
		Assert.Null(readMissing.Body);
		Assert.Equal(0, readDryRun.StatusCode);
		Assert.False(readDryRun.Executed);
		Assert.Equal("DELETE /restconf/data/x", readDryRun.PlannedText);
		Assert.True(readGone.AlreadyMissing);
		Assert.Equal(404, readGone.StatusCode);
	}

	private static void FindUnsetMembers(object? value, string path, List<string> unset)
	{
		switch (value)
		{
			case null:
				unset.Add(path);
				return;
			case string text:
				if (text.Length == 0)
				{
					unset.Add(path);
				}

				return;
			case bool flag:
				if (!flag)
				{
					unset.Add(path);
				}

				return;
			case int number:
				if (number == 0)
				{
					unset.Add(path);
				}

				return;
			case Enum when Convert.ToInt64(value, CultureInfo.InvariantCulture) == 0:
				unset.Add(path);
				return;
			case Enum:
				return;
			case System.Collections.IEnumerable list and not IDictionary<string, object>:
				int count = 0;
				foreach (object? item in list)
				{
					count++;
					FindUnsetMembers(item, path + "[]", unset);
				}

				if (count == 0)
				{
					unset.Add(path);
				}

				return;
			case IDictionary<string, object> dictionary:
				if (dictionary.Count == 0)
				{
					unset.Add(path);
				}

				return;
		}

		foreach (PropertyInfo property in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(static property => property.GetIndexParameters().Length == 0 && property.Name != "EqualityContract"))
		{
			FindUnsetMembers(property.GetValue(value), $"{path}.{property.Name}", unset);
		}
	}
}
