// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities;

/// <summary>
/// Tests of the shape of the contract of the RESTCONF activities: the fixed names and versions, the interface that declares them, the members of each record and the rules every record keeps (sealed, derived from the base types of Durable Task
/// inputs and results, new members only <c>init</c>), that no type name clashes with a type of the workflow twin, and that the contract stands on the Durable Task contracts alone.
/// </summary>
/// <remarks>
/// A shape that is wrong only shows at run time, in the middle of a replay, so the shape is pinned here with fixed text, not with a value read from the type under test. The expectations come from the design of the activities (the names of RFC 8040
/// operations and the step names of the pack, which the activities share) and from the conventions of the other activity contracts of the repository. The members are the same as those of the records of the workflow steps, which the golden-file tests
/// of the serialization prove from the other side: the same JSON means the same members.
/// </remarks>
public sealed class RestConfActivityContractTests
{
	private static string[] PropertyNames(Type type)
		=> [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(static property => property.Name).Where(static name => name != "EqualityContract").Order(StringComparer.Ordinal)];

	/// <summary>
	/// Verifies the fixed names and versions of the six activities, which are never edited once released and are the same as the names of the steps, and that each passes the name policy of the engine layers for the pack <c>RestConf</c>.
	/// </summary>
	/// <param name="name">The name that the constant holds.</param>
	/// <param name="constant">The value of the name constant.</param>
	/// <param name="version">The value of the version constant.</param>
	[Theory]
	[InlineData("RestConf/Get", RestConfActivityConstants.ACT_GET_NAME, RestConfActivityConstants.ACT_GET_VERSION)]
	[InlineData("RestConf/Put", RestConfActivityConstants.ACT_PUT_NAME, RestConfActivityConstants.ACT_PUT_VERSION)]
	[InlineData("RestConf/Patch", RestConfActivityConstants.ACT_PATCH_NAME, RestConfActivityConstants.ACT_PATCH_VERSION)]
	[InlineData("RestConf/Post", RestConfActivityConstants.ACT_POST_NAME, RestConfActivityConstants.ACT_POST_VERSION)]
	[InlineData("RestConf/Delete", RestConfActivityConstants.ACT_DELETE_NAME, RestConfActivityConstants.ACT_DELETE_VERSION)]
	[InlineData("RestConf/GetCapabilities", RestConfActivityConstants.ACT_GET_CAPABILITIES_NAME, RestConfActivityConstants.ACT_GET_CAPABILITIES_VERSION)]
	public void Constants_HoldTheFixedNamesAndVersions_AndPassTheNamePolicy(string name, string constant, string version)
	{
		// Act
		IReadOnlyList<string> problems = ContributedNames.Validate("RestConf", constant, version);

		// Assert
		Assert.Equal(name, constant);
		Assert.Equal("V1", version);
		Assert.Empty(problems);
	}

	/// <summary>
	/// Verifies the limit of the body of a write, which is part of the contract and the same as the limit of the steps: a request is kept in the orchestration history, so the body is bounded.
	/// </summary>
	[Fact]
	public void MaxBodyLength_Is262144Characters() => Assert.Equal(262_144, RestConfActivityConstants.MAX_BODY_LENGTH);

	/// <summary>
	/// Verifies that the interface declares the six activities and no other method, each with the name and version of its constants, a request of its own type, a result of its own type and no other parameter: the Durable Task worker passes
	/// no cancellation token to an activity.
	/// </summary>
	[Fact]
	public void Interface_DeclaresTheSixActivities_WithTheirNamesVersionsAndTypes()
	{
		// Arrange
		(string Method, string Name, string Version, Type Request, Type Result)[] expected =
		[
			("GetAsync", "RestConf/Get", "V1", typeof(RestConfGetActivityRequestV1), typeof(RestConfGetActivityResultV1)),
			("PutAsync", "RestConf/Put", "V1", typeof(RestConfPutActivityRequestV1), typeof(RestConfPutActivityResultV1)),
			("PatchAsync", "RestConf/Patch", "V1", typeof(RestConfPatchActivityRequestV1), typeof(RestConfPatchActivityResultV1)),
			("PostAsync", "RestConf/Post", "V1", typeof(RestConfPostActivityRequestV1), typeof(RestConfPostActivityResultV1)),
			("DeleteAsync", "RestConf/Delete", "V1", typeof(RestConfDeleteActivityRequestV1), typeof(RestConfDeleteActivityResultV1)),
			("GetCapabilitiesAsync", "RestConf/GetCapabilities", "V1", typeof(RestConfGetCapabilitiesActivityRequestV1), typeof(RestConfGetCapabilitiesActivityResultV1)),
		];

		// Act
		MethodInfo[] methods = [.. typeof(IRestConfActivities).GetMethods().OrderBy(static method => method.Name, StringComparer.Ordinal)];

		// Assert
		Assert.Equal([.. expected.Select(static row => row.Method).Order(StringComparer.Ordinal)], [.. methods.Select(static method => method.Name)]);
		foreach ((string method, string name, string version, Type request, Type result) in expected)
		{
			MethodInfo declared = Assert.Single(methods, candidate => candidate.Name == method);
			ActivityAttribute attribute = Assert.IsType<ActivityAttribute>(Assert.Single(declared.GetCustomAttributes(typeof(ActivityAttribute), inherit: false)));

			Assert.Equal(name, attribute.Name);
			Assert.Equal(version, attribute.Version);
			Assert.Equal(typeof(Task<>).MakeGenericType(result), declared.ReturnType);
			Assert.Equal([request], [.. declared.GetParameters().Select(static parameter => parameter.ParameterType)]);
		}
	}

