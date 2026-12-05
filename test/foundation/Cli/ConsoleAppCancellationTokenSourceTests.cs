// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.Cli;

/// <summary>
/// Tests the lifecycle of <see cref="ConsoleAppCancellationTokenSource"/>.
/// </summary>
/// <remarks>
/// <para>
/// A test cannot raise <see cref="Console.CancelKeyPress"/> or <see cref="AppDomain.ProcessExit"/>, so what the type does on a
/// signal is not covered here.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConsoleAppCancellationTokenSourceTests
{
	[Fact]
	public void Token_BeforeAnySignal_IsNotCancelled()
	{
		using ConsoleAppCancellationTokenSource source = new();

		Assert.True(source.Token.CanBeCanceled);
		Assert.False(source.Token.IsCancellationRequested);
	}

	[Fact]
	public void Dispose_CancelsTheToken()
	{
		ConsoleAppCancellationTokenSource source = new();
		CancellationToken token = source.Token;
		int cancellations = 0;
		using CancellationTokenRegistration registration = token.Register(() => cancellations++);

		source.Dispose();

		Assert.True(token.IsCancellationRequested);
		Assert.Equal(1, cancellations);
	}

	[Fact]
	public void Dispose_CalledTwice_DoesNothingTheSecondTime()
	{
		ConsoleAppCancellationTokenSource source = new();
		int cancellations = 0;
		using CancellationTokenRegistration registration = source.Token.Register(() => cancellations++);
		source.Dispose();

		source.Dispose();

		Assert.Equal(1, cancellations);
	}

	// The signal events are static, so an instance they still hold cannot be collected.
	[Fact]
	public void Dispose_DetachesTheSignalHandlers()
	{
		WeakReference<ConsoleAppCancellationTokenSource> disposed = CreateAndDispose();
		WeakReference<ConsoleAppCancellationTokenSource> live = Create();

		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();

		Assert.False(disposed.TryGetTarget(out _));
		Assert.True(live.TryGetTarget(out ConsoleAppCancellationTokenSource? attached));
		attached.Dispose();
	}

	// Not inlined, so that no local of the test method keeps the instance alive.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static WeakReference<ConsoleAppCancellationTokenSource> CreateAndDispose()
	{
		ConsoleAppCancellationTokenSource source = new();
		source.Dispose();

		return new WeakReference<ConsoleAppCancellationTokenSource>(source);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The test disposes the instance through the weak reference.")]
	private static WeakReference<ConsoleAppCancellationTokenSource> Create() => new(new ConsoleAppCancellationTokenSource());
}
