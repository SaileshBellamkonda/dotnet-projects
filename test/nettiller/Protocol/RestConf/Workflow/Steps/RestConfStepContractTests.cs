// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Protocol.RestConf.Workflow.Steps;

/// <summary>
/// Tests of the shape of the contract of the RESTCONF steps: the fixed names and versions, the interface that declares them, the members of each record and the rules every record keeps (sealed, derived from the engine's base type, new members
/// only <c>init</c>), and that the contract stands on the workflow contracts alone.
/// </summary>
/// <remarks>
/// A shape that is wrong only shows at run time, in the middle of a replay, so the shape is pinned here with fixed text, not with a value read from the type under test. The expectations come from the design of the steps (the names of RFC 8040
/// operations and the step names of the pack) and from the conventions of the other step contracts of the repository.
/// </remarks>
public sealed class RestConfStepContractTests
{
	private static string[] PropertyNames(Type type)
		=> [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(static property => property.Name).Where(static name => name != "EqualityContract").Order(StringComparer.Ordinal)];

	/// <summary>
	/// Verifies the fixed names and versions of the six steps, which are never edited once released, and that each passes the name policy of the engine layers for the pack <c>RestConf</c>.
	/// </summary>
	/// <param name="name">The name that the constant holds.</param>
	/// <param name="constant">The value of the name constant.</param>
	/// <param name="version">The value of the version constant.</param>
	[Theory]
	[InlineData("RestConf/Get", RestConfStepConstants.STEP_GET_NAME, RestConfStepConstants.STEP_GET_VERSION)]
	[InlineData("RestConf/Put", RestConfStepConstants.STEP_PUT_NAME, RestConfStepConstants.STEP_PUT_VERSION)]
	[InlineData("RestConf/Patch", RestConfStepConstants.STEP_PATCH_NAME, RestConfStepConstants.STEP_PATCH_VERSION)]
	[InlineData("RestConf/Post", RestConfStepConstants.STEP_POST_NAME, RestConfStepConstants.STEP_POST_VERSION)]
	[InlineData("RestConf/Delete", RestConfStepConstants.STEP_DELETE_NAME, RestConfStepConstants.STEP_DELETE_VERSION)]
	[InlineData("RestConf/GetCapabilities", RestConfStepConstants.STEP_GET_CAPABILITIES_NAME, RestConfStepConstants.STEP_GET_CAPABILITIES_VERSION)]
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
	/// Verifies the limit of the body of a write, which is part of the contract: a request is kept in the workflow history, so the body is bounded.
	/// </summary>
	[Fact]
	public void MaxBodyLength_Is262144Characters() => Assert.Equal(262_144, RestConfStepConstants.MAX_BODY_LENGTH);

	/// <summary>
	/// Verifies that the interface declares the six steps and no other method, each with the name and version of its constants, a request of its own type, a result of its own type and a cancellation token.
	/// </summary>
	[Fact]
	public void Interface_DeclaresTheSixSteps_WithTheirNamesVersionsAndTypes()
	{
		// Arrange
		(string Method, string Name, string Version, Type Request, Type Result)[] expected =
		[
			("GetAsync", "RestConf/Get", "V1", typeof(RestConfGetStepRequestV1), typeof(RestConfGetStepResultV1)),
			("PutAsync", "RestConf/Put", "V1", typeof(RestConfPutStepRequestV1), typeof(RestConfPutStepResultV1)),
			("PatchAsync", "RestConf/Patch", "V1", typeof(RestConfPatchStepRequestV1), typeof(RestConfPatchStepResultV1)),
			("PostAsync", "RestConf/Post", "V1", typeof(RestConfPostStepRequestV1), typeof(RestConfPostStepResultV1)),
			("DeleteAsync", "RestConf/Delete", "V1", typeof(RestConfDeleteStepRequestV1), typeof(RestConfDeleteStepResultV1)),
			("GetCapabilitiesAsync", "RestConf/GetCapabilities", "V1", typeof(RestConfGetCapabilitiesStepRequestV1), typeof(RestConfGetCapabilitiesStepResultV1)),
		];

		// Act
		MethodInfo[] methods = [.. typeof(IRestConfSteps).GetMethods().OrderBy(static method => method.Name, StringComparer.Ordinal)];

		// Assert
		Assert.Equal([.. expected.Select(static row => row.Method).Order(StringComparer.Ordinal)], [.. methods.Select(static method => method.Name)]);
		foreach ((string method, string name, string version, Type request, Type result) in expected)
		{
			MethodInfo declared = Assert.Single(methods, candidate => candidate.Name == method);
			StepAttribute attribute = Assert.IsType<StepAttribute>(Assert.Single(declared.GetCustomAttributes(typeof(StepAttribute), inherit: false)));
			ParameterInfo[] parameters = declared.GetParameters();

			Assert.Equal(name, attribute.Name);
			Assert.Equal(version, attribute.Version);
			Assert.Equal(typeof(Task<>).MakeGenericType(result), declared.ReturnType);
			Assert.Equal([request, typeof(CancellationToken)], [.. parameters.Select(static parameter => parameter.ParameterType)]);
			Assert.True(parameters[1].IsOptional);
		}
	}