	/// <summary>
	/// Verifies the members of each record, so that no member is added, renamed or dropped without this list changing: the members of the record, the bag of additional data that every input and result has, and nothing that could hold a credential.
	/// The lists are those of the records of the workflow steps.
	/// </summary>
	/// <param name="type">The record.</param>
	/// <param name="members">The expected public members in ordinal order, separated by commas.</param>
	[Theory]
	[InlineData(typeof(RestConfGetActivityRequestV1), "AdditionalData,Connection,Datastore,Encoding,Path")]
	[InlineData(typeof(RestConfPutActivityRequestV1), "AdditionalData,Body,Connection,Datastore,DryRun,Encoding,IfMatch,Path")]
	[InlineData(typeof(RestConfPatchActivityRequestV1), "AdditionalData,Body,Connection,Datastore,DryRun,Encoding,IfMatch,Path")]
	[InlineData(typeof(RestConfPostActivityRequestV1), "AdditionalData,Body,Connection,Datastore,DryRun,Encoding,IfMatch,Path")]
	[InlineData(typeof(RestConfDeleteActivityRequestV1), "AdditionalData,Connection,Datastore,DryRun,Encoding,IfMatch,IgnoreMissing,Path")]
	[InlineData(typeof(RestConfGetCapabilitiesActivityRequestV1), "AdditionalData,Connection")]
	[InlineData(typeof(RestConfGetActivityResultV1), "AdditionalData,Body,ETag,Encoding,Found,StatusCode")]
	[InlineData(typeof(RestConfPutActivityResultV1), "AdditionalData,Body,ETag,Encoding,Executed,PlannedText,StatusCode")]
	[InlineData(typeof(RestConfPatchActivityResultV1), "AdditionalData,Body,ETag,Encoding,Executed,PlannedText,StatusCode")]
	[InlineData(typeof(RestConfPostActivityResultV1), "AdditionalData,Body,ETag,Encoding,Executed,Location,PlannedText,StatusCode")]
	[InlineData(typeof(RestConfDeleteActivityResultV1), "AdditionalData,AlreadyMissing,Executed,PlannedText,StatusCode")]
	[InlineData(typeof(RestConfGetCapabilitiesActivityResultV1), "AdditionalData,Capabilities,Datastores,Modules,Truncated,YangLibraryVersion")]
	[InlineData(typeof(RestConfActivityModuleV1), "Name,Namespace,Revision")]
	public void Record_ExposesExactlyTheDocumentedMembers(Type type, string members)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(type);
		ArgumentNullException.ThrowIfNull(members);

		// Act
		string[] names = PropertyNames(type);

