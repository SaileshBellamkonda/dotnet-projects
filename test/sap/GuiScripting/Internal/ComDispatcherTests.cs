// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Tests of <see cref="ComDispatcher"/> against plain .NET objects: late binding, bounded retry of a busy call, and translation of failures.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "CA2201:Do not raise reserved exception types", Justification = "COMException is the failure that SAP GUI raises, so the tests raise it.")]
public sealed class ComDispatcherTests
{
	private const int RPC_E_CALL_REJECTED = unchecked((int)0x80010001);
	private const int RPC_E_SERVERCALL_RETRYLATER = unchecked((int)0x8001010A);

	private static ComDispatcher NewDispatcher(SteppingTimeProvider time, int retries = 5) =>
		new(Options.Create(new SapGuiScriptingOptions { CallRejectedRetryCount = retries }), time, NullLogger<ComDispatcher>.Instance);

	/// <summary>
	/// Verifies that a property is read and written by name.
	/// </summary>
	[Fact]
	public void GetProperty_And_SetProperty_ReadAndWriteByName()
	{
		// Arrange
		ComDispatcher dispatcher = NewDispatcher(new SteppingTimeProvider());
		Target target = new() { Name = "before" };

		// Act
		dispatcher.SetProperty(target, nameof(Target.Name), "after");
		object? value = dispatcher.GetProperty(target, nameof(Target.Name));

		// Assert
		Assert.Equal("after", value);
	}

	/// <summary>
	/// Verifies that a method is called with its arguments and that its result is returned.
	/// </summary>
	[Fact]
	public void Invoke_PassesArgumentsAndReturnsResult()
	{
		// Arrange
		ComDispatcher dispatcher = NewDispatcher(new SteppingTimeProvider());

		// Act
		object? sum = dispatcher.Invoke(new Target(), nameof(Target.Add), 2, 3);

		// Assert
		Assert.Equal(5, sum);
	}

	/// <summary>
	/// Verifies that a call that SAP GUI rejects as busy is retried, one poll interval apart, until it succeeds.
	/// </summary>
	/// <param name="hresult">The HRESULT of the rejection.</param>
	[Theory]
	[InlineData(RPC_E_CALL_REJECTED)]
	[InlineData(RPC_E_SERVERCALL_RETRYLATER)]
	public void Invoke_CallRejected_IsRetriedUntilItSucceeds(int hresult)
	{
		// Arrange
		SteppingTimeProvider time = new();
		ComDispatcher dispatcher = NewDispatcher(time);
		Target target = new() { FailuresBeforeSuccess = 2, FailureHResult = hresult };

		// Act
		object? result = dispatcher.Invoke(target, nameof(Target.Flaky));

		// Assert
		Assert.Equal(42, result);
		Assert.Equal(3, target.Calls);
		Assert.Equal([TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(200)], time.Delays);
	}

	/// <summary>
	/// Verifies that the retries are bounded by <see cref="SapGuiScriptingOptions.CallRejectedRetryCount"/> and that the failure then surfaces with its cause.
	/// </summary>
	[Fact]
	public void Invoke_CallRejectedBeyondRetryCount_ThrowsSapGuiException()
	{
		// Arrange
		ComDispatcher dispatcher = NewDispatcher(new SteppingTimeProvider(), retries: 3);
		Target target = new() { FailuresBeforeSuccess = int.MaxValue, FailureHResult = RPC_E_CALL_REJECTED };

		// Act
		SapGuiException exception = Assert.Throws<SapGuiException>(() => dispatcher.Invoke(target, nameof(Target.Flaky)));

		// Assert
		Assert.Equal(4, target.Calls);
		Assert.Equal(nameof(Target.Flaky), exception.MemberName);
		Assert.IsType<COMException>(exception.InnerException);
	}

	/// <summary>
	/// Verifies that a retry count of zero disables retrying.
	/// </summary>
	[Fact]
	public void Invoke_RetryCountZero_DoesNotRetry()
	{
		// Arrange
		ComDispatcher dispatcher = NewDispatcher(new SteppingTimeProvider(), retries: 0);
		Target target = new() { FailuresBeforeSuccess = 1, FailureHResult = RPC_E_SERVERCALL_RETRYLATER };

		// Act
		Assert.Throws<SapGuiException>(() => dispatcher.Invoke(target, nameof(Target.Flaky)));

		// Assert
		Assert.Equal(1, target.Calls);
	}

	/// <summary>
	/// Verifies that another COM failure is not retried and is translated into a <see cref="SapGuiException"/> with the member name and the HRESULT.
	/// </summary>
	[Fact]
	public void Invoke_OtherComFailure_IsNotRetriedAndCarriesMemberAndHResult()
	{
		// Arrange
		SteppingTimeProvider time = new();
		ComDispatcher dispatcher = NewDispatcher(time);
		Target target = new() { FailuresBeforeSuccess = int.MaxValue, FailureHResult = 619 };

		// Act
		SapGuiException exception = Assert.Throws<SapGuiException>(() => dispatcher.Invoke(target, nameof(Target.Flaky)));

		// Assert
		Assert.Equal(1, target.Calls);
		Assert.Empty(time.Delays);
		Assert.Equal(nameof(Target.Flaky), exception.MemberName);
		Assert.Contains("0x0000026B", exception.Message, StringComparison.Ordinal);
		Assert.Equal(619, Assert.IsType<COMException>(exception.InnerException).HResult);
	}