	/// <summary>
	/// Verifies the members of each record, so that no member is added, renamed or dropped without this list changing: the members of the record, the bag of additional data that every input and result has, and nothing that could hold a credential.
	/// </summary>
	/// <param name="type">The record.</param>
	/// <param name="members">The expected public members in ordinal order, separated by commas.</param>
	[Theory]
	[InlineData(typeof(RestConfGetStepRequestV1), "AdditionalData,Connection,Datastore,Encoding,Path")]
	[InlineData(typeof(RestConfPutStepRequestV1), "AdditionalData,Body,Connection,Datastore,DryRun,Encoding,IfMatch,Path")]
	[InlineData(typeof(RestConfPatchStepRequestV1), "AdditionalData,Body,Connection,Datastore,DryRun,Encoding,IfMatch,Path")]
	[InlineData(typeof(RestConfPostStepRequestV1), "AdditionalData,Body,Connection,Datastore,DryRun,Encoding,IfMatch,Path")]
	[InlineData(typeof(RestConfDeleteStepRequestV1), "AdditionalData,Connection,Datastore,DryRun,Encoding,IfMatch,IgnoreMissing,Path")]
	[InlineData(typeof(RestConfGetCapabilitiesStepRequestV1), "AdditionalData,Connection")]
	[InlineData(typeof(RestConfGetStepResultV1), "AdditionalData,Body,ETag,Encoding,Found,StatusCode")]
	[InlineData(typeof(RestConfPutStepResultV1), "AdditionalData,Body,ETag,Encoding,Executed,PlannedText,StatusCode")]
	[InlineData(typeof(RestConfPatchStepResultV1), "AdditionalData,Body,ETag,Encoding,Executed,PlannedText,StatusCode")]
	[InlineData(typeof(RestConfPostStepResultV1), "AdditionalData,Body,ETag,Encoding,Executed,Location,PlannedText,StatusCode")]
	[InlineData(typeof(RestConfDeleteStepResultV1), "AdditionalData,AlreadyMissing,Executed,PlannedText,StatusCode")]
	[InlineData(typeof(RestConfGetCapabilitiesStepResultV1), "AdditionalData,Capabilities,Datastores,Modules,Truncated,YangLibraryVersion")]
	[InlineData(typeof(RestConfStepModuleV1), "Name,Namespace,Revision")]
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
	/// Verifies that the contract holds exactly these records and this enumeration: a type that is added needs a golden file, a case here and a decision about its name in the Durable Task twin.
	/// </summary>
	[Fact]
	public void Contract_HoldsExactlyTheDocumentedTypes()
	{
		// Act
		string[] names = [.. RestConfStepContracts.Types.Keys.Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(
			[
				"RestConfDeleteStepRequestV1",
				"RestConfDeleteStepResultV1",
				"RestConfGetCapabilitiesStepRequestV1",
				"RestConfGetCapabilitiesStepResultV1",
				"RestConfGetStepRequestV1",
				"RestConfGetStepResultV1",
				"RestConfPatchStepRequestV1",
				"RestConfPatchStepResultV1",
				"RestConfPostStepRequestV1",
				"RestConfPostStepResultV1",
				"RestConfPutStepRequestV1",
				"RestConfPutStepResultV1",
				"RestConfStepEncoding",
				"RestConfStepModuleV1",
			],
			names);
		Assert.Equal(6, RestConfStepContracts.Requests.Count);
		Assert.Equal(6, RestConfStepContracts.Results.Count);
	}

	/// <summary>
	/// Verifies the rules that every record of the contract keeps: it is sealed, a top-level request derives the base type of the engine's inputs and a top-level result its base type for results, and no property has a public setter that is not
	/// <c>init</c>, so that a member that is added later is additive and a record never changes after it was read from the history.
	/// </summary>
	[Fact]
	public void Records_AreSealed_DeriveTheEngineBaseTypes_AndHaveOnlyInitSetters()
	{
		// Act
		List<string> problems = [];
		foreach (Type type in RestConfStepContracts.Types.Values.Where(static type => !type.IsEnum))
		{
			if (!type.IsSealed)
			{
				problems.Add($"{type.Name} is not sealed");
			}

			if (type.Name.EndsWith("StepRequestV1", StringComparison.Ordinal) && type.BaseType != typeof(BaseInput))
			{
				problems.Add($"{type.Name} does not derive BaseInput");
			}

			if (type.Name.EndsWith("StepResultV1", StringComparison.Ordinal) && type.BaseType != typeof(BaseResult))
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
	/// Verifies that every request has the optional override of the connection target as its connection, typed as the override record of the workflow contracts and not as the record that describes a device of a fleet.
	/// </summary>
	[Fact]
	public void EveryRequest_HasTheConnectionOverride_AsItsOnlyWayToNameAnotherTarget()
	{
		// Act
		List<string> problems = [];
		foreach (Type request in RestConfStepContracts.Requests)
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
	/// Verifies the two values of the encoding, as text and as numbers: the names are written to the workflow history and the numbers are what a default value is, so neither is renumbered.
	/// </summary>
	[Fact]
	public void Encoding_HasTheTwoFixedValues()
	{
		// Assert
		Assert.Equal(["Json", "Xml"], Enum.GetNames<RestConfStepEncoding>());
		Assert.Equal(0, (int)RestConfStepEncoding.Json);
		Assert.Equal(1, (int)RestConfStepEncoding.Xml);
	}

	/// <summary>
	/// Verifies that the contract project stands on the workflow contracts alone: its assembly references neither <c>NetTiller.Core</c> nor the RESTCONF package, so a client can start a workflow that calls a step without the implementation.
	/// </summary>
	[Fact]
	public void ContractAssembly_ReferencesNeitherNetTillerCoreNorTheRestConfPackage()
	{
		// Act
		string[] referenced = [.. typeof(IRestConfSteps).Assembly.GetReferencedAssemblies().Select(static name => name.Name!)];

		// Assert
		Assert.Contains("GoldBull.NetTiller.Workflow.Abstractions", referenced);
		Assert.DoesNotContain("GoldBull.NetTiller.Core", referenced);
		Assert.DoesNotContain("GoldBull.NetTiller.Protocol.RestConf", referenced);
	}
}
