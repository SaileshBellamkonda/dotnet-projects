// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx.Activities;

/// <summary>
/// Tests of the wire form of the contract: every record and the enumeration is written to a committed golden file, the file reads back into the type and writes the same JSON, the sample of each record sets every member, and the minimal form of
/// each record and the round trip of the lists are pinned with fixed text.
/// </summary>
/// <remarks>
/// <para>
/// The golden files are the history of the contract: an activity input or result is stored as JSON and read back when a workflow is replayed, possibly by a later release. A changed golden file is a change of the wire format and needs a new version
/// of the record, not an edited file. The expectations come from the files that were reviewed with the contract, not from the code under test.
/// </para>
/// </remarks>
public sealed class NetConfActivitySerializationTests
{
	private static readonly TypelessJsonDataConverter _serializer = new();

	/// <summary>Gets the names of the contract types, one theory row each.</summary>
	/// <value>The names in ordinal order.</value>
	public static TheoryData<string> TypeNames { get; } = [.. NetConfActivityContracts.TypeNames];

	/// <summary>Gets the names of the contract records, one theory row each.</summary>
	/// <value>The names in ordinal order.</value>
	public static TheoryData<string> RecordNames { get; } = [.. NetConfActivityContracts.RecordNames];

	private static T RoundTrip<T>(T value) => _serializer.Deserialize<T>(_serializer.Serialize(value));

	/// <summary>
	/// Verifies that a contract type serializes to its committed golden file.
	/// </summary>
	/// <param name="typeName">The name of the record or enumeration.</param>
	[Theory]
	[MemberData(nameof(TypeNames))]
	public void ContractType_Serialized_MatchesItsGoldenFile(string typeName)
	{
		// Arrange
		object sample = NetConfActivityContracts.Create(NetConfActivityContracts.Types[typeName]);

		// Act and Assert
		NetConfActivityGolden.AssertMatches(sample, typeName);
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
		Type type = NetConfActivityContracts.Types[typeName];

		// Act
		(object value, string stored) = NetConfActivityGolden.Read(type.IsEnum ? type.MakeArrayType() : type, typeName);
		string written = NetConfActivityGolden.Serialize(value);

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
		Type type = NetConfActivityContracts.Types[typeName];
		List<string> unset = [];

		// Act
		FindUnsetMembers(NetConfActivityContracts.Create(type), type.Name, unset);

		// Assert
		Assert.Empty(unset);
	}

	/// <summary>
	/// Verifies that no golden file is left behind for a type that is not part of the contract any more, so that a removed or renamed type cannot keep a stale file that pins nothing.
	/// </summary>
	[Fact]
	public void GoldenFolders_HaveNoFileWithoutAContractType()
	{
		// Act
		string[] stale = [.. NetConfActivityGolden.TypeNamesOfFiles().Where(static name => !NetConfActivityContracts.Types.ContainsKey(name)).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Empty(stale);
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
			(new NetConfGetCapabilitiesActivityRequestV1(), """{"additionalData":{}}"""),
			(new NetConfGetActivityRequestV1(), """{"additionalData":{}}"""),
			(new NetConfGetConfigActivityRequestV1(), """{"source":"Running","additionalData":{}}"""),
			(new NetConfApplyChangeActivityRequestV1("<a xmlns=\"urn:x\"/>"), """{"configXml":"<a xmlns=\"urn:x\"/>","target":"Candidate","defaultOperation":"Merge","validate":false,"saveToStartup":false,"dryRun":false,"additionalData":{}}"""),
			(new NetConfApplyConfirmedActivityRequestV1("<a xmlns=\"urn:x\"/>"), """{"configXml":"<a xmlns=\"urn:x\"/>","defaultOperation":"Merge","validate":false,"confirmTimeoutSeconds":120,"dryRun":false,"additionalData":{}}"""),
			(new NetConfConfirmCommitActivityRequestV1("abcdefghijklmnop"), """{"persistId":"abcdefghijklmnop","additionalData":{}}"""),
			(new NetConfDiscardChangesActivityRequestV1(), """{"additionalData":{}}"""),
			(new NetConfCancelCommitActivityRequestV1("abcdefghijklmnop"), """{"persistId":"abcdefghijklmnop","additionalData":{}}"""),
			(new NetConfCancelCommitActivityResultV1(true), """{"executed":true,"warnings":[],"alreadyCancelled":false,"additionalData":{}}"""),
			(new NetConfGetActivityResultV1(), """{"truncated":false,"additionalData":{}}"""),
			(new NetConfApplyChangeActivityResultV1(true, true), """{"committed":true,"executed":true,"warnings":[],"alreadyApplied":false,"additionalData":{}}"""),
			(new NetConfApplyConfirmedActivityResultV1(true, true), """{"committed":true,"executed":true,"warnings":[],"additionalData":{}}"""),
			(new NetConfConfirmCommitActivityResultV1(true, true), """{"committed":true,"executed":true,"warnings":[],"alreadyConfirmed":false,"additionalData":{}}"""),
			(new NetConfDiscardChangesActivityResultV1(true), """{"executed":true,"warnings":[],"additionalData":{}}"""),
		];

		// Act and Assert
		foreach ((object value, string expected) in rows)
		{
			Assert.Equal(expected, _serializer.Serialize(value));
		}
	}

	[Theory]
	[MemberData(nameof(RecordNames))]
	public void ContractRecord_RoundTrips(string typeName)
	{
		// Arrange
		object sample = NetConfActivityContracts.Create(NetConfActivityContracts.Types[typeName]);

		// Act
		object read = _serializer.Deserialize(_serializer.Serialize(sample), sample.GetType())!;

		// Assert
		Assert.Equal(_serializer.Serialize(sample), _serializer.Serialize(read));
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
