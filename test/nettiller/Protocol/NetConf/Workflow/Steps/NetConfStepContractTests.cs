// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using GoldBull.Workflow.Engine;

namespace GoldBull.NetTiller.Protocol.NetConf.Workflow.Steps;

/// <summary>
/// The fixed shape of the contracts: names and versions, the interface, the members of each record. A history holds these, so a change has to show here.
/// </summary>
public sealed class NetConfStepContractTests
{
	private static string[] PropertyNames(Type type)
		=> [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(static property => property.Name).Where(static name => name != "EqualityContract").Order(StringComparer.Ordinal)];

	[Theory]
	[InlineData("NetConf/GetCapabilities", NetConfStepConstants.STEP_NETCONF_GET_CAPABILITIES_NAME, NetConfStepConstants.STEP_NETCONF_GET_CAPABILITIES_VERSION)]
	[InlineData("NetConf/Get", NetConfStepConstants.STEP_NETCONF_GET_NAME, NetConfStepConstants.STEP_NETCONF_GET_VERSION)]
	[InlineData("NetConf/GetConfig", NetConfStepConstants.STEP_NETCONF_GET_CONFIG_NAME, NetConfStepConstants.STEP_NETCONF_GET_CONFIG_VERSION)]
	[InlineData("NetConf/ApplyChange", NetConfStepConstants.STEP_NETCONF_APPLY_CHANGE_NAME, NetConfStepConstants.STEP_NETCONF_APPLY_CHANGE_VERSION)]
	[InlineData("NetConf/ApplyConfirmed", NetConfStepConstants.STEP_NETCONF_APPLY_CONFIRMED_NAME, NetConfStepConstants.STEP_NETCONF_APPLY_CONFIRMED_VERSION)]
	[InlineData("NetConf/ConfirmCommit", NetConfStepConstants.STEP_NETCONF_CONFIRM_COMMIT_NAME, NetConfStepConstants.STEP_NETCONF_CONFIRM_COMMIT_VERSION)]
	[InlineData("NetConf/CancelCommit", NetConfStepConstants.STEP_NETCONF_CANCEL_COMMIT_NAME, NetConfStepConstants.STEP_NETCONF_CANCEL_COMMIT_VERSION)]
	[InlineData("NetConf/DiscardChanges", NetConfStepConstants.STEP_NETCONF_DISCARD_CHANGES_NAME, NetConfStepConstants.STEP_NETCONF_DISCARD_CHANGES_VERSION)]
	public void Constants_HoldTheFixedNamesAndVersions_AndPassTheNamePolicy(string name, string constant, string version)
	{
		// Act
		IReadOnlyList<string> problems = ContributedNames.Validate("NetConf", constant, version);

		// Assert
		Assert.Equal(name, constant);
		Assert.Equal("V1", version);
		Assert.Empty(problems);
	}

	[Fact]
	public void Limits_AreTheDocumentedOnes()
	{
		Assert.Equal(262_144, NetConfStepConstants.MAX_CONFIG_LENGTH);
		Assert.Equal(65_536, NetConfStepConstants.MAX_FILTER_LENGTH);
		Assert.Equal(256, NetConfStepConstants.MAX_IDEMPOTENCY_KEY_LENGTH);
		Assert.Equal(120, NetConfStepConstants.DEFAULT_CONFIRM_TIMEOUT_SECONDS);
	}

	[Fact]
	public void Interface_DeclaresTheSevenSteps_WithTheirNamesVersionsAndTypes()
	{
		// Arrange
		(string Method, string Name, Type Request, Type Result)[] expected =
		[
			("GetCapabilitiesAsync", "NetConf/GetCapabilities", typeof(NetConfGetCapabilitiesStepRequestV1), typeof(NetConfGetCapabilitiesStepResultV1)),
			("GetAsync", "NetConf/Get", typeof(NetConfGetStepRequestV1), typeof(NetConfGetStepResultV1)),
			("GetConfigAsync", "NetConf/GetConfig", typeof(NetConfGetConfigStepRequestV1), typeof(NetConfGetConfigStepResultV1)),
			("ApplyChangeAsync", "NetConf/ApplyChange", typeof(NetConfApplyChangeStepRequestV1), typeof(NetConfApplyChangeStepResultV1)),
			("ApplyConfirmedAsync", "NetConf/ApplyConfirmed", typeof(NetConfApplyConfirmedStepRequestV1), typeof(NetConfApplyConfirmedStepResultV1)),
			("ConfirmCommitAsync", "NetConf/ConfirmCommit", typeof(NetConfConfirmCommitStepRequestV1), typeof(NetConfConfirmCommitStepResultV1)),
			("CancelCommitAsync", "NetConf/CancelCommit", typeof(NetConfCancelCommitStepRequestV1), typeof(NetConfCancelCommitStepResultV1)),
			("DiscardChangesAsync", "NetConf/DiscardChanges", typeof(NetConfDiscardChangesStepRequestV1), typeof(NetConfDiscardChangesStepResultV1)),
		];

		// Act
		MethodInfo[] methods = typeof(INetConfSteps).GetMethods();

		// Assert
		Assert.Equal([.. expected.Select(static row => row.Method).Order(StringComparer.Ordinal)], [.. methods.Select(static method => method.Name).Order(StringComparer.Ordinal)]);
		foreach ((string method, string name, Type request, Type result) in expected)
		{
			MethodInfo declared = Assert.Single(methods, candidate => candidate.Name == method);
			StepAttribute attribute = Assert.IsType<StepAttribute>(Assert.Single(declared.GetCustomAttributes(typeof(StepAttribute), inherit: false)));
			ParameterInfo[] parameters = declared.GetParameters();

			Assert.Equal(name, attribute.Name);
			Assert.Equal("V1", attribute.Version);
			Assert.Equal(typeof(Task<>).MakeGenericType(result), declared.ReturnType);
			// The confirmed commit also takes the engine context, which the worker supplies and which names the execution.
			Type[] expectedParameters = method == "ApplyConfirmedAsync" ? [request, typeof(StepRunContext), typeof(CancellationToken)] : [request, typeof(CancellationToken)];
			Assert.Equal(expectedParameters, [.. parameters.Select(static parameter => parameter.ParameterType)]);
			Assert.All(parameters.Skip(1), static parameter => Assert.True(parameter.IsOptional));
		}
	}

