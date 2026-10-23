// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the protected static helpers of <see cref="DeviceDriver"/> that a driver in another assembly builds its commit, its reads and its operations from: the plan of a commit, the budget of a read, the check that a read
/// was complete, and the two wrappers that run an operation or a commit under the rules of a session.
/// </summary>
/// <remarks>
/// A driver of a vendor package reaches the engine only through these helpers, so they are the contract that package is built on. The tests call them from a subclass, the way such a driver does, and check what they hand on
/// to the engine and what they refuse, so a helper that dropped an argument or forgot a check fails here and not only in the test project of one vendor.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceDriverProtectedWrapperTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Token => TestSessions.Token;

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport, CiscoIosScript Device)> OpenAsync(ISessionWriteGate? gate = null)
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_ios", _time, writeGate: gate));
		return (session, transport, device);
	}

	#region Plan and budget

	/// <summary>
	/// Verifies that the plan carries every argument as it was given and takes the two behaviours that belong to the platform (the probe of the prompt before the commit and the leaving of the mode after it) from the commit
	/// part of the description.
	/// </summary>
	[Fact]
	public void PlanOf_WithTheArgumentsOfACommit_CarriesThemAndTheBehaviourOfTheDescription()
	{
		// Arrange
		CommitSpec spec = new() { ProbePromptFirst = true, LeavesModeAfterCommit = true };
		CommitQuestion question = new() { Pattern = "Proceed", Answer = "yes" };

		// Act
		CommitPlan plan = ProbeDriver.Plan(spec, "commit now", CommitVariant.Confirmed, TimeSpan.FromSeconds(7), ["(?i:committed)"], emptyReplyIsSuccess: true, [question]);

		// Assert
		Assert.Equal("commit now", plan.Line);
		Assert.Equal(CommitVariant.Confirmed, plan.Variant);
		Assert.Equal(TimeSpan.FromSeconds(7), plan.Timeout);
		Assert.Equal(["(?i:committed)"], plan.SuccessPatterns);
		Assert.True(plan.EmptyReplyIsSuccess);
		Assert.Equal([question], plan.Questions);
		Assert.True(plan.ProbePromptFirst);
		Assert.True(plan.LeavesMode);
	}

	/// <summary>
	/// Verifies that the behaviours of the description are not invented by the plan: a description that neither probes nor leaves the mode gives a plan that does neither, and a plain commit has an effect.
	/// </summary>
	[Fact]
	public void PlanOf_WithADescriptionThatNeitherProbesNorLeavesTheMode_DoesNeither()
	{
		// Arrange
		CommitSpec spec = new();

		// Act
		CommitPlan plan = ProbeDriver.Plan(spec, "commit", CommitVariant.Plain, TimeSpan.FromSeconds(1), [], emptyReplyIsSuccess: false, []);

		// Assert
		Assert.False(plan.ProbePromptFirst);
		Assert.False(plan.LeavesMode);
		Assert.False(plan.EmptyReplyIsSuccess);
		Assert.True(plan.HasEffect);
	}

	/// <summary>
	/// Verifies that each argument that must not be missing is named when it is: the description, the line, the markers of success and the questions.
	/// </summary>
	/// <param name="missing">The name of the argument that is left out.</param>
	[Theory]
	[InlineData("spec")]
	[InlineData("line")]
	[InlineData("successPatterns")]
	[InlineData("questions")]
	public void PlanOf_WithAMissingArgument_ThrowsNamingIt(string missing)
	{
		// Arrange
		CommitSpec? spec = missing == "spec" ? null : new CommitSpec();
		string? line = missing == "line" ? null : "commit";
		IReadOnlyList<string>? patterns = missing == "successPatterns" ? null : [];
		IReadOnlyList<CommitQuestion>? questions = missing == "questions" ? null : [];

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => ProbeDriver.Plan(spec!, line!, CommitVariant.Plain, TimeSpan.FromSeconds(1), patterns!, emptyReplyIsSuccess: false, questions!));

		// Assert
		Assert.Equal(missing, exception.ParamName);
	}

	/// <summary>
	/// Verifies that a wait that is positive is the budget of the read as it is, and that a wait of zero (or less) means a read without a limit: the budget is then far longer than any wait a caller could mean, never zero.
	/// </summary>
	/// <param name="seconds">The wait, in seconds.</param>
	/// <param name="limited">Whether the budget is the wait itself.</param>
	[Theory]
	[InlineData(45, true)]
	[InlineData(1, true)]
	[InlineData(0, false)]
	[InlineData(-5, false)]
	public void ReadBudget_OfAWait_IsTheWaitWhenPositiveAndWithoutALimitOtherwise(int seconds, bool limited)
	{
		// Arrange
		TimeSpan wait = TimeSpan.FromSeconds(seconds);

		// Act
		TimeSpan budget = ProbeDriver.Budget(wait);

		// Assert
		if (limited)
		{
			Assert.Equal(wait, budget);
		}
		else
		{
			Assert.True(budget >= TimeSpan.FromDays(1));
		}
	}

	#endregion

	#region Complete reads

	/// <summary>
	/// Verifies that a read that ended on its own is accepted and one that was cut at the output limit is not: the check throws the limit exception of the context and a flow never draws a conclusion from the text that was read.
	/// </summary>
	[Fact]
	public void RequireComplete_OfACompleteAndOfATruncatedRead_AcceptsTheFirstAndFailsTheSecond()
	{
		// Arrange
		FakeDriverContext context = new(VendorDescriptors.CiscoIos());
		DriverReadResult complete = new() { Text = "router#" };
		DriverReadResult truncated = new() { Text = "partial output", Truncated = true };

		// Act
		ProbeDriver.Complete(context, complete);
		DeviceOutputLimitExceededException exception = Assert.Throws<DeviceOutputLimitExceededException>(() => ProbeDriver.Complete(context, truncated));

		// Assert
		Assert.DoesNotContain("partial output", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the check names the argument that is missing, the context before the result.
	/// </summary>
	/// <param name="missing">The name of the argument that is left out.</param>
	[Theory]
	[InlineData("context")]
	[InlineData("result")]
	public void RequireComplete_WithAMissingArgument_ThrowsNamingIt(string missing)
	{
		// Arrange
		FakeDriverContext? context = missing == "context" ? null : new FakeDriverContext(VendorDescriptors.CiscoIos());
		DriverReadResult? result = missing == "result" ? null : new DriverReadResult { Text = "router#" };

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => ProbeDriver.Complete(context!, result!));

		// Assert
		Assert.Equal(missing, exception.ParamName);
	}

	#endregion

	#region Operations of a driver

	/// <summary>
	/// Verifies that an operation runs with the context of the session: what it writes reaches the device, its result comes back, and the platform it sees is the one of the session.
	/// </summary>
	[Fact]
	public async Task RunDriverAsync_RunsTheOperationWithTheContextOfTheSession()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string platform = await ProbeDriver.Run(
			session,
			async (context, token) =>
			{
				await context.WriteLineAsync("show clock", token);
				return context.Descriptor.Name;
			},
			Token);

		// Assert
		Assert.Equal("cisco_ios", platform);
		Assert.Equal(["show clock\n"], transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that a read of an operation that runs into the output limit of the session fails with that limit, so a driver that checks its reads with the helper fails with the limit that applied and not with a conclusion
	/// drawn from text that was cut.
	/// </summary>
	[Fact]
	public async Task RunDriverAsync_WhenTheOperationReadsMoreThanTheOutputLimit_FailsWithTheLimitOfTheSession()
	{
		// Arrange
		const int LIMIT = 300;
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		device.ShowOutputs["show flood"] = [new string('#', 2000)];
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = "cisco_ios",
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			PrivilegedModeSecret = TestSessions.SECRET,
			TimeProvider = _time,
			MaxBufferedOutputLength = LIMIT,
		};
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => ProbeDriver.Run(
			session,
			async (context, token) =>
			{
				await context.WriteLineAsync("show flood", token);
				DriverReadResult read = await context.ReadUntilAsync(DriverRead.ToPrompt(), token);
				ProbeDriver.Complete(context, read);
				return read.Text;
			},
			Token));

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
	}

	/// <summary>
	/// Verifies that each argument that must not be missing is named when it is: the session before the operation, and that the call refuses before anything is started.
	/// </summary>
	/// <param name="missing">The name of the argument that is left out.</param>
	[Theory]
	[InlineData("session")]
	[InlineData("operation")]
	public async Task RunDriverAsync_WithAMissingArgument_ThrowsNamingIt(string missing)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;
		DeviceSession? target = missing == "session" ? null : session;
		Func<DriverContext, CancellationToken, ValueTask<int>>? operation = missing == "operation" ? null : static (_, _) => ValueTask.FromResult(1);

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => { _ = ProbeDriver.Run(target!, operation!, Token); });

		// Assert
		Assert.Equal(missing, exception.ParamName);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	#endregion

	#region Commits of a driver

	/// <summary>
	/// Verifies that a commit a driver built runs under the write gate of the session with what the driver told it: the gate is asked about the comment as the text of the commit and gets the detail of the commit with it, and the
	/// commit runs and returns its output once the gate allows it.
	/// </summary>
	[Fact]
	public async Task CommitWithAsync_RunsTheCommitAfterAskingTheGateAboutTheCommentAndTheDetail()
	{
		// Arrange
		AllowingGate gate = new();
		(DeviceSession session, _, _) = await OpenAsync(gate);
		await using DeviceSession scope = session;
		CommitDetail detail = new() { Label = "nightly", PartialScope = ["policy-and-objects"] };

		// Act
		string output = await ProbeDriver.CommitWith(session, static (_, _) => ValueTask.FromResult("committed"), "ticket 42", detail, Token);

		// Assert
		Assert.Equal("committed", output);
		GatedWrite asked = Assert.Single(Assert.Single(gate.Requests).Writes);
		Assert.Equal(WriteKind.Commit, asked.Kind);
		Assert.Equal("ticket 42", asked.Text);
		Assert.Equal(detail, asked.Commit);
	}

	/// <summary>
	/// Verifies that a commit that the gate refuses never runs and writes nothing: the refusal comes from the helper as it would from the commit of the session.
	/// </summary>
	[Fact]
	public async Task CommitWithAsync_WhenTheGateRefuses_NeverRunsTheCommit()
	{
		// Arrange
		AllowingGate gate = new(denyWith: "gate.readonly");
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync(gate);
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;
		bool ran = false;

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => ProbeDriver.CommitWith(
			session,
			(_, _) =>
			{
				ran = true;
				return ValueTask.FromResult("committed");
			},
			comment: null,
			detail: null,
			Token));

		// Assert
		Assert.False(ran);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that each argument that must not be missing is named when it is: the session before the commit, and that the call refuses before anything is started.
	/// </summary>
	/// <param name="missing">The name of the argument that is left out.</param>
	[Theory]
	[InlineData("session")]
	[InlineData("commit")]
	public async Task CommitWithAsync_WithAMissingArgument_ThrowsNamingIt(string missing)
	{
		// Arrange
		AllowingGate gate = new();
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync(gate);
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;
		DeviceSession? target = missing == "session" ? null : session;
		Func<DriverContext, CancellationToken, ValueTask<string>>? commit = missing == "commit" ? null : static (_, _) => ValueTask.FromResult("committed");

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => { _ = ProbeDriver.CommitWith(target!, commit!, comment: null, detail: null, Token); });

		// Assert
		Assert.Equal(missing, exception.ParamName);
		Assert.Empty(gate.Requests);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	#endregion

	// A driver of the kind a vendor package ships, reduced to the way it reaches the helpers: it derives from the base class, and the protected static members are called through it.
	[SuppressMessage("Performance", "CA1812", Justification = "The class is never instantiated: the tests use its static members, which are the protected statics of the base class.")]
	private sealed class ProbeDriver : DeviceDriver
	{
		private ProbeDriver()
			: base(VendorDescriptors.CiscoIos())
		{
		}

		internal static CommitPlan Plan(CommitSpec spec, string line, CommitVariant variant, TimeSpan timeout, IReadOnlyList<string> successPatterns, bool emptyReplyIsSuccess, IReadOnlyList<CommitQuestion> questions) =>
			PlanOf(spec, line, variant, timeout, successPatterns, emptyReplyIsSuccess, questions);

		internal static TimeSpan Budget(TimeSpan timeout) => ReadBudget(timeout);

		internal static void Complete(DriverContext context, DriverReadResult result) => RequireComplete(context, result);

		internal static Task<T> Run<T>(DeviceSession session, Func<DriverContext, CancellationToken, ValueTask<T>> operation, CancellationToken cancellationToken) => RunDriverAsync(session, operation, cancellationToken);

		internal static Task<string> CommitWith(DeviceSession session, Func<DriverContext, CancellationToken, ValueTask<string>> commit, string? comment, CommitDetail? detail, CancellationToken cancellationToken) =>
			CommitWithAsync(session, commit, comment, detail, cancellationToken);
	}

	// A gate that records every request and allows it, or denies it with a code when it was given one.
	private sealed class AllowingGate(string? denyWith = null) : ISessionWriteGate
	{
		private readonly List<WriteGateRequest> _requests = [];

		internal List<WriteGateRequest> Requests => _requests;

		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			_requests.Add(request);
			return ValueTask.FromResult(denyWith is null ? CommandPolicyDecision.Allow() : CommandPolicyDecision.Deny(denyWith));
		}
	}
}
