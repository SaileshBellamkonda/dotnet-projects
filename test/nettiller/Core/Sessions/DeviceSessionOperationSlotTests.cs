// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the operation slot of <see cref="DeviceSession"/>, which the client fills for the duration of one call: a session built by hand has none, a call sets it and clears it, and a late clear of a call that has been
/// replaced leaves the newer call alone.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionOperationSlotTests
{
	private readonly ManualTimeProvider _time = new();

	private static DeviceOperationContext Operation(string actorId) =>
		new(DeviceOperationKind.Execute, "device.example.com", 22, "linux", "device.example.com:22", actor: new OperationActor(actorId));

	private async Task<DeviceSession> OpenAsync() =>
		await TestSessions.OpenAsync("linux", TestSessions.NewTransport(_time), _time);

	/// <summary>
	/// Verifies that a session built by hand serves no operation, so that nothing reads an actor from it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CurrentOperation_OfASessionBuiltByHand_IsNull()
	{
		// Arrange
		await using DeviceSession session = await OpenAsync();

		// Assert
		Assert.Null(session.CurrentOperation);
	}

	/// <summary>
	/// Verifies that beginning an operation shows it on the session and ending it clears the slot.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task BeginOperation_ShowsTheOperation_AndEndOperationClearsIt()
	{
		// Arrange
		await using DeviceSession session = await OpenAsync();
		DeviceOperationContext operation = Operation("alice");

		// Act
		session.BeginOperation(operation);
		DeviceOperationContext? during = session.CurrentOperation;
		session.EndOperation(operation);

		// Assert
		Assert.Same(operation, during);
		Assert.Null(session.CurrentOperation);
	}

	/// <summary>
	/// Verifies that the end of an operation that was replaced meanwhile leaves the newer operation in place, so that a late clear cannot erase the actor of the call that follows.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EndOperation_OfAnOperationThatWasReplaced_LeavesTheNewerOne()
	{
		// Arrange
		await using DeviceSession session = await OpenAsync();
		DeviceOperationContext earlier = Operation("alice");
		DeviceOperationContext later = Operation("bob");
		session.BeginOperation(earlier);
		session.BeginOperation(later);

		// Act
		session.EndOperation(earlier);

		// Assert
		Assert.Same(later, session.CurrentOperation);
	}

	/// <summary>
	/// Verifies that a session that serves a second operation after the first one asked for approval and was approved shows nothing of the first: the slot is empty between the calls, and the operation that begins next has no requested code and no approved code, so
	/// that a session handed back to the pool and reused by another call carries none of the codes of the call before it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task BeginOperation_AfterAnOperationThatAskedForApproval_ShowsTheNewOperationNoCodesOfTheEarlierOne()
	{
		// Arrange
		await using DeviceSession session = await OpenAsync();
		DeviceOperationContext earlier = Operation("alice");
		earlier.NoteApprovalRequired(["policy.change-window"]);
		earlier.NoteApproved(["policy.change-window"]);
		session.BeginOperation(earlier);
		session.EndOperation(earlier);
		DeviceOperationContext? between = session.CurrentOperation;
		DeviceOperationContext later = Operation("bob");

		// Act
		session.BeginOperation(later);

		// Assert
		Assert.Null(between);
		Assert.Same(later, session.CurrentOperation);
		Assert.Empty(session.CurrentOperation!.ApprovalReasonCodes);
		Assert.Empty(session.CurrentOperation.ApprovedReasonCodes);
		Assert.Equal(["policy.change-window"], earlier.ApprovedReasonCodes);
	}

	/// <summary>
	/// Verifies that the arguments are checked.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Arguments_AreChecked()
	{
		// Arrange
		await using DeviceSession session = await OpenAsync();

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(() => session.BeginOperation(null!));
		_ = Assert.Throws<ArgumentNullException>(() => session.EndOperation(null!));
	}
}
