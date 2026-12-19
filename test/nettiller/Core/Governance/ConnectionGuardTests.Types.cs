// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <content>The types of the contract (decision, attempt, outcome, the enumerations) and the internals of the chain that the calls of the client do not reach on their own.</content>
public sealed partial class ConnectionGuardTests
{
	private static PolicyContext Operation() => new() { Kind = DeviceOperationKind.SendCommand, Host = ClientRig.HOST, Port = 22, DeviceType = "linux", Identity = "device.example.com:22" };

	private static ConnectionAttempt Attempt(int number = 1, int maxAttempts = 1) => new() { Operation = Operation(), Number = number, MaxAttempts = maxAttempts, Purpose = ConnectionPurpose.Session, CredentialFingerprint = "fingerprint" };

	private ConnectionGuardChain Chain(params IReadOnlyList<IConnectionGuard> guards) => new(guards, _time, TimeSpan.FromSeconds(1));

	#region The decision

	/// <summary>
	/// Verifies that a decision refuses a reason code outside the grammar, without repeating it in the message, and that a null code is an argument error.
	/// </summary>
	/// <param name="code">The code.</param>
	[Theory]
	[InlineData("")]
	[InlineData("Upper")]
	[InlineData("has space")]
	[InlineData("double..dot")]
	[InlineData("trailing.")]
	[InlineData("1leading")]
	public void ConnectionGuardDecision_WithACodeOutsideTheGrammar_Throws(string code)
	{
		// Act and Assert
		ArgumentException allowing = Assert.Throws<ArgumentException>(() => new ConnectionGuardDecision { Allowed = true, ReasonCode = code });
		ArgumentException denying = Assert.Throws<ArgumentException>(() => ConnectionGuardDecision.Deny(code));
		Assert.DoesNotContain("Upper", allowing.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("space", denying.Message, StringComparison.Ordinal);
		Assert.Throws<ArgumentException>(() => ConnectionGuardDecision.Deny(new string('a', 65)));
		Assert.Throws<ArgumentNullException>(() => new ConnectionGuardDecision { Allowed = true, ReasonCode = null! });
		Assert.Throws<ArgumentNullException>(() => ConnectionGuardDecision.Deny(null!));
	}

	/// <summary>
	/// Verifies the defaults of the decisions: the allowed code is the default of the reason code, so a decision that is built with an object initializer and no code is valid; a refusal names its own code and is busy
	/// unless it says otherwise; and that a refusal that is not defined is refused.
	/// </summary>
	[Fact]
	public void ConnectionGuardDecision_HasTheDefaultCodeAndTheDefaultRefusal()
	{
		// Act
		ConnectionGuardDecision allow = ConnectionGuardDecision.Allow();
		ConnectionGuardDecision initialized = new() { Allowed = true };
		ConnectionGuardDecision deny = ConnectionGuardDecision.Deny("guard.denied");
		ConnectionGuardDecision locked = ConnectionGuardDecision.Deny("lockout.limit", ConnectionRefusal.LockedOut);

		// Assert
		Assert.True(allow.Allowed);
		Assert.Equal(ConnectionGuardDecision.ALLOWED_CODE, allow.ReasonCode);
		Assert.Equal("guard.allowed", ConnectionGuardDecision.ALLOWED_CODE);
		Assert.Equal(allow, initialized);
		Assert.False(deny.Allowed);
		Assert.Equal("guard.denied", deny.ReasonCode);
		Assert.Equal(ConnectionRefusal.Busy, deny.Refusal);
		Assert.Equal(ConnectionRefusal.LockedOut, locked.Refusal);
		Assert.Equal(locked, deny with { ReasonCode = "lockout.limit", Refusal = ConnectionRefusal.LockedOut });
		Assert.Throws<ArgumentOutOfRangeException>(() => ConnectionGuardDecision.Deny("guard.denied", (ConnectionRefusal)7));
		Assert.Throws<ArgumentOutOfRangeException>(() => new ConnectionGuardDecision { Allowed = false, ReasonCode = "guard.denied", Refusal = (ConnectionRefusal)(-1) });
	}

	/// <summary>
	/// Verifies that the numeric values of the enumerations of the contract are fixed, because a guard may store or compare them.
	/// </summary>
	[Fact]
	public void TheEnumerationsOfTheContract_HaveTheFixedValues()
	{
		// Act and Assert
#pragma warning disable GBNP0003 // the pin covers the experimental value of the endpoint model
		Assert.Equal([(ConnectionPurpose.Session, 0), (ConnectionPurpose.FileChannel, 1), (ConnectionPurpose.Endpoint, 2)], Enum.GetValues<ConnectionPurpose>().Select(static value => (value, (int)value)));
#pragma warning restore GBNP0003
		Assert.Equal([(ConnectionRefusal.Busy, 0), (ConnectionRefusal.LockedOut, 1)], Enum.GetValues<ConnectionRefusal>().Select(static value => (value, (int)value)));
		Assert.Equal(
			[(ConnectionAttemptResult.Connected, 0), (ConnectionAttemptResult.Failed, 1), (ConnectionAttemptResult.Cancelled, 2), (ConnectionAttemptResult.NotAttempted, 3)],
			Enum.GetValues<ConnectionAttemptResult>().Select(static value => (value, (int)value)));
	}

	/// <summary>
	/// Verifies that what an attempt prints is the kind and the number only, because the host, the identity and the fingerprint must not reach a log by accident.
	/// </summary>
	[Fact]
	public void ConnectionAttempt_ToString_PrintsTheKindAndTheNumberOnly()
	{
		// Arrange
		ConnectionAttempt attempt = Attempt(2, 3);

		// Act
		string text = attempt.ToString();

		// Assert
		Assert.Equal("ConnectionAttempt { SendCommand, 2 of 3 }", text);
		Assert.DoesNotContain(ClientRig.HOST, text, StringComparison.Ordinal);
		Assert.DoesNotContain("fingerprint", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the exception of a refusal is of the type and the kind the refusal asks for, with fixed text that holds the reason code and nothing else.
	/// </summary>
	[Fact]
	public void Refusal_BuildsTheExceptionOfTheKindWithFixedText()
	{
		// Act
		NetTillerException busy = ConnectionGuardChain.Refusal(ConnectionGuardDecision.Deny("rate.limited"));
		NetTillerException locked = ConnectionGuardChain.Refusal(ConnectionGuardDecision.Deny("lockout.limit", ConnectionRefusal.LockedOut));

		// Assert
		Assert.IsType<DeviceBusyException>(busy);
		Assert.Equal("The connection was refused by a connection guard (reason code: rate.limited). No connection was opened to the device.", busy.Message);
		DeviceAuthenticationException lockout = Assert.IsType<DeviceAuthenticationException>(locked);
		Assert.Equal("The connection was refused by a connection guard to protect the account from a lockout (reason code: lockout.limit). The device was not contacted.", lockout.Message);
		Assert.Equal(NetTillerFailureKind.LockoutGuard, lockout.FailureKind);
		Assert.False(lockout.IsDeviceRefusal);
		Assert.Throws<ArgumentNullException>(() => ConnectionGuardChain.Refusal(null!));
	}

	#endregion

	#region The chain

	/// <summary>
	/// Verifies the argument checks of the chain and of the helpers it is built from.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TheChain_RejectsNullArguments()
	{
		// Arrange
		ConnectionGuardChain chain = Chain(new RecordingGuard());

		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => new ConnectionGuardChain(null!, _time, TimeSpan.FromSeconds(1)));
		Assert.Throws<ArgumentNullException>(() => new ConnectionGuardChain([new RecordingGuard()], null!, TimeSpan.FromSeconds(1)));
		Assert.Throws<ArgumentNullException>(() => new ConnectionGuardChain([null!], _time, TimeSpan.FromSeconds(1)));
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await chain.ConnectAsync(null!, static _ => Task.FromResult(1), Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await chain.ConnectAsync<int>(Attempt(), null!, Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await ConnectionGuardChain.AskAsync(null!, Attempt(), Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await ConnectionGuardChain.AskAsync(new RecordingGuard(), null!, Ct));
		Assert.Throws<ArgumentNullException>(() => CredentialFingerprints.Of(null!, new DeviceConnectionOptions { Host = ClientRig.HOST, Port = 22, DeviceType = "linux", Transport = TransportDescriptor.ForSshLike() }));
	}

	/// <summary>
	/// Verifies that a chain with no guard connects and returns what the connect returned, and that the exception of a connect is thrown as it is.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TheChain_WithNoGuard_ConnectsAndPassesOnTheResultAndTheFailure()
	{
		// Arrange
		ConnectionGuardChain chain = Chain();
		InvalidOperationException failure = new("connect failed");

		// Act
		int result = await chain.ConnectAsync(Attempt(), static _ => Task.FromResult(42), Ct);
		InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => chain.ConnectAsync<int>(Attempt(), _ => throw failure, Ct));

		// Assert
		Assert.Equal(42, result);
		Assert.Same(failure, thrown);
	}

	/// <summary>
	/// Verifies that the search for a refusal by the device is bounded: a refusal within the exceptions it wraps is found, and one buried below the bound is not, so a very long chain cannot hang the client.
	/// </summary>
	/// <param name="depth">How many exceptions wrap the refusal.</param>
	/// <param name="expected">Whether the guard is told that the device refused the credentials.</param>
	[Theory]
	[InlineData(10, true)]
	[InlineData(200, false)]
	public async Task TheChain_SearchesAWrappedRefusalOnlyToABound(int depth, bool expected)
	{
		// Arrange
		RecordingGuard guard = new();
		ConnectionGuardChain chain = Chain(guard);
		Exception failure = new DeviceAuthenticationException("denied") { IsDeviceRefusal = true };
		for (int level = 0; level < depth; level++)
		{
			failure = new InvalidOperationException("wrapper", failure);
		}

		// Act
		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => chain.ConnectAsync<int>(Attempt(), _ => throw failure, Ct));

		// Assert
		Assert.Equal(expected, Assert.Single(guard.Outcomes).Outcome.IsDeviceRefusal);
	}

	/// <summary>
	/// Verifies that a connect that ends with a cancellation that the caller did not ask for (a timeout inside a transport, for example) is told to the guard as a failure with no category, and not as a cancellation.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TheChain_TellsTheGuardACancellationThatTheCallerDidNotAskForAsAFailure()
	{
		// Arrange
		RecordingGuard guard = new();
		ConnectionGuardChain chain = Chain(guard);

		// Act
		_ = await Assert.ThrowsAsync<OperationCanceledException>(() => chain.ConnectAsync<int>(Attempt(), static _ => throw new OperationCanceledException("a timeout inside the transport"), Ct));

		// Assert
		ConnectionAttemptOutcome outcome = Assert.Single(guard.Outcomes).Outcome;
		Assert.Equal(ConnectionAttemptResult.Failed, outcome.Result);
		Assert.Null(outcome.FailureKind);
		Assert.False(outcome.IsDeviceRefusal);
	}

	/// <summary>
	/// Verifies that the chain asks the failure classifiers of the container for the category of a failure that is not an exception of NetTiller, so a guard learns it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TheChain_GivesTheGuardTheCategoryThatAClassifierGivesAForeignFailure()
	{
		// Arrange
		RecordingGuard guard = new();
		ConnectionGuardChain chain = new([guard], _time, TimeSpan.FromSeconds(1), classifier: new FixedClassifier(NetTillerFailureKind.ConnectTimeout));

		// Act
		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => chain.ConnectAsync<int>(Attempt(), static _ => throw new InvalidOperationException("foreign"), Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.ConnectTimeout, Assert.Single(guard.Outcomes).Outcome.FailureKind);
	}

	private sealed class FixedClassifier(NetTillerFailureKind kind) : IFailureClassifier
	{
		public FailureClassification? Classify(Exception exception) => new(kind, IsRetriable: false, DeviceStateImpact.None);
	}

	#endregion
}
