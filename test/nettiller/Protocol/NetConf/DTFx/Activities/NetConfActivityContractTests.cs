// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using DurableTask.Core;

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx.Activities;

/// <summary>
/// The fixed shape of the contracts: names and versions, the interface, the members of each record. A history holds these, so a change has to show here.
/// </summary>
public sealed class NetConfActivityContractTests
{
	private static string[] PropertyNames(Type type)
		=> [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(static property => property.Name).Where(static name => name != "EqualityContract").Order(StringComparer.Ordinal)];

	[Theory]
	[InlineData("NetConf/GetCapabilities", NetConfActivityConstants.ACTIVITY_NETCONF_GET_CAPABILITIES_NAME, NetConfActivityConstants.ACTIVITY_NETCONF_GET_CAPABILITIES_VERSION)]
	[InlineData("NetConf/Get", NetConfActivityConstants.ACTIVITY_NETCONF_GET_NAME, NetConfActivityConstants.ACTIVITY_NETCONF_GET_VERSION)]
	[InlineData("NetConf/GetConfig", NetConfActivityConstants.ACTIVITY_NETCONF_GET_CONFIG_NAME, NetConfActivityConstants.ACTIVITY_NETCONF_GET_CONFIG_VERSION)]
	[InlineData("NetConf/ApplyChange", NetConfActivityConstants.ACTIVITY_NETCONF_APPLY_CHANGE_NAME, NetConfActivityConstants.ACTIVITY_NETCONF_APPLY_CHANGE_VERSION)]
	[InlineData("NetConf/ApplyConfirmed", NetConfActivityConstants.ACTIVITY_NETCONF_APPLY_CONFIRMED_NAME, NetConfActivityConstants.ACTIVITY_NETCONF_APPLY_CONFIRMED_VERSION)]
	[InlineData("NetConf/ConfirmCommit", NetConfActivityConstants.ACTIVITY_NETCONF_CONFIRM_COMMIT_NAME, NetConfActivityConstants.ACTIVITY_NETCONF_CONFIRM_COMMIT_VERSION)]
	[InlineData("NetConf/CancelCommit", NetConfActivityConstants.ACTIVITY_NETCONF_CANCEL_COMMIT_NAME, NetConfActivityConstants.ACTIVITY_NETCONF_CANCEL_COMMIT_VERSION)]
	[InlineData("NetConf/DiscardChanges", NetConfActivityConstants.ACTIVITY_NETCONF_DISCARD_CHANGES_NAME, NetConfActivityConstants.ACTIVITY_NETCONF_DISCARD_CHANGES_VERSION)]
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
		Assert.Equal(262_144, NetConfActivityConstants.MAX_CONFIG_LENGTH);
		Assert.Equal(65_536, NetConfActivityConstants.MAX_FILTER_LENGTH);
		Assert.Equal(256, NetConfActivityConstants.MAX_IDEMPOTENCY_KEY_LENGTH);
		Assert.Equal(120, NetConfActivityConstants.DEFAULT_CONFIRM_TIMEOUT_SECONDS);
	}

	[Fact]
	public void Interface_DeclaresTheSevenActivitiesOfTheStepsAndTheCancel_WithTheirNamesVersionsAndTypes()
	{
		// Arrange
		(string Method, string Name, Type Request, Type Result)[] expected =
		[
			("GetCapabilitiesAsync", "NetConf/GetCapabilities", typeof(NetConfGetCapabilitiesActivityRequestV1), typeof(NetConfGetCapabilitiesActivityResultV1)),
			("GetAsync", "NetConf/Get", typeof(NetConfGetActivityRequestV1), typeof(NetConfGetActivityResultV1)),
			("GetConfigAsync", "NetConf/GetConfig", typeof(NetConfGetConfigActivityRequestV1), typeof(NetConfGetConfigActivityResultV1)),
			("ApplyChangeAsync", "NetConf/ApplyChange", typeof(NetConfApplyChangeActivityRequestV1), typeof(NetConfApplyChangeActivityResultV1)),
			("ApplyConfirmedAsync", "NetConf/ApplyConfirmed", typeof(NetConfApplyConfirmedActivityRequestV1), typeof(NetConfApplyConfirmedActivityResultV1)),
			("ConfirmCommitAsync", "NetConf/ConfirmCommit", typeof(NetConfConfirmCommitActivityRequestV1), typeof(NetConfConfirmCommitActivityResultV1)),
			("CancelCommitAsync", "NetConf/CancelCommit", typeof(NetConfCancelCommitActivityRequestV1), typeof(NetConfCancelCommitActivityResultV1)),
			("DiscardChangesAsync", "NetConf/DiscardChanges", typeof(NetConfDiscardChangesActivityRequestV1), typeof(NetConfDiscardChangesActivityResultV1)),
		];

		// Act
		MethodInfo[] methods = typeof(INetConfActivities).GetMethods();

		// Assert
		Assert.Equal([.. expected.Select(static row => row.Method).Order(StringComparer.Ordinal)], [.. methods.Select(static method => method.Name).Order(StringComparer.Ordinal)]);
		foreach ((string method, string name, Type request, Type result) in expected)
		{
			MethodInfo declared = Assert.Single(methods, candidate => candidate.Name == method);
			ActivityAttribute attribute = Assert.IsType<ActivityAttribute>(Assert.Single(declared.GetCustomAttributes(typeof(ActivityAttribute), inherit: false)));
			ParameterInfo[] parameters = declared.GetParameters();

			Assert.Equal(name, attribute.Name);
			Assert.Equal("V1", attribute.Version);
			Assert.Equal(typeof(Task<>).MakeGenericType(result), declared.ReturnType);
			// The confirmed commit also takes the task context, which the worker supplies and which names the execution. The Durable Task worker passes an activity no cancellation token.
			Type[] expectedParameters = method == "ApplyConfirmedAsync" ? [request, typeof(TaskContext)] : [request];
			Assert.Equal(expectedParameters, [.. parameters.Select(static parameter => parameter.ParameterType)]);
			Assert.All(parameters.Skip(1), static parameter => Assert.True(parameter.IsOptional));
		}
	}

	[Theory]
	[InlineData(typeof(NetConfGetCapabilitiesActivityRequestV1), "AdditionalData,Connection")]
	[InlineData(typeof(NetConfGetActivityRequestV1), "AdditionalData,Connection,FilterXml")]
	[InlineData(typeof(NetConfGetConfigActivityRequestV1), "AdditionalData,Connection,FilterXml,Source")]
	[InlineData(typeof(NetConfApplyChangeActivityRequestV1), "AdditionalData,ConfigXml,Connection,DefaultOperation,DryRun,IdempotencyKey,SaveToStartup,Target,Validate")]
	[InlineData(typeof(NetConfApplyConfirmedActivityRequestV1), "AdditionalData,ConfigXml,ConfirmTimeoutSeconds,Connection,DefaultOperation,DryRun,IdempotencyKey,Validate")]
	[InlineData(typeof(NetConfConfirmCommitActivityRequestV1), "AdditionalData,Connection,ExpectedConfigXml,PersistId")]
	[InlineData(typeof(NetConfDiscardChangesActivityRequestV1), "AdditionalData,Connection")]
	[InlineData(typeof(NetConfCancelCommitActivityRequestV1), "AdditionalData,CancelledConfigXml,Connection,PersistId")]
	[InlineData(typeof(NetConfCancelCommitActivityResultV1), "AdditionalData,AlreadyCancelled,Executed,Warnings")]
	[InlineData(typeof(NetConfGetCapabilitiesActivityResultV1), "AdditionalData,Capabilities,Modules,SupportsCandidate,SupportsConfirmedCommit,SupportsRollbackOnError,SupportsStartup,SupportsValidate,SupportsWritableRunning,SupportsXPath,Truncated")]
	[InlineData(typeof(NetConfGetActivityResultV1), "AdditionalData,Data,Truncated")]
	[InlineData(typeof(NetConfGetConfigActivityResultV1), "AdditionalData,Data,Truncated")]
	[InlineData(typeof(NetConfApplyChangeActivityResultV1), "AdditionalData,AlreadyApplied,Committed,Executed,PlannedText,Warnings")]
	[InlineData(typeof(NetConfApplyConfirmedActivityResultV1), "AdditionalData,Committed,Executed,PersistId,PlannedText,Warnings")]
	[InlineData(typeof(NetConfConfirmCommitActivityResultV1), "AdditionalData,AlreadyConfirmed,Committed,Executed,Warnings")]
	[InlineData(typeof(NetConfDiscardChangesActivityResultV1), "AdditionalData,Executed,Warnings")]
	[InlineData(typeof(NetConfActivityModuleV1), "Name,Namespace,Revision")]
	[InlineData(typeof(NetConfActivityWarningV1), "Message,Tag")]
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
		Assert.Equal(8, NetConfActivityContracts.Requests.Count);
		Assert.Equal(8, NetConfActivityContracts.Results.Count);
		Assert.Equal(20, NetConfActivityContracts.Types.Count);
	}

	[Fact]
	public void Records_AreSealed_DeriveTheEngineBaseTypes_AndHaveOnlyInitSetters()
	{
		// Act
		List<string> problems = [];
		foreach (Type type in NetConfActivityContracts.Types.Values.Where(static type => !type.IsEnum))
		{
			if (!type.IsSealed)
			{
				problems.Add($"{type.Name} is not sealed");
			}

			if (type.Name.EndsWith("ActivityRequestV1", StringComparison.Ordinal) && !typeof(BaseInput).IsAssignableFrom(type))
			{
				problems.Add($"{type.Name} is not a BaseInput");
			}

			if (type.Name.EndsWith("ActivityResultV1", StringComparison.Ordinal) && !typeof(BaseResult).IsAssignableFrom(type))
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
