// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// A session that is used from asynchronous code: every call runs on the STA thread that owns the SAP GUI objects.
/// </summary>
/// <remarks>
/// <para>
/// Components belong to that thread. Read and write them inside <see cref="RunAsync{T}"/>, and return data from it, never a component. The common operations are
/// extension methods in <see cref="SapGuiAsyncSessionExtensions"/>. Disposing releases the session without logging it off.
/// </para>
/// </remarks>
public interface ISapGuiAsyncSession : IAsyncDisposable
{
	/// <summary>
	/// Runs code against the session on its thread and returns the result.
	/// </summary>
	/// <typeparam name="T">The result type.</typeparam>
	/// <param name="work">The code.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what the code returned.</returns>
	/// <remarks>
	/// <para>
	/// Cancellation removes work that has not started; work that is running finishes.
	/// </para>
	/// </remarks>
	Task<T> RunAsync<T>(Func<ISapGuiSession, T> work, CancellationToken cancellationToken = default);

	/// <summary>
	/// Runs code against the session on its thread.
	/// </summary>
	/// <param name="work">The code.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the code has run.</returns>
	Task RunAsync(Action<ISapGuiSession> work, CancellationToken cancellationToken = default);
}