		// Assert
		Assert.Equal(members.Split(','), names);
	}

	/// <summary>
	/// Verifies that the contract holds exactly these records and this enumeration: a type that is added needs a golden file in the workflow satellite, a case here and a twin there.
	/// </summary>
	[Fact]
	public void Contract_HoldsExactlyTheDocumentedTypes()
	{
		// Act
		string[] names = [.. RestConfActivityContracts.Types.Keys.Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(
			[
				"RestConfActivityEncoding",
				"RestConfActivityModuleV1",
				"RestConfDeleteActivityRequestV1",
				"RestConfDeleteActivityResultV1",
				"RestConfGetActivityRequestV1",
				"RestConfGetActivityResultV1",
				"RestConfGetCapabilitiesActivityRequestV1",
				"RestConfGetCapabilitiesActivityResultV1",
				"RestConfPatchActivityRequestV1",
				"RestConfPatchActivityResultV1",
				"RestConfPostActivityRequestV1",
				"RestConfPostActivityResultV1",
				"RestConfPutActivityRequestV1",
				"RestConfPutActivityResultV1",
			],
			names);
		Assert.Equal(6, RestConfActivityContracts.Requests.Count);
		Assert.Equal(6, RestConfActivityContracts.Results.Count);
	}

	/// <summary>
	/// Verifies that no public type of the contract has a name with <c>Step</c> in it, and that every name has <c>Activity</c> or is the interface or the constants: a host that references both satellites imports the namespaces of both, and the names of
	/// the two sets never meet. (The workflow twin names its types with <c>Step</c>; the names of the activities and of the steps stay the same, the names of the types do not.)
	/// </summary>
	[Fact]
	public void PublicTypeNames_NeverClashWithTheNamesOfTheWorkflowTwin()
	{
		// Act
		string[] names = [.. typeof(IRestConfActivities).Assembly.GetExportedTypes().Select(static type => type.Name)];

		// Assert
		Assert.NotEmpty(names);
		Assert.DoesNotContain(names, static name => name.Contains("Step", StringComparison.Ordinal));
		Assert.All(names, static name => Assert.Contains("Activit", name, StringComparison.Ordinal));
		Assert.Equal("GoldBull.NetTiller.Protocol.RestConf.DTFx", typeof(IRestConfActivities).Namespace);
	}

	/// <summary>
	/// Verifies the rules that every record of the contract keeps: it is sealed, a top-level request derives the base type of the Durable Task inputs and a top-level result its base type for results, and no property has a public setter that is not
	/// <c>init</c>, so that a member that is added later is additive and a record never changes after it was read from the history.
	/// </summary>
	[Fact]
	public void Records_AreSealed_DeriveTheDurableTaskBaseTypes_AndHaveOnlyInitSetters()
	{
		// Act
		List<string> problems = [];
		foreach (Type type in RestConfActivityContracts.Types.Values.Where(static type => !type.IsEnum))
		{
			if (!type.IsSealed)
			{
				problems.Add($"{type.Name} is not sealed");
			}

			if (type.Name.EndsWith("ActivityRequestV1", StringComparison.Ordinal) && type.BaseType != typeof(BaseInput))
			{
				problems.Add($"{type.Name} does not derive BaseInput");
			}

			if (type.Name.EndsWith("ActivityResultV1", StringComparison.Ordinal) && type.BaseType != typeof(BaseResult))
			{
				problems.Add($"{type.Name} does not derive BaseResult");
			}

			foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(static property => property.GetSetMethod() is not null))
			{
				bool isInit = property.SetMethod!.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit));
				if (!isInit)
				{
					problems.Add($"{type.Name}.{property.Name} has a setter that is not init");
				}
			}
		}

		// Assert
		Assert.Empty(problems);
	}

	/// <summary>
	/// Verifies that every request has the optional override of the connection target as its connection, typed as the override record of the Durable Task contracts and not as the record that describes a device of a fleet.
	/// </summary>
	[Fact]
	public void EveryRequest_HasTheConnectionOverride_AsItsOnlyWayToNameAnotherTarget()
	{
		// Act
		List<string> problems = [];
		foreach (Type request in RestConfActivityContracts.Requests)
		{
			PropertyInfo? connection = request.GetProperty("Connection");
			if (connection is null || connection.PropertyType != typeof(DeviceConnectionOverrideV2))
			{
				problems.Add(request.Name);
			}
		}

		// Assert
		Assert.Empty(problems);
		Assert.Equal(["DeviceType", "EnterSequence", "Host", "Port"], PropertyNames(typeof(DeviceConnectionOverrideV2)));
	}

	/// <summary>
	/// Verifies the two values of the encoding, as text and as numbers: the names are written to the orchestration history and the numbers are what a default value is, so neither is renumbered.
	/// </summary>
	[Fact]
	public void Encoding_HasTheTwoFixedValues()
	{
		// Assert
		Assert.Equal(["Json", "Xml"], Enum.GetNames<RestConfActivityEncoding>());
		Assert.Equal(0, (int)RestConfActivityEncoding.Json);
		Assert.Equal(1, (int)RestConfActivityEncoding.Xml);
	}

	/// <summary>
	/// Verifies that the contract project stands on the Durable Task contracts alone: its assembly references neither <c>NetTiller.Core</c>, nor the RESTCONF package, nor a workflow assembly, so a client can start an orchestration that calls an
	/// activity without the implementation and without an engine of the other kind.
	/// </summary>
	[Fact]
	public void ContractAssembly_ReferencesNeitherNetTillerCoreNorTheRestConfPackageNorAWorkflowAssembly()
	{
		// Act
		string[] referenced = [.. typeof(IRestConfActivities).Assembly.GetReferencedAssemblies().Select(static name => name.Name!)];

		// Assert
		Assert.Contains("GoldBull.DTFx.Core", referenced);
		Assert.Contains("GoldBull.NetTiller.DTFx.Abstractions", referenced);
		Assert.DoesNotContain("GoldBull.NetTiller.Core", referenced);
		Assert.DoesNotContain("GoldBull.NetTiller.Protocol.RestConf", referenced);
		Assert.DoesNotContain(referenced, static name => name.Contains("Workflow", StringComparison.Ordinal));
	}
}
