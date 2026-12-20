// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// Runs delegates on one dedicated single-threaded apartment (STA) thread so that hosts without an STA can use the thread-affine object model.
/// </summary>
/// <remarks>
/// <para>
/// SAP GUI scripting objects must stay on the thread that obtained them. The dispatcher owns one background STA thread and a work queue; a delegate that calls
/// <see cref="ISapGuiConnector.Connect"/> inside <c>InvokeAsync</c> keeps every COM object on that thread, and only plain results leave it. Objects created inside a delegate
/// must not be returned from it.
/// </para>
/// <para>
/// Work items run one at a time in submission order. Disposing the dispatcher completes the queue, lets pending items finish, and joins the thread. This is the only
/// asynchronous surface of the library; the object model itself is synchronous.
/// </para>
/// </remarks>
public interface ISapGuiStaDispatcher : IAsyncDisposable
{
	/// <summary>
	/// Runs a function on the STA thread and returns its result.
	/// </summary>
	/// <typeparam name="T">The type of the result.</typeparam>
	/// <param name="func">The function to run.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result of <paramref name="func"/>.</returns>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// <para>
	/// Cancellation is honored until the work item starts: the returned task of a waiting item is then canceled at once and the item is never run. Once <paramref name="func"/> has
	/// started it is not interrupted and the cancellation does not affect the returned task, which ends with its result or exception. An exception thrown by
	/// <paramref name="func"/> faults the returned task.
	/// </para>
	/// </remarks>
	Task<T> InvokeAsync<T>(Func<T> func, CancellationToken cancellationToken = default);

	/// <summary>
	/// Runs an action on the STA thread.
	/// </summary>
	/// <param name="action">The action to run.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// <para>
	/// Cancellation is honored until the work item starts: the returned task of a waiting item is then canceled at once and the item is never run. Once <paramref name="action"/> has
	/// started it is not interrupted and the cancellation does not affect the returned task, which ends when the action does. An exception thrown by
	/// <paramref name="action"/> faults the returned task.
	/// </para>
	/// </remarks>
	Task InvokeAsync(Action action, CancellationToken cancellationToken = default);
}
