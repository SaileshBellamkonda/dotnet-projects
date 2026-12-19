// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Unit tests verifying that every NetTiller activity DTO survives a round trip through
/// <see cref="TypelessJsonDataConverter"/>, the converter DTFx uses to serialize activity inputs and results into the
/// orchestration history, and that the request contracts stay credential-free.
/// </summary>
/// <remarks>
/// A DTO shape that fails to round-trip through the typeless converter only surfaces at runtime, mid-replay, in a live
/// orchestration, which is why this is the highest-value hermetic coverage for the contract project.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class DeviceDtoSerializationTests
{
	private static readonly TypelessJsonDataConverter _converter = new();

	private static readonly Regex _credentialMemberName = new("password|secret|key|passphrase|token|credential", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

	private static T RoundTrip<T>(T value) => _converter.Deserialize<T>(_converter.Serialize(value!));

	#region Credential-free contract

	/// <summary>
	/// Verifies that <see cref="DeviceConnectionOverrideV2"/> exposes exactly Host, Port, DeviceType, and EnterSequence, so a request can
	/// never carry a username or credential override.
	/// </summary>
	[Fact]
	public void DeviceConnectionOverrideV2_ExposesOnlyHostPortDeviceTypeAndEnterSequence()
	{
		// Act
		string[] propertyNames = [.. typeof(DeviceConnectionOverrideV2)
			.GetProperties(BindingFlags.Public | BindingFlags.Instance)
			.Select(static p => p.Name)
			.Where(static name => name != "EqualityContract")];

		// Assert
		Assert.Equal(["Host", "Port", "DeviceType", "EnterSequence"], propertyNames);
	}

	/// <summary>
	/// Verifies that no request contract, and no type reachable from one, has a member whose name suggests a credential.
	/// </summary>
	/// <remarks>
	/// The scope is every <c>*RequestV2</c> type plus the types they embed. <see cref="DeviceTargetV2"/> is deliberately
	/// out of scope, because its <c>ServiceKey</c> selects a credential domain and is not a credential; the test also
	/// asserts that no request embeds <see cref="DeviceTargetV2"/>. Result types are out of scope because they carry
	/// public host key fingerprints.
	/// </remarks>
	[Fact]
	public void RequestContracts_HaveNoCredentialMembers()
	{
		// Arrange
		List<Type> requestTypes = [.. typeof(DeviceCommandRequestV2).Assembly.GetExportedTypes()
			.Where(static type => type.Name.EndsWith("RequestV2", StringComparison.Ordinal))];
		HashSet<Type> visited = [];
		List<string> violations = [];

		// Act
		foreach (Type requestType in requestTypes)
		{
			Visit(requestType, requestType.Name, visited, violations);
		}

		// Assert
		Assert.NotEmpty(requestTypes);
		Assert.Empty(violations);
	}

	private static void Visit(Type type, string path, HashSet<Type> visited, List<string> violations)
	{
		if (!visited.Add(type))
		{
			return;
		}

		foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(static p => p.Name != "EqualityContract"))
		{
			// The request for keyed hashes is a bool: it asks the worker for a keyed hash and carries no key, which is the point of it. A member of another type that is named like a key is still reported.
			if (_credentialMemberName.IsMatch(property.Name) && !(property.Name == "KeyedHash" && property.PropertyType == typeof(bool)))
			{
				violations.Add($"{path}.{property.Name}");
			}

			foreach (Type nested in Unwrap(property.PropertyType))
			{
				if (nested == typeof(DeviceTargetV2))
				{
					violations.Add($"{path}.{property.Name} embeds {nameof(DeviceTargetV2)}");
				}
				else if (nested.Assembly == typeof(DeviceCommandRequestV2).Assembly && !nested.IsEnum)
				{
					Visit(nested, $"{path}.{property.Name}", visited, violations);
				}
			}
		}
	}

	private static IEnumerable<Type> Unwrap(Type type)
	{
		Type actual = Nullable.GetUnderlyingType(type) ?? type;
		yield return actual;
		if (actual.IsGenericType)
		{
			foreach (Type argument in actual.GetGenericArguments().SelectMany(Unwrap))
			{
				yield return argument;
			}
		}
	}

	#endregion

	#region Typeless-serializable shape

	/// <summary>
	/// Verifies that no DTO member is typed <see langword="object"/>, an abstract class, an interface other than
	/// <see cref="IReadOnlyList{T}"/>, a <see cref="DateTime"/>, or a JSON node or element, apart from the <c>AdditionalData</c> bag inherited from the base types. Text payloads are <see cref="string"/>,
	/// spans are <see cref="TimeSpan"/> and instants would be <see cref="DateTimeOffset"/>.
	/// </summary>
	[Fact]
	public void DtoMembers_AreConcreteOrReadOnlyLists()
	{
		// Arrange
		List<string> violations = [];
		IEnumerable<Type> dtoTypes = typeof(DeviceCommandRequestV2).Assembly.GetExportedTypes()
			.Where(static type => type.Name.EndsWith("V2", StringComparison.Ordinal) && !type.IsInterface);

		// Act
		foreach (Type type in dtoTypes)
		{
			foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
			{
				if (property.Name is "EqualityContract" or "AdditionalData")
				{
					continue;
				}

				foreach (Type member in Unwrap(property.PropertyType))
				{
					bool allowed = member != typeof(DateTime)
						&& member != typeof(System.Text.Json.Nodes.JsonNode)
						&& member != typeof(System.Text.Json.JsonElement)
						&& member != typeof(Newtonsoft.Json.Linq.JToken)
						&& (member == typeof(string)
						|| member.IsPrimitive
						|| member.IsEnum
						|| member == typeof(TimeSpan)
						|| (member.IsGenericType && member.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
						|| (member.IsClass && !member.IsAbstract && member != typeof(object))
						|| member.IsGenericTypeDefinition
						|| member.IsValueType);
					if (!allowed)
					{
						violations.Add($"{type.Name}.{property.Name}: {member}");
					}
				}
			}
		}

		// Assert
		Assert.Empty(violations);
	}

	#endregion

	#region Every DTO

	/// <summary>
	/// Verifies, for every DTO of the contract assembly, that a fully populated instance survives the typeless converter: the text it serializes to is the text its deserialized copy serializes to. The
	/// instances are built from the constructor with the most parameters and every settable member, so a DTO that is added to the contract, or a member that is added to a DTO, is covered by this test without
	/// a line of its own (the tests below pin the values of the individual shapes).
	/// </summary>
	[Fact]
	public void EveryDto_RoundTripsThroughTheTypelessConverter()
	{
		// Arrange
		Type[] dtoTypes =
		[
			.. typeof(DeviceCommandRequestV2).Assembly.GetExportedTypes()
				.Where(static type => type.Name.EndsWith("V2", StringComparison.Ordinal) && type.IsClass && !type.IsAbstract && !type.IsGenericTypeDefinition),
		];
		List<string> violations = [];

		// Act
		foreach (Type type in dtoTypes)
		{
			try
			{
				object sample = Sample(type, depth: 0)!;
				string first = _converter.Serialize(sample);
				object copy = _converter.Deserialize(first, type);
				string second = _converter.Serialize(copy);
				if (!string.Equals(first, second, StringComparison.Ordinal))
				{
					violations.Add($"{type.Name}: the copy serializes differently.");
				}
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				violations.Add($"{type.Name}: {exception.GetType().Name}: {exception.Message}");
			}
		}

		// Assert
		Assert.True(dtoTypes.Length >= 40, $"Only {dtoTypes.Length} DTO types were found.");
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that the sample of every DTO fills each of its own collections and dictionaries with an entry, and that the entry survives the round trip, so the test above cannot pass on lists that are empty
	/// on both sides: the previous hashes of a scheduled backup and the progress of a fleet input (its devices) are named, and every other collection member of a DTO is found by reflection.
	/// </summary>
	[Fact]
	public void EveryDto_SampleFillsItsCollectionsAndTheEntriesSurviveTheRoundTrip()
	{
		// Arrange
		Type[] dtoTypes =
		[
			.. typeof(DeviceCommandRequestV2).Assembly.GetExportedTypes()
				.Where(static type => type.Name.EndsWith("V2", StringComparison.Ordinal) && type.IsClass && !type.IsAbstract && !type.IsGenericTypeDefinition),
		];
		List<string> empty = [];
		int collections = 0;

		// Act
		foreach (Type type in dtoTypes)
		{
			object copy = _converter.Deserialize(_converter.Serialize(Sample(type, depth: 0)!), type);
			foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(static candidate => candidate.Name is not "AdditionalData" && candidate.PropertyType != typeof(string) && typeof(System.Collections.IEnumerable).IsAssignableFrom(candidate.PropertyType) && candidate.GetIndexParameters().Length == 0))
			{
				collections++;
				int count = ((System.Collections.IEnumerable?)property.GetValue(copy))?.Cast<object>().Count() ?? 0;
				if (count == 0)
				{
					empty.Add($"{type.Name}.{property.Name}");
				}
			}
		}

		FleetScheduledBackupInputV2 scheduled = (FleetScheduledBackupInputV2)_converter.Deserialize(_converter.Serialize(Sample(typeof(FleetScheduledBackupInputV2), depth: 0)!), typeof(FleetScheduledBackupInputV2));
		FleetRunInputV2 fleet = (FleetRunInputV2)_converter.Deserialize(_converter.Serialize(Sample(typeof(FleetRunInputV2), depth: 0)!), typeof(FleetRunInputV2));

		// Assert
		Assert.True(collections >= 20, $"Only {collections} collection members were found.");
		Assert.Empty(empty);
		Assert.NotEmpty(scheduled.PreviousHashes);
		Assert.Equal("sample", Assert.Single(scheduled.PreviousHashes).Value);
		Assert.NotNull(fleet.Progress);
		Assert.NotEmpty(fleet.Progress.Devices);
		Assert.Equal("sample", fleet.Progress.Devices[0].Name);
	}

	// Builds a populated value of a type: texts, numbers, the last member of an enum, one element for a list or a dictionary, and, for a DTO, the widest constructor plus every settable member.
	private static object? Sample(Type type, int depth)
	{
		Type actual = Nullable.GetUnderlyingType(type) ?? type;
		if (actual == typeof(string))
		{
			return "sample";
		}

		if (actual == typeof(bool))
		{
			return true;
		}

		if (actual == typeof(int))
		{
			return 7;
		}

		if (actual == typeof(long))
		{
			return 7L;
		}

		if (actual == typeof(double))
		{
			return 1.5;
		}

		if (actual == typeof(TimeSpan))
		{
			return TimeSpan.FromSeconds(1.5);
		}

		if (actual == typeof(DateTimeOffset))
		{
			return new DateTimeOffset(2026, 10, 25, 12, 0, 0, TimeSpan.Zero);
		}

		if (actual.IsEnum)
		{
			return Enum.GetValues(actual).Cast<object>().Last();
		}

		if (actual.IsGenericType && actual.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
		{
			Type element = actual.GetGenericArguments()[0];
			Array list = Array.CreateInstance(element, depth > 3 ? 0 : 1);
			if (list.Length == 1)
			{
				list.SetValue(Sample(element, depth + 1), 0);
			}

			return list;
		}

		if (actual.IsGenericType && actual.GetGenericTypeDefinition() == typeof(Dictionary<,>))
		{
			System.Collections.IDictionary dictionary = (System.Collections.IDictionary)Activator.CreateInstance(actual)!;
			Type[] arguments = actual.GetGenericArguments();
			dictionary.Add(Sample(arguments[0], depth + 1)!, Sample(arguments[1], depth + 1));
			return dictionary;
		}

		ConstructorInfo constructor = actual.GetConstructors().OrderByDescending(static candidate => candidate.GetParameters().Length).First();
		object?[] arguments2 = [.. constructor.GetParameters().Select(parameter => Sample(parameter.ParameterType, depth + 1))];
		object instance = constructor.Invoke(arguments2);
		foreach (PropertyInfo property in actual.GetProperties(BindingFlags.Public | BindingFlags.Instance))
		{
			if (property.Name is "EqualityContract" or "AdditionalData" || property.SetMethod is not { IsPublic: true } || property.GetIndexParameters().Length > 0)
			{
				continue;
			}

			property.SetValue(instance, Sample(property.PropertyType, depth + 1));
		}

		return instance;
	}

	#endregion
}
