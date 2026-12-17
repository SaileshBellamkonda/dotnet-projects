// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class DriverSpiSurfaceTests
{
	/// <summary>
	/// Verifies the access and the shape of each member of the driver base class that the surface opens: the session-run wrappers and the flows of the facade as protected static members, the commit plan runner as a protected
	/// member, and the two hooks as protected internal virtual members.
	/// </summary>
	/// <param name="name">The name of the member.</param>
	/// <param name="isStatic">Whether the member is static.</param>
	/// <param name="access">The access, as it is written in the source.</param>
	[Theory]
	[InlineData("CommitPlanAsync", false, "protected")]
	[InlineData("CommitWithAsync", true, "protected")]
	[InlineData("RunDriverAsync", true, "protected")]
	[InlineData("RequireComplete", true, "protected")]
	[InlineData("PlanOf", true, "protected")]
	[InlineData("ReadBudget", true, "protected")]
	[InlineData("RunSetupAsync", true, "protected")]
	[InlineData("RunStepsAsync", true, "protected")]
	[InlineData("QuestionMap", true, "protected")]
	[InlineData("EchoOf", true, "protected")]
	[InlineData("EnterEnableAsync", true, "protected")]
	[InlineData("IsPrivileged", true, "protected")]
	[InlineData("SendLineAsync", true, "protected")]
	[InlineData("RetainedLineCountAfterRejection", false, "protected internal")]
	[InlineData("SaveWithAnswerAsync", false, "protected internal")]
	public void DeviceDriver_OpenedMember_HasTheConfirmedAccess(string name, bool isStatic, string access)
	{
		// Act
		MethodInfo method = Method(typeof(DeviceDriver), name, isStatic);

		// Assert
		Assert.Equal(access, AccessOf(method));
	}

	/// <summary>
	/// Verifies that the commit plan runner cannot be overridden: a driver builds the plan and runs it, and the engine decides how a plan is sent, read and judged.
	/// </summary>
	[Fact]
	public void DeviceDriver_CommitPlanAsync_IsNotOverridable()
	{
		// Act
		MethodInfo method = Method(typeof(DeviceDriver), "CommitPlanAsync", isStatic: false);

		// Assert
		Assert.False(method.IsVirtual);
	}

	/// <summary>
	/// Verifies that the protected static members of the driver base class are exactly the twelve the surface opens, whatever their kind: no other flow of the engine, no field and no property is reachable from a driver by accident.
	/// </summary>
	[Fact]
	public void DeviceDriver_ProtectedStaticMembers_AreExactlyTheWrappersAndTheFacade()
	{
		// Act
		string[] names = NamesWithAccess(typeof(DeviceDriver), "protected", isStatic: true);

		// Assert
		Assert.Equal(
			["CommitWithAsync", "EchoOf", "EnterEnableAsync", "IsPrivileged", "PlanOf", "QuestionMap", "ReadBudget", "RequireComplete", "RunDriverAsync", "RunSetupAsync", "RunStepsAsync", "SendLineAsync"],
			names);
	}

	/// <summary>
	/// Verifies that the protected instance members of the driver base class are exactly the constructor, the descriptor, the failure message of the privileged mode and the plan runner: a driver is given nothing else of its own state.
	/// </summary>
	[Fact]
	public void DeviceDriver_ProtectedInstanceMembers_AreExactlyTheConstructorTheDescriptorTheMessageAndThePlanRunner()
	{
		// Act
		string[] names = NamesWithAccess(typeof(DeviceDriver), "protected", isStatic: false);

		// Assert
		Assert.Equal([".ctor", "CommitPlanAsync", "Descriptor", "EnableFailureMessage"], names);
	}

	/// <summary>
	/// Verifies that the protected internal members of the driver base class are exactly the seventeen hooks, none of them static.
	/// </summary>
	[Fact]
	public void DeviceDriver_ProtectedInternalMembers_AreExactlyTheHooks()
	{
		// Act
		string[] instance = NamesWithAccess(typeof(DeviceDriver), "protected internal", isStatic: false);
		string[] statics = NamesWithAccess(typeof(DeviceDriver), "protected internal", isStatic: true);

		// Assert
		Assert.Equal(
			[
				"CleanupAsync", "CommitAsync", "DialogLoginAsync", "DiscardAsync", "EnterCommandScopeAsync", "EnterConfigAsync", "EnterEnableAsync", "ExitConfigAsync", "ExitEnableAsync", "IsCandidateCleanAsync", "LeaveCommandScopeAsync", "LeaveConfigAfterFailureAsync", "LoginAsync",
				"PrepareAsync", "RetainedLineCountAfterRejection", "SaveAsync", "SaveWithAnswerAsync",
			],
			instance);
		Assert.Empty(statics);
	}

	/// <summary>
	/// Verifies that the driver base class has no member of the access that only its own assembly and its heirs share: the surface is the protected and the protected internal members and nothing between.
	/// </summary>
	[Fact]
	public void DeviceDriver_HasNoPrivateProtectedMember()
	{
		// Act
		string[] names = [.. NamesWithAccess(typeof(DeviceDriver), "private protected", isStatic: false), .. NamesWithAccess(typeof(DeviceDriver), "private protected", isStatic: true)];

		// Assert
		Assert.Empty(names);
	}

	/// <summary>
	/// Verifies the signature of each protected static member, parameter by parameter: the cancellation token comes last and has a default wherever there is one, and no flow takes it before an optional flag.
	/// </summary>
	[Fact]
	public void DeviceDriver_ProtectedStaticMembers_HaveTheConfirmedSignatures()
	{
		// Act
		string[] signatures = SignaturesOf("protected", isStatic: true);

		// Assert
		string[] expected =
			[
				"Dictionary<ReadPattern, T> QuestionMap<T>(IEnumerable<T> questions, Func<T, ValueTuple<string, RegexOptions>> patternOf, TimeSpan? settle = default)",
				"DriverRead EchoOf(string line, TimeSpan? timeout = default)",
				"Task<string> CommitWithAsync(DeviceSession session, Func<DriverContext, CancellationToken, ValueTask<string>> commit, string comment, CommitDetail detail, CancellationToken cancellationToken = default)",
				"Task<T> RunDriverAsync<T>(DeviceSession session, Func<DriverContext, CancellationToken, ValueTask<T>> operation, CancellationToken cancellationToken = default)",
				"TimeSpan ReadBudget(TimeSpan timeout)",
				"ValueTask RunSetupAsync(DriverContext context, CancellationToken cancellationToken = default)",
				"ValueTask RunStepsAsync(DriverContext context, IReadOnlyList<SetupStep> steps, CancellationToken cancellationToken = default)",
				"ValueTask<string> EnterEnableAsync(DriverContext context, string command, string failureMessage, bool probeAfter, CancellationToken cancellationToken = default)",
				"ValueTask<string> SendLineAsync(DriverContext context, string line, IReadOnlyList<ReadPattern> stops, TimeSpan? timeout, bool forceEcho = false, CancellationToken cancellationToken = default)",
				"bool IsPrivileged(PlatformMode mode)",
				"CommitPlan PlanOf(CommitSpec spec, string line, CommitVariant variant, TimeSpan timeout, IReadOnlyList<string> successPatterns, bool emptyReplyIsSuccess, IReadOnlyList<CommitQuestion> questions)",
				"void RequireComplete(DriverContext context, DriverReadResult result)",
			];
		Assert.Equal(expected.Order(StringComparer.Ordinal), signatures);
	}

	/// <summary>
	/// Verifies that the hooks that a driver in another assembly overrides keep the shape the engine calls them with: the count of retained lines takes the record of the rejection and returns the number or nothing, the save takes
	/// the answer of the caller, and both can be overridden.
	/// </summary>
	[Fact]
	public void DeviceDriver_OpenedHooks_AreVirtualWithTheConfirmedSignatures()
	{
		// Act
		MethodInfo retained = Method(typeof(DeviceDriver), "RetainedLineCountAfterRejection", isStatic: false);
		MethodInfo save = Method(typeof(DeviceDriver), "SaveWithAnswerAsync", isStatic: false);
		MethodInfo plan = Method(typeof(DeviceDriver), "CommitPlanAsync", isStatic: false);

		// Assert
		Assert.True(retained.IsVirtual && !retained.IsFinal);
		Assert.True(save.IsVirtual && !save.IsFinal);
		Assert.Equal("int? RetainedLineCountAfterRejection(RejectedSend rejected)", SignatureOf(retained));
		Assert.Equal("ValueTask<string> SaveWithAnswerAsync(DriverContext context, string command, bool? confirm, string confirmResponse, CancellationToken cancellationToken)", SignatureOf(save));
		Assert.Equal("ValueTask<string> CommitPlanAsync(DriverContext context, CommitPlan plan, CancellationToken cancellationToken)", SignatureOf(plan));
	}

	/// <summary>
	/// Verifies the return types of the two wrappers whose type a driver relies on: the commit wrapper returns the output of the commit and the line flow returns the text that arrived, never the internal reply record.
	/// </summary>
	[Fact]
	public void DeviceDriver_Wrappers_ReturnTheOutputAndTheText()
	{
		// Act
		MethodInfo commit = Method(typeof(DeviceDriver), "CommitWithAsync", isStatic: true);
		MethodInfo line = Method(typeof(DeviceDriver), "SendLineAsync", isStatic: true);

		// Assert
		Assert.Equal(typeof(Task<string>), commit.ReturnType);
		Assert.Equal(typeof(DeviceSession), commit.GetParameters()[0].ParameterType);
		Assert.Equal(typeof(ValueTask<string>), line.ReturnType);
	}

	/// <summary>
	/// Verifies that the run wrapper takes the session first and returns the task of the operation, and that it is the generic one.
	/// </summary>
	[Fact]
	public void DeviceDriver_RunDriverAsync_IsGenericOverTheResultOfTheOperation()
	{
		// Act
		MethodInfo run = Method(typeof(DeviceDriver), "RunDriverAsync", isStatic: true);

		// Assert
		Assert.True(run.IsGenericMethodDefinition);
		Assert.Equal(typeof(DeviceSession), run.GetParameters()[0].ParameterType);
		Assert.Equal(typeof(Task<>), run.ReturnType.GetGenericTypeDefinition());
	}
}
