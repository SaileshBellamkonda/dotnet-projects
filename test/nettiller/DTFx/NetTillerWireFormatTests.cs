// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;
using System.Reflection;

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Wire-format tests for every record and enum of the NetTiller.DTFx contract: each type is serialized with the converter that writes the orchestration history and compared with a committed
/// golden file, and the golden file is read back into the type the way a replay of a stored history entry would.
/// </summary>
/// <remarks>
/// <para>
/// The types are found by reflection, so a record or enum that is added to the contract fails the first test until its golden file is recorded. The sample of a record sets every member to a
/// non-default value (<see cref="NetTillerWireSamples"/>), so that renaming, retyping or dropping any member changes the JSON and fails the test. A changed golden file is a wire-format change
/// and needs a new DTO version rather than an edited file.
/// </para>
/// <para>
/// To record or update a golden file deliberately, set <c>DTFX_GOLDEN_RECORD_DIR</c> to the source <c>Goldens</c> folder of this project and run the tests once; they end skipped. Run them again
/// without the variable, and read the diff of the golden files.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerWireFormatTests
{
	private const string GOLDEN_FOLDER = "Goldens";

	private static readonly Dictionary<string, Type> _contractTypes = FindContractTypes();

	/// <summary>Gets the names of the contract records and enums, one theory row each.</summary>
	public static TheoryData<string> ContractTypeNames { get; } = CreateTypeNames(static type => true);

	/// <summary>Gets the names of the contract records, one theory row each.</summary>
	public static TheoryData<string> ContractRecordNames { get; } = CreateTypeNames(static type => !type.IsEnum);

	// Every public record and enum of the abstractions assembly; the static helper classes (error codes, constants, validation) are not DTOs and are skipped.
	private static Dictionary<string, Type> FindContractTypes() => typeof(DeviceTargetV2).Assembly.GetExportedTypes()
		.Where(static type => type.IsEnum || (type.IsClass && !type.IsAbstract && type.GetProperty("EqualityContract", BindingFlags.Instance | BindingFlags.NonPublic) is not null))
		.ToDictionary(static type => type.Name, StringComparer.Ordinal);

	private static TheoryData<string> CreateTypeNames(Func<Type, bool> filter)
	{
		TheoryData<string> names = [];
		foreach (string name in _contractTypes.Keys.Order(StringComparer.Ordinal).Where(name => filter(_contractTypes[name])))
		{
			names.Add(name);
		}

		return names;
	}

	/// <summary>
	/// Verifies that the contract is found whole: a reflection filter that stopped matching would otherwise leave the theories below with no row and nothing to fail.
	/// </summary>
	[Fact]
	public void ContractTypes_AreFound()
	{
		// Assert
		Assert.True(_contractTypes.Count >= 60, $"Only {_contractTypes.Count} contract types were found.");
		Assert.Contains(nameof(FleetBackupInputV2), _contractTypes.Keys);
		Assert.Contains(nameof(ConfigPushOutcome), _contractTypes.Keys);
		Assert.Contains(nameof(DeviceCommandIntent), _contractTypes.Keys);
		Assert.DoesNotContain(nameof(DeviceErrorCodes), _contractTypes.Keys);
	}

	/// <summary>
	/// Verifies that a contract type serializes to its committed golden file.
	/// </summary>
	/// <param name="typeName">The name of the record or enum.</param>
	[Theory]
	[MemberData(nameof(ContractTypeNames))]
	public void ContractType_Serialized_MatchesGolden(string typeName)
	{
		// Arrange
		object sample = NetTillerWireSamples.Create(_contractTypes[typeName]);

		// Act & Assert
		WireGolden.AssertMatches(sample, typeName);
	}

	/// <summary>
	/// Verifies that the golden file of a contract type reads back into the type and serializes to the stored JSON again, as a stored history entry is read on replay.
	/// </summary>
	/// <param name="typeName">The name of the record or enum.</param>
	[Theory]
	[MemberData(nameof(ContractTypeNames))]
	public void ContractType_ReadFromGolden_SerializesBackToTheStoredJson(string typeName)
	{
		// Arrange
		Type type = _contractTypes[typeName];
		MethodInfo read = typeof(WireGolden).GetMethod(nameof(WireGolden.ReadGolden))!.MakeGenericMethod(type.IsEnum ? type.MakeArrayType() : type);

		// Act
		object? value = read.Invoke(null, BindingFlags.DoNotWrapExceptions, binder: null, [typeName], culture: null);

		// Assert
		Assert.NotNull(value);
	}

	/// <summary>
	/// Verifies that the sample of every record sets each member to a non-default value, the members of the records inside it and of its lists included, so that no member of the wire format is left out
	/// of a golden file because its sample was empty.
	/// </summary>
	/// <param name="typeName">The name of the record.</param>
	[Theory]
	[MemberData(nameof(ContractRecordNames))]
	public void ContractRecord_Sample_SetsEveryMember(string typeName)
	{
		// Arrange
		Type type = _contractTypes[typeName];
		List<string> unset = [];

		// Act
		FindUnsetMembers(NetTillerWireSamples.Create(type), type.Name, unset);

		// Assert
		Assert.Empty(unset);
	}

	/// <summary>
	/// Verifies that no golden file is left behind for a type that is not part of the contract any more, so that a removed or renamed type cannot keep a stale file that pins nothing.
	/// </summary>
	[Fact]
	public void GoldenFolder_HasNoFileWithoutAContractType()
	{
		// Arrange
		string folder = Path.Combine(AppContext.BaseDirectory, GOLDEN_FOLDER);

		// Act
		string[] stale = [.. Directory.GetFiles(folder, "*.json").Select(static path => Path.GetFileNameWithoutExtension(path)).Where(static name => !_contractTypes.ContainsKey(name)).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Empty(stale);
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
			case long number:
				if (number == 0)
				{
					unset.Add(path);
				}

				return;
			case double number:
				if (number == 0)
				{
					unset.Add(path);
				}

				return;
			case TimeSpan span:
				if (span == TimeSpan.Zero)
				{
					unset.Add(path);
				}

				return;
			case Enum when Convert.ToInt64(value, CultureInfo.InvariantCulture) == 0:
				unset.Add(path);
				return;
			case Enum:
				return;
			case IDictionary dictionary:
				if (dictionary.Count == 0)
				{
					unset.Add(path);
				}

				foreach (DictionaryEntry entry in dictionary)
				{
					FindUnsetMembers(entry.Value, path + "[]", unset);
				}

				return;
			case IEnumerable list:
				object[] elements = [.. list.Cast<object>()];
				if (elements.Length == 0)
				{
					unset.Add(path);
				}

				foreach (object element in elements)
				{
					FindUnsetMembers(element, path + "[]", unset);
				}

				return;
		}

		foreach (PropertyInfo property in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(static candidate => candidate.GetIndexParameters().Length == 0))
		{
			FindUnsetMembers(property.GetValue(value), path + "." + property.Name, unset);
		}
	}
}