	/// <summary>
	/// Verifies that a member that the SAP GUI release does not have is reported as such.
	/// </summary>
	[Fact]
	public void Invoke_UnknownMember_SaysThatTheReleaseLacksIt()
	{
		// Arrange
		ComDispatcher dispatcher = NewDispatcher(new SteppingTimeProvider());
		Target target = new() { FailuresBeforeSuccess = int.MaxValue, FailureHResult = unchecked((int)0x80020006) };

		// Act
		SapGuiException exception = Assert.Throws<SapGuiException>(() => dispatcher.Invoke(target, nameof(Target.Flaky)));

		// Assert
		Assert.Contains("has no such member", exception.Message, StringComparison.Ordinal);
		Assert.Equal(nameof(Target.Flaky), exception.MemberName);
	}

	/// <summary>
	/// Verifies that error 624 is reported as scripting being unavailable.
	/// </summary>
	[Fact]
	public void Invoke_ScriptingDisabledByServer_ThrowsScriptingUnavailable()
	{
		// Arrange
		ComDispatcher dispatcher = NewDispatcher(new SteppingTimeProvider());
		Target target = new() { FailuresBeforeSuccess = int.MaxValue, FailureHResult = 624 };

		// Act
		SapGuiScriptingUnavailableException exception = Assert.Throws<SapGuiScriptingUnavailableException>(() => dispatcher.Invoke(target, nameof(Target.Flaky)));

		// Assert
		Assert.Equal(nameof(Target.Flaky), exception.MemberName);
	}

	/// <summary>
	/// Verifies that a failure that is not a COM failure is wrapped, with the original exception as the cause.
	/// </summary>
	[Fact]
	public void Invoke_MethodThrows_WrapsTheOriginalException()
	{
		// Arrange
		ComDispatcher dispatcher = NewDispatcher(new SteppingTimeProvider());

		// Act
		SapGuiException exception = Assert.Throws<SapGuiException>(() => dispatcher.Invoke(new Target(), nameof(Target.Explode)));

		// Assert
		Assert.IsType<InvalidOperationException>(exception.InnerException);
		Assert.Contains("explosion", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a member that does not exist is reported as a <see cref="SapGuiException"/>.
	/// </summary>
	[Fact]
	public void Invoke_UnknownMember_ThrowsSapGuiException()
	{
		// Arrange
		ComDispatcher dispatcher = NewDispatcher(new SteppingTimeProvider());

		// Act
		SapGuiException exception = Assert.Throws<SapGuiException>(() => dispatcher.Invoke(new Target(), "NoSuchMember"));

		// Assert
		Assert.Equal("NoSuchMember", exception.MemberName);
	}

	/// <summary>
	/// Verifies the argument checks.
	/// </summary>
	[Fact]
	public void Invoke_InvalidArguments_Throw()
	{
		// Arrange
		ComDispatcher dispatcher = NewDispatcher(new SteppingTimeProvider());

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => dispatcher.Invoke(null!, "Add"));
		Assert.Throws<ArgumentException>(() => dispatcher.Invoke(new Target(), " "));
	}

	/// <summary>
	/// Verifies that releasing an object that is not a COM object, or a <see langword="null"/>, does nothing.
	/// </summary>
	[Fact]
	public void Release_NonComObjectAndNull_DoNothing()
	{
		// Arrange
		ComDispatcher dispatcher = NewDispatcher(new SteppingTimeProvider());

		// Act
		Exception? failure = Record.Exception(() =>
		{
			dispatcher.Release(new Target());
			dispatcher.Release(null);
		});

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies the constructor checks.
	/// </summary>
	[Fact]
	public void Constructor_NullArguments_Throw()
	{
		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => new ComDispatcher(null!, TimeProvider.System, NullLogger<ComDispatcher>.Instance));
		Assert.Throws<ArgumentNullException>(() => new ComDispatcher(Options.Create(new SapGuiScriptingOptions()), null!, NullLogger<ComDispatcher>.Instance));
		Assert.Throws<ArgumentNullException>(() => new ComDispatcher(Options.Create(new SapGuiScriptingOptions()), TimeProvider.System, null!));
	}

	/// <summary>A plain object with the member shapes the dispatcher calls.</summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the tests.")]
	private sealed class Target
	{
		public string Name { get; set; } = string.Empty;

		public int FailuresBeforeSuccess { get; set; }

		public int FailureHResult { get; set; }

		public int Calls { get; private set; }

		[SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Called through reflection on an instance.")]
		public int Add(int first, int second) => first + second;

		public int Flaky()
		{
			Calls++;
			if (Calls <= FailuresBeforeSuccess)
			{
				throw new COMException("SAP GUI failure", FailureHResult);
			}

			return 42;
		}

		[SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Called through reflection on an instance.")]
		public void Explode() => throw new InvalidOperationException("explosion");
	}
}
