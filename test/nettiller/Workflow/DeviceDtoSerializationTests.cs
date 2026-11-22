// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Unit tests verifying that every NetTiller step DTO survives a round trip through <see cref="JsonPayloadSerializer"/>,
/// which the engine uses to serialize step inputs and results into the workflow history, and that the request
/// contracts stay credential-free.
/// </summary>
/// <remarks>
/// A DTO shape that fails to round-trip through the serializer only surfaces at runtime, mid-replay, in a live
/// workflow, which is why this is the highest-value hermetic coverage for the contract project.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceDtoSerializationTests
{
	private static readonly JsonPayloadSerializer _serializer = new();

	private static readonly Regex _credentialMemberName = new("password|secret|key|passphrase|token|credential", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

	private static T RoundTrip<T>(T value) => (T)_serializer.Deserialize(_serializer.Serialize(value), typeof(T))!;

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
			if (_credentialMemberName.IsMatch(property.Name))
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

	#region Serializable shape

	/// <summary>
	/// Verifies that no DTO member is typed <see langword="object"/>, an abstract class, or an interface other than
	/// <see cref="IReadOnlyList{T}"/>, apart from the <c>AdditionalData</c> bag inherited from the base types.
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
					bool allowed = member == typeof(string)
						|| member.IsPrimitive
						|| member.IsEnum
						|| member == typeof(TimeSpan)
						|| (member.IsGenericType && member.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
						|| (member.IsClass && !member.IsAbstract && member != typeof(object))
						|| member.IsGenericTypeDefinition
						|| member.IsValueType;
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
	/// Verifies, for every DTO of the contract assembly, that a fully populated instance survives the payload serializer: the text it serializes to is the text its deserialized copy serializes to. The
	/// instances are built from the constructor with the most parameters and every settable member, so a DTO that is added to the contract, or a member that is added to a DTO, is covered by this test without
	/// a line of its own (the tests below pin the values of the individual shapes).
	/// </summary>
	[Fact]
	public void EveryDto_RoundTripsThroughThePayloadSerializer()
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
				string first = _serializer.Serialize(sample)!;
				object copy = _serializer.Deserialize(first, type)!;
				string second = _serializer.Serialize(copy)!;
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
			object copy = _serializer.Deserialize(_serializer.Serialize(Sample(type, depth: 0))!, type)!;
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

		FleetScheduledBackupInputV2 scheduled = (FleetScheduledBackupInputV2)_serializer.Deserialize(_serializer.Serialize(Sample(typeof(FleetScheduledBackupInputV2), depth: 0))!, typeof(FleetScheduledBackupInputV2))!;
		FleetRunInputV2 fleet = (FleetRunInputV2)_serializer.Deserialize(_serializer.Serialize(Sample(typeof(FleetRunInputV2), depth: 0))!, typeof(FleetRunInputV2))!;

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

	#region Requests

	/// <summary>
	/// Verifies that a command input persisted without the read intent, as the engine wrote it before the field existed, loads as one that may change the device, and that a declared read is kept.
	/// </summary>
	[Fact]
	public void CommandRequests_PersistedWithoutTheIntent_LoadAsMayChange()
	{
		// Act
		DeviceCommandRequestV2 command = (DeviceCommandRequestV2)_serializer.Deserialize("""{"command":"show version"}""", typeof(DeviceCommandRequestV2))!;
		DeviceCommandBatchRequestV2 batch = (DeviceCommandBatchRequestV2)_serializer.Deserialize("""{"commands":["show clock"],"stopOnError":false}""", typeof(DeviceCommandBatchRequestV2))!;
		DeviceCommandRequestV2 declared = RoundTrip(new DeviceCommandRequestV2("show version") { Intent = DeviceCommandIntent.ReadOnly });
		DeviceCommandBatchRequestV2 declaredBatch = RoundTrip(new DeviceCommandBatchRequestV2(["show clock"]) { Intent = DeviceCommandIntent.ReadOnly });

		// Assert
		Assert.Equal("show version", command.Command);
		Assert.Equal(DeviceCommandIntent.MayChange, command.Intent);
		Assert.Equal(["show clock"], batch.Commands);
		Assert.False(batch.StopOnError);
		Assert.Equal(DeviceCommandIntent.MayChange, batch.Intent);
		Assert.Equal(DeviceCommandIntent.ReadOnly, declared.Intent);
		Assert.Equal(DeviceCommandIntent.ReadOnly, declaredBatch.Intent);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceCommandRequestV2"/> round-trips, including the nested override and the flags enum.
	/// </summary>
	[Fact]
	public void DeviceCommandRequestV2_RoundTrips()
	{
		// Arrange
		DeviceCommandRequestV2 request = new("show version", new DeviceConnectionOverrideV2("10.0.0.5", 2222, "cisco_ios"))
		{
			Options = DeviceCommandOptions.ParseOutput | DeviceCommandOptions.ReturnParsedOnly | DeviceCommandOptions.OnErrorReturnOutput,
			ReadTimeout = TimeSpan.FromSeconds(45),
			ExpectPattern = "#$",
			ErrorPattern = "% Invalid",
			TemplateName = "cisco_ios_show_version",
		};

		// Act
		DeviceCommandRequestV2 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.Command, result.Command);
		Assert.Equal(request.Connection, result.Connection);
		Assert.Equal(request.Options, result.Options);
		Assert.Equal(request.ReadTimeout, result.ReadTimeout);
		Assert.Equal(request.ExpectPattern, result.ExpectPattern);
		Assert.Equal(request.ErrorPattern, result.ErrorPattern);
		Assert.Equal(request.TemplateName, result.TemplateName);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceCommandBatchRequestV2"/> round-trips with <c>StopOnError</c> set to its
	/// non-default value: the serializer must apply it after construction, so a deserialization that kept the
	/// initializer's default would silently flip an explicit "do not stop" into "stop".
	/// </summary>
	[Fact]
	public void DeviceCommandBatchRequestV2_WithStopOnErrorFalse_RoundTrips()
	{
		// Arrange
		DeviceCommandBatchRequestV2 request = new(["show clock", "show ntp status"])
		{
			Options = DeviceCommandOptions.SkipOutput,
			ReadTimeout = TimeSpan.FromSeconds(10),
			ErrorPattern = "^%",
			StopOnError = false,
		};

		// Act
		DeviceCommandBatchRequestV2 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.Commands, result.Commands);
		Assert.Equal(request.Options, result.Options);
		Assert.Equal(request.ReadTimeout, result.ReadTimeout);
		Assert.Equal(request.ErrorPattern, result.ErrorPattern);
		Assert.False(result.StopOnError);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceProbeRequestV2"/> round-trips its override.
	/// </summary>
	[Fact]
	public void DeviceProbeRequestV2_RoundTrips()
	{
		// Arrange
		DeviceProbeRequestV2 request = new(new DeviceConnectionOverrideV2(Port: 830));

		// Act
		DeviceProbeRequestV2 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.Connection, result.Connection);
		Assert.Null(RoundTrip(new DeviceProbeRequestV2()).Connection);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceDetectRequestV2"/> round-trips its override.
	/// </summary>
	[Fact]
	public void DeviceDetectRequestV2_RoundTrips()
	{
		// Arrange
		DeviceDetectRequestV2 request = new(new DeviceConnectionOverrideV2(Port: 830));

		// Act
		DeviceDetectRequestV2 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.Connection, result.Connection);
		Assert.Null(RoundTrip(new DeviceDetectRequestV2()).Connection);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceConfigRequestV2"/> round-trips every member, including the guard and rollback lines.
	/// </summary>
	[Fact]
	public void DeviceConfigRequestV2_RoundTrips()
	{
		// Arrange
		DeviceConfigRequestV2 request = new(["interface Gi0/1", "description uplink"], new DeviceConnectionOverrideV2("sw1.example.net"))
		{
			Options = DeviceConfigOptions.SaveAfter | DeviceConfigOptions.CommitAfter | DeviceConfigOptions.OnErrorRaiseException | DeviceConfigOptions.StayInConfigMode | DeviceConfigOptions.DiscardCandidateOnError,
			Guard = new DeviceConfigGuardV2("show run interface Gi0/1", SkipIfMatches: "description uplink", RequireMatches: "interface Gi0/1"),
			ErrorPattern = "^% ",
			ReadTimeout = TimeSpan.FromSeconds(30),
			CommitComment = "change 4711",
			RollbackCommands = ["interface Gi0/1", "no description"],
			ConfirmedCommitMinutes = 5,
			RequireSaveSupport = true,
		};

		// Act
		DeviceConfigRequestV2 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.Commands, result.Commands);
		Assert.Equal(request.Connection, result.Connection);
		Assert.Equal(request.Options, result.Options);
		Assert.Equal(request.Guard, result.Guard);
		Assert.Equal(request.ErrorPattern, result.ErrorPattern);
		Assert.Equal(request.ReadTimeout, result.ReadTimeout);
		Assert.Equal(request.CommitComment, result.CommitComment);
		Assert.Equal(request.RollbackCommands, result.RollbackCommands);
		Assert.Equal(request.ConfirmedCommitMinutes, result.ConfirmedCommitMinutes);
		Assert.True(result.RequireSaveSupport);
	}

	/// <summary>
	/// Verifies that a configuration request persisted without the requirement of a save loads without it, so an input or a history written before the member runs as it did.
	/// </summary>
	[Fact]
	public void DeviceConfigRequestV2_PersistedWithoutTheSaveRequirement_LoadsWithoutIt()
	{
		// Act
		DeviceConfigRequestV2 persisted = (DeviceConfigRequestV2)_serializer.Deserialize("""{"commands":["a"],"options":32}""", typeof(DeviceConfigRequestV2))!;

		// Assert
		Assert.Equal(DeviceConfigOptions.CommitAfter, persisted.Options);
		Assert.False(persisted.RequireSaveSupport);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceGetConfigRequestV2"/> round-trips the non-default (startup) source.
	/// </summary>
	[Fact]
	public void DeviceGetConfigRequestV2_WithStartupSource_RoundTrips()
	{
		// Arrange
		DeviceGetConfigRequestV2 request = new(new DeviceConnectionOverrideV2("r1")) { Source = DeviceConfigSource.Startup };

		// Act
		DeviceGetConfigRequestV2 result = RoundTrip(request);

		// Assert
		Assert.Equal(DeviceConfigSource.Startup, result.Source);
		Assert.Equal(request.Connection, result.Connection);
	}

	/// <summary>
	/// Verifies that the save and commit requests round-trip.
	/// </summary>
	[Fact]
	public void DeviceConfigSaveAndCommitRequestsV2_RoundTrip()
	{
		// Arrange
		DeviceConfigSaveRequestV2 save = new(new DeviceConnectionOverrideV2("r1", 22));
		DeviceConfigCommitRequestV2 commit = new(new DeviceConnectionOverrideV2("r2")) { Comment = "nightly", ConfirmedCommitMinutes = 10 };

		// Act
		DeviceConfigSaveRequestV2 savedRoundTrip = RoundTrip(save);
		DeviceConfigCommitRequestV2 commitRoundTrip = RoundTrip(commit);

		// Assert
		Assert.Equal(save.Connection, savedRoundTrip.Connection);
		Assert.Equal(commit.Connection, commitRoundTrip.Connection);
		Assert.Equal("nightly", commitRoundTrip.Comment);
		Assert.Equal(10, commitRoundTrip.ConfirmedCommitMinutes);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceFileUploadRequestV2"/> round-trips with <c>VerifyHash</c> set to its non-default value.
	/// </summary>
	[Fact]
	public void DeviceFileUploadRequestV2_WithVerifyHashFalse_RoundTrips()
	{
		// Arrange
		DeviceFileUploadRequestV2 request = new("flash:/image.bin", new DeviceConnectionOverrideV2("r1"))
		{
			LocalPath = "images/image.bin",
			FileSystem = "flash:",
			Overwrite = true,
			VerifyHash = false,
		};

		// Act
		DeviceFileUploadRequestV2 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.RemotePath, result.RemotePath);
		Assert.Equal(request.LocalPath, result.LocalPath);
		Assert.Null(result.InlineContentBase64);
		Assert.Equal(request.FileSystem, result.FileSystem);
		Assert.True(result.Overwrite);
		Assert.False(result.VerifyHash);
		Assert.Equal(request.Connection, result.Connection);
	}

	/// <summary>
	/// Verifies that an inline <see cref="DeviceFileUploadRequestV2"/> round-trips, and that the defaults survive.
	/// </summary>
	[Fact]
	public void DeviceFileUploadRequestV2_Inline_RoundTripsWithDefaults()
	{
		// Arrange
		DeviceFileUploadRequestV2 request = new("flash:/motd.txt") { InlineContentBase64 = Convert.ToBase64String("hello"u8.ToArray()) };

		// Act
		DeviceFileUploadRequestV2 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.InlineContentBase64, result.InlineContentBase64);
		Assert.Null(result.LocalPath);
		Assert.False(result.Overwrite);
		Assert.True(result.VerifyHash);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceFileDownloadRequestV2"/> round-trips with <c>VerifyHash</c> set to its non-default value.
	/// </summary>
	[Fact]
	public void DeviceFileDownloadRequestV2_WithVerifyHashFalse_RoundTrips()
	{
		// Arrange
		DeviceFileDownloadRequestV2 request = new("flash:/crash.log", "logs/crash.log", new DeviceConnectionOverrideV2("r1"))
		{
			FileSystem = "flash:",
			Overwrite = true,
			VerifyHash = false,
		};

		// Act
		DeviceFileDownloadRequestV2 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.RemotePath, result.RemotePath);
		Assert.Equal(request.LocalPath, result.LocalPath);
		Assert.Equal(request.FileSystem, result.FileSystem);
		Assert.True(result.Overwrite);
		Assert.False(result.VerifyHash);
		Assert.Equal(request.Connection, result.Connection);
	}

	#endregion

	#region Results

	/// <summary>
	/// Verifies that <see cref="DeviceCommandResultV2"/> round-trips with parsed records, including list values.
	/// </summary>
	[Fact]
	public void DeviceCommandResultV2_WithParsedRecords_RoundTrips()
	{
		// Arrange
		DeviceCommandResultV2 result = new(
			"show ip interface brief",
			Output: null,
			Prompt: "r1#",
			OutputTruncated: false,
			Parsed:
			[
				new DeviceParsedRecordV2(
					new Dictionary<string, string> { ["INTERFACE"] = "Gi0/1", ["STATUS"] = "up" },
					new Dictionary<string, List<string>> { ["ADDRESSES"] = ["10.0.0.1", "10.0.0.2"] }),
			],
			ErrorCode: null,
			Error: null,
			Duration: TimeSpan.FromMilliseconds(420));

		// Act
		DeviceCommandResultV2 roundTripped = RoundTrip(result);

		// Assert
		Assert.True(roundTripped.IsSuccess());
		Assert.Null(roundTripped.Output);
		Assert.Equal("r1#", roundTripped.Prompt);
		Assert.Equal(result.Duration, roundTripped.Duration);
		DeviceParsedRecordV2 record = Assert.Single(roundTripped.Parsed!);
		Assert.Equal("Gi0/1", record.Values["INTERFACE"]);
		Assert.Equal(["10.0.0.1", "10.0.0.2"], record.ListValues["ADDRESSES"]);
	}

	/// <summary>
	/// Verifies that a failed <see cref="DeviceCommandResultV2"/> keeps its error code and is not a success.
	/// </summary>
	[Fact]
	public void DeviceCommandResultV2_WithErrorCode_RoundTripsAsFailure()
	{
		// Arrange
		DeviceCommandResultV2 result = new("bogus", "% Invalid input", OutputTruncated: true, ErrorCode: DeviceErrorCodes.COMMAND_REJECTED, Error: "rejected");

		// Act
		DeviceCommandResultV2 roundTripped = RoundTrip(result);

		// Assert
		Assert.False(roundTripped.IsSuccess());
		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, roundTripped.ErrorCode);
		Assert.True(roundTripped.OutputTruncated);
		Assert.Equal("% Invalid input", roundTripped.Output);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceCommandBatchResultV2"/> round-trips its nested results and aggregate flags.
	/// </summary>
	[Fact]
	public void DeviceCommandBatchResultV2_RoundTrips()
	{
		// Arrange
		DeviceCommandBatchResultV2 result = new(
			[
				new DeviceCommandResultV2("cmd1", "ok"),
				new DeviceCommandResultV2("cmd2", "bad", ErrorCode: DeviceErrorCodes.COMMAND_REJECTED),
			],
			Completed: false,
			Duration: TimeSpan.FromSeconds(3));

		// Act
		DeviceCommandBatchResultV2 roundTripped = RoundTrip(result);

		// Assert
		Assert.Equal(2, roundTripped.Results.Count);
		Assert.Equal("cmd1", roundTripped.Results[0].Command);
		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, roundTripped.Results[1].ErrorCode);
		Assert.False(roundTripped.Completed);
		Assert.False(roundTripped.AllSucceeded());
		Assert.Equal(TimeSpan.FromSeconds(3), roundTripped.Duration);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceCommandBatchResultV2.AllSucceeded"/> is <see langword="true"/> only for a completed, clean sequence.
	/// </summary>
	[Fact]
	public void DeviceCommandBatchResultV2_AllSucceeded_RequiresCompletedAndClean()
	{
		// Arrange
		DeviceCommandResultV2[] clean = [new("a", "x"), new("b", "y")];

		// Act and Assert
		Assert.True(new DeviceCommandBatchResultV2(clean, true).AllSucceeded());
		Assert.False(new DeviceCommandBatchResultV2(clean, false).AllSucceeded());
	}

	/// <summary>
	/// Verifies that <see cref="DeviceProbeResultV2"/> round-trips a successful and a failed probe.
	/// </summary>
	[Fact]
	public void DeviceProbeResultV2_RoundTrips()
	{
		// Arrange
		DeviceProbeResultV2 connected = new(true, "r1.example.net", 22, "cisco_ios", "r1#", "SSH-2.0-Cisco-1.25", "ssh-ed25519", "abc123", Duration: TimeSpan.FromMilliseconds(80));
		DeviceProbeResultV2 failed = new(false, "r2.example.net", 22, ErrorCode: DeviceErrorCodes.AUTH_FAILED, Error: "rejected");

		// Act
		DeviceProbeResultV2 connectedRoundTrip = RoundTrip(connected);
		DeviceProbeResultV2 failedRoundTrip = RoundTrip(failed);

		// Assert
		Assert.True(connectedRoundTrip.Connected);
		Assert.Equal("abc123", connectedRoundTrip.HostKeyFingerprintSha256);
		Assert.Equal("r1#", connectedRoundTrip.Prompt);
		Assert.Null(connectedRoundTrip.ErrorCode);
		Assert.False(failedRoundTrip.Connected);
		Assert.Equal(DeviceErrorCodes.AUTH_FAILED, failedRoundTrip.ErrorCode);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceDetectResultV2"/> round-trips a successful detection (with ranked candidates) and a
	/// failed one.
	/// </summary>
	[Fact]
	public void DeviceDetectResultV2_RoundTrips()
	{
		// Arrange
		DeviceDetectResultV2 connected = new(
			true,
			"r1.example.net",
			22,
			BestMatch: "cisco_ios",
			BestAccuracy: 95,
			Candidates: [new DeviceTypeCandidateV2("cisco_ios", 95), new DeviceTypeCandidateV2("linux", 0)],
			Duration: TimeSpan.FromMilliseconds(450));
		DeviceDetectResultV2 failed = new(false, "r2.example.net", 22, ErrorCode: DeviceErrorCodes.AUTH_FAILED, Error: "rejected");

		// Act
		DeviceDetectResultV2 connectedRoundTrip = RoundTrip(connected);
		DeviceDetectResultV2 failedRoundTrip = RoundTrip(failed);

		// Assert
		Assert.True(connectedRoundTrip.Connected);
		Assert.Equal("cisco_ios", connectedRoundTrip.BestMatch);
		Assert.Equal(95, connectedRoundTrip.BestAccuracy);
		Assert.Equal(connected.Candidates, connectedRoundTrip.Candidates);
		Assert.Null(connectedRoundTrip.ErrorCode);
		Assert.False(failedRoundTrip.Connected);
		Assert.Null(failedRoundTrip.BestMatch);
		Assert.Equal(0, failedRoundTrip.BestAccuracy);
		Assert.Equal(DeviceErrorCodes.AUTH_FAILED, failedRoundTrip.ErrorCode);
	}

	/// <summary>
	/// Verifies that <see cref="PortProfileRequestV2"/> round-trips its override, and that it names no credential: the request carries the connection override only.
	/// </summary>
	[Fact]
	public void PortProfileRequestV2_RoundTrips()
	{
		// Arrange
		PortProfileRequestV2 request = new(new DeviceConnectionOverrideV2("sw1.example.net", 830, "cisco_ios"));

		// Act
		PortProfileRequestV2 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.Connection, result.Connection);
		Assert.Null(RoundTrip(new PortProfileRequestV2()).Connection);
	}

	/// <summary>
	/// Verifies that <see cref="PortProfileResultV2"/> round-trips a profile with every member (the lists, the name pattern, the flags and the excluded device types) and a result that carries no profile, which is
	/// the answer for a platform without one and stays distinct from an empty profile.
	/// </summary>
	[Fact]
	public void PortProfileResultV2_RoundTrips()
	{
		// Arrange
		PortProfileV2 profile = new(
			StatusCommand: "show interfaces {interface}",
			DiagnosticCommands: ["show interfaces {interface}", "show interfaces {interface} status"],
			ShutdownCommands: ["interface {interface}", "shutdown"],
			NoShutdownCommands: ["interface {interface}", "no shutdown"],
			AdminDownPatterns: ["administratively down"],
			OperUpPatterns: ["line protocol is up"],
			ErrDisabledPatterns: ["err-disabled"],
			NotFoundPatterns: ["Invalid input"])
		{
			OperDownPatterns = ["line protocol is down"],
			ManagementInterfacePatterns = ["^mgmt0$"],
			NamePattern = @"^(?<name>\S+) is ",
			CommitAfter = true,
			SharedCandidate = true,
			RequiresExplicitAllow = true,
			SupportsRemediation = false,
			ExceptDeviceTypes = ["cisco_ioswlc"],
		};

		// Act
		PortProfileResultV2 withProfile = RoundTrip(new PortProfileResultV2(profile));
		PortProfileResultV2 withoutProfile = RoundTrip(new PortProfileResultV2());

		// Assert
		Assert.NotNull(withProfile.Profile);
		Assert.Equal(_serializer.Serialize(profile), _serializer.Serialize(withProfile.Profile));
		Assert.Equal(profile.DiagnosticCommands, withProfile.Profile.DiagnosticCommands);
		Assert.Equal(profile.OperDownPatterns, withProfile.Profile.OperDownPatterns);
		Assert.Equal(profile.NamePattern, withProfile.Profile.NamePattern);
		Assert.Equal(profile.ExceptDeviceTypes, withProfile.Profile.ExceptDeviceTypes);
		Assert.True(withProfile.Profile.CommitAfter);
		Assert.True(withProfile.Profile.SharedCandidate);
		Assert.True(withProfile.Profile.RequiresExplicitAllow);
		Assert.False(withProfile.Profile.SupportsRemediation);
		Assert.Null(withoutProfile.Profile);
	}

	/// <summary>
	/// Verifies that the members a profile leaves out take their defaults when the recorded data is read (a profile of an earlier shape, or one a plugin wrote by hand): no link-down pattern, no management pattern, no name
	/// pattern, no flag set, and remediation trusted.
	/// </summary>
	[Fact]
	public void PortProfileV2_WithOnlyTheRequiredMembers_ReadsTheDefaults()
	{
		// Arrange
		const string RECORDED = """{"statusCommand":"show port {interface}","diagnosticCommands":["show port {interface}"],"shutdownCommands":[],"noShutdownCommands":[],"adminDownPatterns":[],"operUpPatterns":[],"errDisabledPatterns":[],"notFoundPatterns":[]}""";

		// Act
		PortProfileV2 profile = (PortProfileV2)_serializer.Deserialize(RECORDED, typeof(PortProfileV2))!;

		// Assert
		Assert.Equal("show port {interface}", profile.StatusCommand);
		Assert.Empty(profile.OperDownPatterns);
		Assert.Empty(profile.ManagementInterfacePatterns);
		Assert.Empty(profile.ExceptDeviceTypes);
		Assert.Null(profile.NamePattern);
		Assert.False(profile.CommitAfter);
		Assert.False(profile.SharedCandidate);
		Assert.False(profile.RequiresExplicitAllow);
		Assert.True(profile.SupportsRemediation);
	}

	/// <summary>
	/// Verifies that a profile is plain data: every member is a string, a flag or a list of strings, so that nothing the history cannot hold (a delegate, a compiled expression) is ever part of it.
	/// </summary>
	[Fact]
	public void PortProfileV2_HoldsOnlyStringsFlagsAndListsOfStrings()
	{
		// Act
		Type[] memberTypes = [.. typeof(PortProfileV2).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(static property => property.Name != "EqualityContract").Select(static property => property.PropertyType)];

		// Assert
		Assert.NotEmpty(memberTypes);
		Assert.All(memberTypes, static type => Assert.True(type == typeof(string) || type == typeof(bool) || type == typeof(IReadOnlyList<string>), type.ToString()));
	}

	/// <summary>
	/// Verifies that <see cref="DeviceConfigResultV2"/> round-trips every member.
	/// </summary>
	[Fact]
	public void DeviceConfigResultV2_RoundTrips()
	{
		// Arrange
		DeviceConfigResultV2 result = new(
			Applied: false,
			Skipped: true,
			ErrorDetected: true,
			ErrorLine: "bogus command",
			Output: "% Invalid input",
			OutputTruncated: true,
			Saved: true,
			Committed: true,
			RolledBack: true,
			RollbackError: "line rejected",
			Duration: TimeSpan.FromSeconds(2))
		{
			RetainedLineCount = 0,
		};

		// Act
		DeviceConfigResultV2 roundTripped = RoundTrip(result);

		// Assert
		Assert.False(roundTripped.Applied);
		Assert.True(roundTripped.Skipped);
		Assert.True(roundTripped.ErrorDetected);
		Assert.Equal("bogus command", roundTripped.ErrorLine);
		Assert.Equal("% Invalid input", roundTripped.Output);
		Assert.True(roundTripped.OutputTruncated);
		Assert.True(roundTripped.Saved);
		Assert.True(roundTripped.Committed);
		Assert.True(roundTripped.RolledBack);
		Assert.Equal("line rejected", roundTripped.RollbackError);
		Assert.Equal(TimeSpan.FromSeconds(2), roundTripped.Duration);
		Assert.Equal(0, roundTripped.RetainedLineCount);
	}

	/// <summary>
	/// Verifies that the retained line count is additive: a result without it (a worker that predates it, or a push that was not rejected at a line) reads as
	/// <see langword="null"/>, which is not <c>0</c>, and a payload that a worker of the first release wrote (no such member) still deserializes.
	/// </summary>
	[Fact]
	public void DeviceConfigResultV2_WithoutARetainedLineCount_ReadsAsUnknown()
	{
		// Arrange
		DeviceConfigResultV2 legacy = (DeviceConfigResultV2)_serializer.Deserialize("""{"applied":false,"errorDetected":true,"linesSent":3}""", typeof(DeviceConfigResultV2))!;

		// Act
		DeviceConfigResultV2 roundTripped = RoundTrip(new DeviceConfigResultV2(Applied: true));

		// Assert
		Assert.Null(roundTripped.RetainedLineCount);
		Assert.Null(legacy.RetainedLineCount);
		Assert.Equal(3, legacy.LinesSent);
		Assert.True(legacy.ErrorDetected);
	}

	/// <summary>
	/// Verifies that the discard flag is the next unused bit of <see cref="DeviceConfigOptions"/> (a persisted value never changes meaning), that it combines with the other flags,
	/// and that a request that predates it (no such bit) deserializes without it.
	/// </summary>
	[Fact]
	public void DeviceConfigOptions_DiscardCandidateOnError_IsTheNextBitAndAdditive()
	{
		// Arrange
		DeviceConfigOptions[] flags = [.. Enum.GetValues<DeviceConfigOptions>().Where(static value => value != DeviceConfigOptions.None)];

		// Act: 48 = SaveAfter (1<<4) | CommitAfter (1<<5), the numeric form a legacy payload (or one from before the
		// string-enum wire format) would carry -- System.Text.Json's enum converter accepts a bare number for a
		// flags enum even with JsonStringEnumConverter registered, so this still round-trips like the typeless converter of the Durable Task layer did.
		DeviceConfigRequestV2 legacy = (DeviceConfigRequestV2)_serializer.Deserialize("""{"commands":["a"],"options":48}""", typeof(DeviceConfigRequestV2))!;

		// Assert
		Assert.Equal(1 << 7, (int)DeviceConfigOptions.DiscardCandidateOnError);
		Assert.Equal(flags.Length, flags.Select(static value => (int)value).Distinct().Count());
		Assert.All(flags, static value => Assert.Equal(1, int.PopCount((int)value)));
		Assert.Equal(DeviceConfigOptions.SaveAfter | DeviceConfigOptions.CommitAfter, legacy.Options);
		Assert.False(legacy.Options.HasFlag(DeviceConfigOptions.DiscardCandidateOnError));
	}

	/// <summary>
	/// Verifies that <see cref="DeviceConfigSnapshotV2"/> round-trips, including non-default flag values.
	/// </summary>
	[Fact]
	public void DeviceConfigSnapshotV2_RoundTrips()
	{
		// Arrange
		DeviceConfigSnapshotV2 snapshot = new(
			"hostname r1",
			new string('a', 64),
			DeviceConfigSource.Startup,
			Redacted: false,
			Truncated: true,
			Length: 12_345,
			Duration: TimeSpan.FromSeconds(1));

		// Act
		DeviceConfigSnapshotV2 roundTripped = RoundTrip(snapshot);

		// Assert
		Assert.Equal("hostname r1", roundTripped.Text);
		Assert.Equal(new string('a', 64), roundTripped.Sha256);
		Assert.Equal(DeviceConfigSource.Startup, roundTripped.Source);
		Assert.False(roundTripped.Redacted);
		Assert.True(roundTripped.Truncated);
		Assert.Equal(12_345, roundTripped.Length);
	}

	/// <summary>
	/// Verifies that the save and commit results round-trip.
	/// </summary>
	[Fact]
	public void DeviceConfigSaveAndCommitResultsV2_RoundTrip()
	{
		// Act
		DeviceConfigSaveResultV2 saved = RoundTrip(new DeviceConfigSaveResultV2(true, TimeSpan.FromSeconds(4)));
		DeviceConfigCommitResultV2 committed = RoundTrip(new DeviceConfigCommitResultV2(true, TimeSpan.FromSeconds(5)));

		// Assert
		Assert.True(saved.Saved);
		Assert.Equal(TimeSpan.FromSeconds(4), saved.Duration);
		Assert.True(committed.Committed);
		Assert.Equal(TimeSpan.FromSeconds(5), committed.Duration);
	}

	/// <summary>
	/// Verifies that the <c>AdditionalData</c> bag a step puts in its result is restored on read (as <see cref="JsonElement"/> values), so it reaches the workflow, and that an input with no
	/// entries reads back with an empty bag.
	/// </summary>
	[Fact]
	public void DeviceDtos_RoundTripTheAdditionalDataBag()
	{
		// Arrange
		DeviceConfigSaveResultV2 saved = new(true, TimeSpan.FromSeconds(4));
		saved.AdditionalData["attempts"] = 2;
		saved.AdditionalData["note"] = "retried once";

		// Act
		DeviceConfigSaveResultV2 savedBack = RoundTrip(saved);
		DeviceConfigCommitRequestV2 commitBack = RoundTrip(new DeviceConfigCommitRequestV2());

		// Assert
		Assert.True(savedBack.Saved);
		Assert.Equal(2, Assert.IsType<JsonElement>(savedBack.AdditionalData["attempts"]).GetInt32());
		Assert.Equal("retried once", Assert.IsType<JsonElement>(savedBack.AdditionalData["note"]).GetString());
		Assert.NotNull(commitBack.AdditionalData);
		Assert.Empty(commitBack.AdditionalData);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceFileTransferResultV2"/> round-trips.
	/// </summary>
	[Fact]
	public void DeviceFileTransferResultV2_RoundTrips()
	{
		// Arrange
		DeviceFileTransferResultV2 result = new("flash:/image.bin", "images/image.bin", 4096, "deadbeef", Verified: true, Skipped: true, Duration: TimeSpan.FromSeconds(9));

		// Act
		DeviceFileTransferResultV2 roundTripped = RoundTrip(result);

		// Assert
		Assert.Equal(result.RemotePath, roundTripped.RemotePath);
		Assert.Equal(result.LocalPath, roundTripped.LocalPath);
		Assert.Equal(4096, roundTripped.ByteCount);
		Assert.Equal("deadbeef", roundTripped.Sha256);
		Assert.True(roundTripped.Verified);
		Assert.True(roundTripped.Skipped);
	}

	#endregion

	#region Shared

	/// <summary>
	/// Verifies that <see cref="DeviceTargetV2"/> round-trips, including its tags.
	/// </summary>
	[Fact]
	public void DeviceTargetV2_RoundTrips()
	{
		// Arrange
		DeviceTargetV2 target = new("r1", "10.0.0.1", 830, "juniper_junos", "prod-core", "fra1", "edge")
		{
			Tags = new Dictionary<string, string> { ["owner"] = "netops", ["tier"] = "1" },
		};

		// Act
		DeviceTargetV2 result = RoundTrip(target);

		// Assert
		Assert.Equal("r1", result.Name);
		Assert.Equal("10.0.0.1", result.Host);
		Assert.Equal(830, result.Port);
		Assert.Equal("juniper_junos", result.DeviceType);
		Assert.Equal("prod-core", result.ServiceKey);
		Assert.Equal("fra1", result.Site);
		Assert.Equal("edge", result.Role);
		Assert.Equal("netops", result.Tags["owner"]);
		Assert.Equal("1", result.Tags["tier"]);
	}

	/// <summary>
	/// Verifies that a <see cref="DeviceTargetV2"/> without tags deserializes with an empty, non-null tag dictionary.
	/// </summary>
	[Fact]
	public void DeviceTargetV2_WithoutTags_RoundTripsWithEmptyTags()
	{
		// Act
		DeviceTargetV2 result = RoundTrip(new DeviceTargetV2("r1", "10.0.0.1"));

		// Assert
		Assert.NotNull(result.Tags);
		Assert.Empty(result.Tags);
		Assert.Null(result.ServiceKey);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceParsedRecordV2"/> round-trips scalar and list values.
	/// </summary>
	[Fact]
	public void DeviceParsedRecordV2_RoundTrips()
	{
		// Arrange
		DeviceParsedRecordV2 record = new(
			new Dictionary<string, string> { ["HOSTNAME"] = "r1" },
			new Dictionary<string, List<string>> { ["SERIAL"] = ["A", "B"] });

		// Act
		DeviceParsedRecordV2 result = RoundTrip(record);

		// Assert
		Assert.Equal("r1", result.Values["HOSTNAME"]);
		Assert.Equal(["A", "B"], result.ListValues["SERIAL"]);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceConfigGuardV2"/> round-trips.
	/// </summary>
	[Fact]
	public void DeviceConfigGuardV2_RoundTrips()
	{
		// Arrange
		DeviceConfigGuardV2 guard = new("show run | include ntp", "ntp server 10.0.0.9", "ntp");

		// Act
		DeviceConfigGuardV2 result = RoundTrip(guard);

		// Assert
		Assert.Equal(guard, result);
	}

	#endregion

	#region Failure data

	/// <summary>
	/// Verifies that the failure category and the retry flag of a command result survive the round trip with non-default values, and that a result without a failure keeps both unset (the members are nullable,
	/// so a successful result does not claim an unknown failure that cannot be retried).
	/// </summary>
	[Fact]
	public void DeviceCommandResultV2_FailureData_RoundTrips()
	{
		// Arrange
		DeviceCommandResultV2 failed = new("show version", ErrorCode: DeviceErrorCodes.TIMEOUT, Error: "no prompt") { FailureKind = DeviceFailureKind.ReadTimeout, IsRetriable = true };
		DeviceCommandResultV2 succeeded = new("show version", "ok");

		// Act
		DeviceCommandResultV2 failedBack = RoundTrip(failed);
		DeviceCommandResultV2 succeededBack = RoundTrip(succeeded);

		// Assert
		Assert.Equal(DeviceFailureKind.ReadTimeout, failedBack.FailureKind);
		Assert.True(failedBack.IsRetriable);
		Assert.Null(succeededBack.FailureKind);
		Assert.Null(succeededBack.IsRetriable);
	}

	/// <summary>
	/// Verifies that the failure data of the probe and the detection results, which report a transport failure instead of raising it, survive the round trip, including the category the step adds itself.
	/// </summary>
	[Fact]
	public void ProbeAndDetectResults_FailureData_RoundTrips()
	{
		// Arrange
		DeviceProbeResultV2 probe = new(false, "10.0.0.5", 22, ErrorCode: DeviceErrorCodes.AUTH_FAILED, Error: "rejected") { FailureKind = DeviceFailureKind.AuthenticationFailed, IsRetriable = false };
		DeviceDetectResultV2 detect = new(false, "10.0.0.5", 22, ErrorCode: DeviceErrorCodes.TIMEOUT, Error: "too slow") { FailureKind = DeviceFailureKind.StepTimeout, IsRetriable = true };

		// Act
		DeviceProbeResultV2 probeBack = RoundTrip(probe);
		DeviceDetectResultV2 detectBack = RoundTrip(detect);

		// Assert
		Assert.Equal(DeviceFailureKind.AuthenticationFailed, probeBack.FailureKind);
		Assert.False(probeBack.IsRetriable);
		Assert.Equal(DeviceFailureKind.StepTimeout, detectBack.FailureKind);
		Assert.True(detectBack.IsRetriable);
	}

	/// <summary>
	/// Verifies that the three-state rollback outcome of a configuration result survives the round trip with each value, next to the booleans it refines, and that the result keeps them consistent as the
	/// worker fills them.
	/// </summary>
	/// <param name="rollback">The outcome.</param>
	/// <param name="attempted">Whether rollback lines were sent.</param>
	[Theory]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, false)]
	[InlineData(NetTillerRollbackOutcome.RolledBack, true)]
	[InlineData(NetTillerRollbackOutcome.Unknown, true)]
	[InlineData(NetTillerRollbackOutcome.Unknown, false)]
	public void DeviceConfigResultV2_RollbackOutcome_RoundTrips(NetTillerRollbackOutcome rollback, bool attempted)
	{
		// Arrange
		DeviceConfigResultV2 result = new(Applied: false, ErrorDetected: true, ErrorLine: "bogus", RolledBack: rollback == NetTillerRollbackOutcome.RolledBack)
		{
			Rollback = rollback,
			RollbackAttempted = attempted,
			FailureKind = DeviceFailureKind.ConfigRejected,
			IsRetriable = false,
		};

		// Act
		DeviceConfigResultV2 back = RoundTrip(result);

		// Assert
		Assert.Equal(rollback, back.Rollback);
		Assert.Equal(attempted, back.RollbackAttempted);
		Assert.Equal(rollback == NetTillerRollbackOutcome.RolledBack, back.RolledBack);
		Assert.Equal(DeviceFailureKind.ConfigRejected, back.FailureKind);
		Assert.False(back.IsRetriable);
	}

	/// <summary>
	/// Verifies that a configuration result that does not report a rejection leaves the failure data unset, and reads as nothing to undo.
	/// </summary>
	[Fact]
	public void DeviceConfigResultV2_WithoutARejection_HasNoFailureDataAndNothingToUndo()
	{
		// Act
		DeviceConfigResultV2 back = RoundTrip(new DeviceConfigResultV2(Applied: true));

		// Assert
		Assert.Null(back.FailureKind);
		Assert.Null(back.IsRetriable);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, back.Rollback);
	}

	/// <summary>
	/// Verifies that the failure kinds of the results are a stable, documented list: the mirrored library categories keep their values, and the one member of the step layer is outside that range.
	/// </summary>
	[Fact]
	public void DeviceFailureKind_HasTheDocumentedValues()
	{
		// Act
		(string Name, int Value)[] values = [.. Enum.GetValues<DeviceFailureKind>().Select(static kind => (kind.ToString(), (int)kind))];

		// Assert
		Assert.Equal(
			[
				("Unknown", 0), ("ConnectFailed", 1), ("ConnectTimeout", 2), ("AuthenticationFailed", 3), ("HostKeyRejected", 4), ("ReadFailed", 5), ("ReadTimeout", 6), ("OutputLimitExceeded", 7),
				("PromptNotFound", 8), ("ModeChangeFailed", 9), ("ConfigRejected", 10), ("CommitOutcomeUnknown", 11), ("DeviceBusy", 12), ("Unsupported", 13), ("FileTransferFailed", 14), ("LeaseStoreUnavailable", 15), ("LockoutGuard", 16), ("StepTimeout", 100),
			],
			values);
	}

	#endregion
}
