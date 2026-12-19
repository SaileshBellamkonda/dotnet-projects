// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

internal sealed partial class SapGuiSession
{
	private bool _capturing;
	private IComDispatcher? _dispatcher;

	/// <summary>
	/// Gets the dispatcher for calls whose failure reaches the caller; it captures the screen when that is enabled.
	/// </summary>
	internal IComDispatcher Dispatcher =>
		_dispatcher ??= Context.Options.FailureCapture.Enabled ? new CapturingComDispatcher(Context.Dispatcher, this) : Context.Dispatcher;

	/// <inheritdoc />
	public SapGuiScreenCapture CaptureScreen()
	{
		ThrowIfDisposed();
		return Record();
	}

	/// <summary>
	/// Attaches a screen capture to a failure that is about to reach the caller, when that is enabled.
	/// </summary>
	/// <typeparam name="TException">The exception type.</typeparam>
	/// <param name="exception">The failure.</param>
	/// <returns>The same exception, so that a caller can throw the result.</returns>
	internal TException Failed<TException>(TException exception)
		where TException : SapGuiException
	{
		if (Context.Options.FailureCapture.Enabled && !_capturing && exception.ScreenCapture is null)
		{
			exception.ScreenCapture = Record();
		}

		return exception;
	}

	// The system is read only when a listener wants the span.
	private Activity? StartActivity(string name)
	{
		Activity? activity = SapGuiTracing.Source.StartActivity(name, ActivityKind.Client);
		if (activity is { IsAllDataRequested: true })
		{
			try
			{
				activity.SetTag(SapGuiTracing.SYSTEM_TAG, Info.SystemName);
			}
			catch (SapGuiException)
			{
				// A session that cannot say where it is still runs the operation, whose own failure then reaches the caller.
			}
		}

		return activity;
	}

	private SapGuiScreenCapture Record()
	{
		bool nested = _capturing;
		_capturing = true;
		try
		{
			return SapGuiScreenRecorder.Capture(this, ComObject);
		}
		finally
		{
			_capturing = nested;
		}
	}

	private void WaitFor(Func<bool> condition, TimeSpan? timeout, string description, CancellationToken cancellationToken)
	{
		try
		{
			Context.Waiter.Until(condition, timeout, description, cancellationToken);
		}
		catch (SapGuiTimeoutException ex)
		{
			Failed(ex);
			throw;
		}
	}
}
