// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// An <see cref="ISapGuiAsyncSession"/> that owns the application through which its session was opened.
/// </summary>
internal sealed class SapGuiAsyncSession(ISapGuiStaDispatcher dispatcher, ISapGuiApplication application, ISapGuiSession session) : ISapGuiAsyncSession
{
	private int _disposed;

	/// <inheritdoc />
	public Task<T> RunAsync<T>(Func<ISapGuiSession, T> work, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(work);
		ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

		return dispatcher.InvokeAsync(() => work(session), cancellationToken);
	}

	/// <inheritdoc />
	public Task RunAsync(Action<ISapGuiSession> work, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(work);
		ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

		return dispatcher.InvokeAsync(() => work(session), cancellationToken);
	}

	/// <inheritdoc />
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		try
		{
			await dispatcher.InvokeAsync(application.Dispose, CancellationToken.None).ConfigureAwait(false);
		}
		catch (ObjectDisposedException)
		{
			// The host shut the dispatcher down first; its thread and the COM objects on it are gone.
		}
	}
}
