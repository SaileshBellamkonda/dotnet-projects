// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing.Internal;

/// <summary>
/// The dispatcher of a test: there are no SAP GUI objects, so work needs no STA thread and runs at once.
/// </summary>
internal sealed class InlineSapGuiStaDispatcher : ISapGuiStaDispatcher
{
	public Task<T> InvokeAsync<T>(Func<T> func, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(func);

		if (cancellationToken.IsCancellationRequested)
		{
			return Task.FromCanceled<T>(cancellationToken);
		}

		TaskCompletionSource<T> completion = new();
		try
		{
			completion.SetResult(func());
		}
#pragma warning disable CA1031 // The real dispatcher hands every failure to the caller through the task.
		catch (Exception ex)
#pragma warning restore CA1031
		{
			completion.SetException(ex);
		}

		return completion.Task;
	}

	public Task InvokeAsync(Action action, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(action);

		return InvokeAsync(
			() =>
			{
				action();
				return true;
			},
			cancellationToken);
	}

	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
