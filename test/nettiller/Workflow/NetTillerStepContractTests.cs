// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Unit tests for the step interfaces' shape: names, versions, and the conventions every step contract follows.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerStepContractTests
{
	private static readonly Type[] _interfaces =
	[
		typeof(INetTillerCommandSteps),
		typeof(INetTillerConfigSteps),
		typeof(INetTillerFileSteps),
	];

	private static IEnumerable<(MethodInfo Method, StepAttribute Attribute)> Steps()
		=> _interfaces
			.SelectMany(static type => type.GetMethods())
			.Select(static method => (method, method.GetCustomAttribute<StepAttribute>()!));

	#region Step names

	/// <summary>
	/// Verifies the exact set of step names and versions.
	/// </summary>
	[Fact]
	public void Steps_HaveExpectedNamesAndVersions()
	{
		// Act
		string[] names = [.. Steps().Select(static s => $"{s.Attribute.Name}@{s.Attribute.Version}").Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(
			[
				"NetTiller/Command/Send@V2",
				"NetTiller/Command/SendBatch@V2",
				"NetTiller/Config/Commit@V2",
				"NetTiller/Config/Get@V2",
				"NetTiller/Config/Save@V2",
				"NetTiller/Config/Send@V2",
				"NetTiller/Connection/Test@V2",
				"NetTiller/Device/Detect@V2",
				"NetTiller/File/Download@V2",
				"NetTiller/File/Upload@V2",
				"NetTiller/Port/Profile@V2",
			],
			names);
	}

	/// <summary>
	/// Verifies that the <c>STEP_*</c> constants of <see cref="NetTillerWorkflowConstants"/> are exactly the names and versions of the <c>[Step]</c> attributes: every attribute is a constant pair, every constant pair is used by
	/// one attribute, and each name has a version constant of its own (so an attribute written with a literal, or a constant nobody uses, fails here).
	/// </summary>
	[Fact]
	public void Steps_UseTheNamedConstantsAndEveryConstantIsUsed()
	{
		// Arrange
		FieldInfo[] fields = [.. typeof(NetTillerWorkflowConstants).GetFields(BindingFlags.Public | BindingFlags.Static).Where(static field => field.IsLiteral)];
		string[] constantNames = [.. fields.Where(static field => field.Name.StartsWith("STEP_", StringComparison.Ordinal) && field.Name.EndsWith("_NAME", StringComparison.Ordinal)).Select(static field => field.Name)];
		(string Name, string Version)[] constants = [.. constantNames.Select(name =>
		(
			Name: (string)fields.Single(field => field.Name == name).GetRawConstantValue()!,
			Version: (string)fields.Single(field => field.Name == $"{name[..^"_NAME".Length]}_VERSION").GetRawConstantValue()!
		)).Order()];

		// Act
		(string Name, string Version)[] attributes = [.. Steps().Select(static s => (s.Attribute.Name!, s.Attribute.Version!)).Order()];

		// Assert
		Assert.NotEmpty(constants);
		Assert.Equal(constants, attributes);
		Assert.Equal(constants.Length, constants.Distinct().Count());
	}

	/// <summary>
	/// Verifies the method names that pair with each step name.
	/// </summary>
	[Fact]
	public void Steps_HaveExpectedMethodNames()
	{
		// Act
		string[] methods = [.. Steps().Select(static s => s.Method.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(
			[
				"CommitConfigV2Async",
				"DetectDeviceTypeV2Async",
				"DownloadFileV2Async",
				"GetConfigV2Async",
				"GetPortProfileV2Async",
				"SaveConfigV2Async",
				"SendCommandV2Async",
				"SendCommandsV2Async",
				"SendConfigV2Async",
				"TestConnectionV2Async",
				"UploadFileV2Async",
			],
			methods);
	}

	#endregion

	#region Conventions

	/// <summary>
	/// Verifies that every step method has a single request parameter plus a <see cref="CancellationToken"/>, and returns a task of a V2 result.
	/// </summary>
	/// <remarks>
	/// The <see cref="CancellationToken"/> parameter is new relative to the Durable Task layer's activities: <see cref="MethodStep"/>
	/// injects the engine's own abort/lease-loss token into any parameter of that type rather than reading one from
	/// the scheduled input, so every step method declares one — see each interface's own remarks for what the token
	/// does and does not observe.
	/// </remarks>
	[Fact]
	public void Steps_FollowEngineConventions()
	{
		foreach ((MethodInfo method, _) in Steps())
		{
			// Act
			ParameterInfo[] parameters = method.GetParameters();
			Type returnType = method.ReturnType;

			// Assert
			Assert.Equal(2, parameters.Length);
			ParameterInfo request = Assert.Single(parameters, static p => p.ParameterType != typeof(CancellationToken));
			ParameterInfo token = Assert.Single(parameters, static p => p.ParameterType == typeof(CancellationToken));
			Assert.EndsWith("RequestV2", request.ParameterType.Name, StringComparison.Ordinal);
			Assert.True(token.HasDefaultValue, $"{method.Name}'s cancellationToken parameter must default to CancellationToken.None.");
			Assert.True(returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(Task<>), $"{method.Name} must return Task<T>.");
			Assert.EndsWith("V2", returnType.GetGenericArguments()[0].Name, StringComparison.Ordinal);
			Assert.EndsWith("V2Async", method.Name, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that all request and result DTOs derive from the engine's base types.
	/// </summary>
	[Fact]
	public void RequestAndResultDtos_DeriveFromBaseTypes()
	{
		// Act
		Type[] dtos = [.. typeof(DeviceCommandRequestV2).Assembly.GetExportedTypes()
			.Where(static type => type.Name.EndsWith("RequestV2", StringComparison.Ordinal) || type.Name.EndsWith("ResultV2", StringComparison.Ordinal) || type == typeof(DeviceConfigSnapshotV2))];

		// Assert
		Assert.NotEmpty(dtos);
		Assert.All(dtos, static type =>
		{
			bool isRequest = type.Name.EndsWith("RequestV2", StringComparison.Ordinal);
			Assert.True(isRequest ? type.IsSubclassOf(typeof(BaseInput)) : type.IsSubclassOf(typeof(BaseResult)), $"{type.Name} must derive from the matching engine base type.");
		});
	}

	/// <summary>
	/// Verifies that every exported V2 record is sealed.
	/// </summary>
	[Fact]
	public void V2Records_AreSealed()
	{
		// Act
		Type[] records = [.. typeof(DeviceCommandRequestV2).Assembly.GetExportedTypes()
			.Where(static type => type.Name.EndsWith("V2", StringComparison.Ordinal))];

		// Assert
		Assert.NotEmpty(records);
		Assert.All(records, static type => Assert.True(type.IsSealed, $"{type.Name} must be sealed."));
	}

	#endregion
}