	[Theory]
	[InlineData(typeof(NetConfGetCapabilitiesStepRequestV1), "AdditionalData,Connection")]
	[InlineData(typeof(NetConfGetStepRequestV1), "AdditionalData,Connection,FilterXml")]
	[InlineData(typeof(NetConfGetConfigStepRequestV1), "AdditionalData,Connection,FilterXml,Source")]
	[InlineData(typeof(NetConfApplyChangeStepRequestV1), "AdditionalData,ConfigXml,Connection,DefaultOperation,DryRun,IdempotencyKey,SaveToStartup,Target,Validate")]
	[InlineData(typeof(NetConfApplyConfirmedStepRequestV1), "AdditionalData,ConfigXml,ConfirmTimeoutSeconds,Connection,DefaultOperation,DryRun,IdempotencyKey,Validate")]
	[InlineData(typeof(NetConfConfirmCommitStepRequestV1), "AdditionalData,Connection,ExpectedConfigXml,PersistId")]
	[InlineData(typeof(NetConfDiscardChangesStepRequestV1), "AdditionalData,Connection")]
	[InlineData(typeof(NetConfCancelCommitStepRequestV1), "AdditionalData,CancelledConfigXml,Connection,PersistId")]
	[InlineData(typeof(NetConfCancelCommitStepResultV1), "AdditionalData,AlreadyCancelled,Executed,Warnings")]
	[InlineData(typeof(NetConfGetCapabilitiesStepResultV1), "AdditionalData,Capabilities,Modules,SupportsCandidate,SupportsConfirmedCommit,SupportsRollbackOnError,SupportsStartup,SupportsValidate,SupportsWritableRunning,SupportsXPath,Truncated")]
	[InlineData(typeof(NetConfGetStepResultV1), "AdditionalData,Data,Truncated")]
	[InlineData(typeof(NetConfGetConfigStepResultV1), "AdditionalData,Data,Truncated")]
	[InlineData(typeof(NetConfApplyChangeStepResultV1), "AdditionalData,AlreadyApplied,Committed,Executed,PlannedText,Warnings")]
	[InlineData(typeof(NetConfApplyConfirmedStepResultV1), "AdditionalData,Committed,Executed,PersistId,PlannedText,Warnings")]
	[InlineData(typeof(NetConfConfirmCommitStepResultV1), "AdditionalData,AlreadyConfirmed,Committed,Executed,Warnings")]
	[InlineData(typeof(NetConfDiscardChangesStepResultV1), "AdditionalData,Executed,Warnings")]
	[InlineData(typeof(NetConfStepModuleV1), "Name,Namespace,Revision")]
	[InlineData(typeof(NetConfStepWarningV1), "Message,Tag")]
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

	[Fact]
	public void Contract_HoldsTheEightPairsTheTwoItemRecordsAndTheTwoEnums()
	{
		// Assert
		Assert.Equal(8, NetConfStepContracts.Requests.Count);
		Assert.Equal(8, NetConfStepContracts.Results.Count);
		Assert.Equal(20, NetConfStepContracts.Types.Count);
	}

	[Fact]
	public void Records_AreSealed_DeriveTheEngineBaseTypes_AndHaveOnlyInitSetters()
	{
		// Act
		List<string> problems = [];
		foreach (Type type in NetConfStepContracts.Types.Values.Where(static type => !type.IsEnum))
		{
			if (!type.IsSealed)
			{
				problems.Add($"{type.Name} is not sealed");
			}

			if (type.Name.EndsWith("StepRequestV1", StringComparison.Ordinal) && !typeof(BaseInput).IsAssignableFrom(type))
			{
				problems.Add($"{type.Name} is not a BaseInput");
			}

			if (type.Name.EndsWith("StepResultV1", StringComparison.Ordinal) && !typeof(BaseResult).IsAssignableFrom(type))
			{
				problems.Add($"{type.Name} is not a BaseResult");
			}

			problems.AddRange(type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
				.Where(static property => property.DeclaringType != typeof(BaseInput) && property.DeclaringType != typeof(BaseResult))
				.Where(static property => property.SetMethod is { IsPublic: true } set && !set.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(System.Runtime.CompilerServices.IsExternalInit)))
				.Select(property => $"{type.Name}.{property.Name} can be set after construction"));
		}

		// Assert
		Assert.Empty(problems);
	}
}
