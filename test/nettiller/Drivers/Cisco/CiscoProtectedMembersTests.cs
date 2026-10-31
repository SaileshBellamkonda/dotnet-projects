// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the members of the Cisco drivers that a subclass, reflection or a test assembly with the internals can reach and that the engine never calls with a missing argument: the two protected hooks of the ASA driver, the commit of the driver of IOS XR and the request that it builds for it, with
/// their options, the options of the commit, and the private helper of the ASA driver that writes the one log message of the package and swallows a fault of the logger.
/// </summary>
/// <remarks>
/// <para>
/// The drivers are sealed and the core grants this project nothing, so the protected hooks are reached by reflection with <see cref="ProtectedDriverMembers"/>. A hook that is an async method reports a missing argument in the task it returns. The private helpers of the ASA
/// driver that run its login dialogue and type the user name (<c>RunLoginDialogueAsync</c> and <c>TypeUserNameAsync</c>) are private, take the context of an open session that the engine always supplies and carry no guard of their own, so they are not called with a missing
/// argument here: their behaviour is tested through scripted sessions.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoProtectedMembersTests
{
	private const int IGNORED_FAILURE = 14200;

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that the hook that prepares the session of the ASA refuses a missing context, names it, and writes nothing, so the engine can never reach a preparation without the context of a session.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task PrepareAsync_WithoutAContext_ThrowsAndNamesTheContext()
	{
		// Arrange
		CiscoAsaDriver driver = new();

		// Act
		ArgumentNullException failure = await Assert.ThrowsAsync<ArgumentNullException>(() => ProtectedDriverMembers.PrepareAsync(driver, null, Ct));

		// Assert
		Assert.Equal("context", failure.ParamName);
	}

	/// <summary>
	/// Verifies that the hook that enters the privileged mode of the ASA refuses a missing context, with a command or without one, names the context, and writes nothing.
	/// </summary>
	/// <param name="command">The command that the caller names, or <see langword="null"/> for the one of the description.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData(null)]
	[InlineData("enable")]
	public async Task EnterEnableAsync_WithoutAContext_ThrowsAndNamesTheContext(string? command)
	{
		// Arrange
		CiscoAsaDriver driver = new();

		// Act
		ArgumentNullException failure = await Assert.ThrowsAsync<ArgumentNullException>(() => ProtectedDriverMembers.EnterEnableAsync(driver, null, command, Ct));

		// Assert
		Assert.Equal("context", failure.ParamName);
	}

	/// <summary>
	/// Verifies that the commit of the driver of IOS XR refuses a missing session first and names it: the check of the session comes before the check of the options, so a call with neither names the session.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task CommitAsync_WithoutASession_ThrowsAndNamesTheSession()
	{
		// Arrange
		CiscoXrDriver driver = new();
		CiscoXrCommitOptions options = new();

		// Act
		ArgumentNullException withOptions = await Assert.ThrowsAsync<ArgumentNullException>(() => driver.CommitAsync(null!, options, Ct));
		ArgumentNullException withNeither = await Assert.ThrowsAsync<ArgumentNullException>(() => driver.CommitAsync(null!, null!, Ct));

		// Assert
		Assert.Equal("session", withOptions.ParamName);
		Assert.Equal("session", withNeither.ParamName);
	}

	/// <summary>
	/// Verifies that the commit of the driver of IOS XR refuses missing options, names them, and writes nothing to an open session: the guard fires before the first write.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task CommitAsync_WithoutOptions_ThrowsAndNamesTheOptionsAndWritesNothing()
	{
		// Arrange
		XrScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		int writes = transport.Writes.Count;
		CiscoXrDriver driver = new();

		// Act
		ArgumentNullException failure = await Assert.ThrowsAsync<ArgumentNullException>(() => driver.CommitAsync(session, null!, Ct));

		// Assert
		Assert.Equal("options", failure.ParamName);
		Assert.Equal(writes, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that the building of the request of a commit of IOS XR refuses missing options and names them.
	/// </summary>
	[Fact]
	public void PlanOf_WithoutOptions_ThrowsAndNamesTheOptions()
	{
		// Arrange
		CiscoXrDriver driver = new();

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => driver.PlanOf(null!));

		// Assert
		Assert.Equal("options", failure.ParamName);
	}

	/// <summary>
	/// Verifies the options of the commit of IOS XR at the edge of the one value they check: the read timeout is two minutes unless the caller says otherwise, zero is accepted, and a negative value is refused with the name of the property.
	/// </summary>
	[Fact]
	public void CommitOptions_WithAReadTimeout_AcceptsZeroAndRefusesANegativeValue()
	{
		// Act
		CiscoXrCommitOptions byDefault = new();
		CiscoXrCommitOptions zero = new() { ReadTimeout = TimeSpan.Zero };
		ArgumentOutOfRangeException failure = Assert.Throws<ArgumentOutOfRangeException>(() => new CiscoXrCommitOptions { ReadTimeout = TimeSpan.FromTicks(-1) });

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(120), byDefault.ReadTimeout);
		Assert.Equal(TimeSpan.Zero, zero.ReadTimeout);
		Assert.Equal("ReadTimeout", failure.ParamName);
	}

	/// <summary>
	/// Verifies what the helper that writes the message of the ignored failure does with the arguments that the driver never passes: a missing logger fails inside the guarded block and the failure is swallowed, as is a missing exception, so neither throws and nothing is
	/// written; a missing device type is written as a missing value of the structured entry, once, with the name of the type of the failure.
	/// </summary>
	[Fact]
	public void IgnoredFailure_WithAMissingArgument_SwallowsAMissingLoggerAndAMissingExceptionAndWritesAMissingDeviceTypeAsNothing()
	{
		// Arrange
		RecordingLogger withoutException = new();
		RecordingLogger withoutDeviceType = new();

		// Act
		Exception? missingLogger = Record.Exception(static () => ProtectedDriverMembers.IgnoredFailure(null, new InvalidOperationException("failure"), "cisco_asa"));
		Exception? missingException = Record.Exception(() => ProtectedDriverMembers.IgnoredFailure(withoutException, null, "cisco_asa"));
		Exception? missingDeviceType = Record.Exception(() => ProtectedDriverMembers.IgnoredFailure(withoutDeviceType, new InvalidOperationException("failure"), null));

		// Assert
		Assert.Null(missingLogger);
		Assert.Null(missingException);
		Assert.Empty(withoutException.Events);
		Assert.Null(missingDeviceType);
		LoggedEvent entry = Assert.Single(withoutDeviceType.Events);
		Assert.Equal(IGNORED_FAILURE, entry.EventId);
		Assert.Null(entry.State["DeviceType"]);
		Assert.Equal("InvalidOperationException", entry.State["ExceptionType"]);
	}

	/// <summary>
	/// Verifies that the helper writes only the name of the type of the failure: the text of the exception, which may hold anything the device or the caller supplied, never reaches the log.
	/// </summary>
	[Fact]
	public void IgnoredFailure_WithAnExceptionThatHoldsText_WritesTheTypeNameAndNotTheText()
	{
		// Arrange
		RecordingLogger logger = new();

		// Act
		ProtectedDriverMembers.IgnoredFailure(logger, new InvalidOperationException("secret-text-of-the-failure"), "cisco_asa");

		// Assert
		LoggedEvent entry = Assert.Single(logger.Events);
		Assert.Equal(LogLevel.Debug, entry.Level);
		Assert.Equal("A best-effort operation failed and was ignored. DeviceType=cisco_asa, Error=InvalidOperationException.", entry.Message);
		Assert.Null(entry.Exception);
		Assert.DoesNotContain("secret-text-of-the-failure", logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the helper swallows a fault of the logger, from the write alone or from the check of the level as well, and lets the one fault that nothing can recover from, <see cref="OutOfMemoryException"/>, escape.
	/// </summary>
	/// <param name="throwFromIsEnabled">Whether the logger throws from the check of the level as well as from the write.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Usage", "CA2201:Do not raise reserved exception types", Justification = "The test plays the logger of a process that ran out of memory, which is the one fault the helper must not swallow.")]
	public void IgnoredFailure_WhenTheLoggerThrows_SwallowsEveryFaultButOutOfMemory(bool throwFromIsEnabled)
	{
		// Arrange
		ThrowingLogger broken = new(static () => new InvalidOperationException("The logger is broken."), throwFromIsEnabled);
		ThrowingLogger exhausted = new(static () => new OutOfMemoryException(), throwFromIsEnabled);
		broken.Arm();
		exhausted.Arm();

		// Act
		Exception? swallowed = Record.Exception(() => ProtectedDriverMembers.IgnoredFailure(broken, new InvalidOperationException("failure"), "cisco_asa"));
		Exception? escaped = Record.Exception(() => ProtectedDriverMembers.IgnoredFailure(exhausted, new InvalidOperationException("failure"), "cisco_asa"));

		// Assert
		Assert.Null(swallowed);
		Assert.Equal(1, broken.Faults);
		Assert.IsType<OutOfMemoryException>(escaped);
		Assert.Equal(1, exhausted.Faults);
	}
}
