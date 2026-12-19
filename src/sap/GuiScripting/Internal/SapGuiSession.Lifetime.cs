// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

internal sealed partial class SapGuiSession : SapGuiComObject, ISapGuiSession
{
	/// <inheritdoc />
	public ISapGuiSession CreateSession(TimeSpan? timeout = null)
	{
		ThrowIfDisposed();

		IComDispatcher dispatcher = Context.Dispatcher;
		object connection = dispatcher.GetProperty(ComObject, SapGuiMembers.PARENT) ?? throw new SapGuiException("The session has no connection.") { MemberName = SapGuiMembers.PARENT };
		try
		{
			List<object> existing = dispatcher.GetChildren(connection);
			HashSet<string> knownIds = [];
			try
			{
				foreach (object child in existing)
				{
					knownIds.Add(dispatcher.GetString(child, SapGuiMembers.ID));
				}
			}
			finally
			{
				dispatcher.ReleaseAll(existing);
			}

			SapGuiLog.SessionCreating(Context.Logger);
			using Activity? activity = StartActivity(SapGuiTracing.CREATE_SESSION);
			Dispatcher.Invoke(ComObject, SapGuiMembers.CREATE_SESSION);

			object? created = null;
			WaitFor(() => (created = FindNewSession(connection, knownIds)) is not null, timeout, "the new session to appear", CancellationToken.None);
			SapGuiSession session = new(Context, created!, _owner);
			_owner?.Adopt(session);

			session.WaitReady(timeout);
			if (Context.Options.IconifyNewWindows)
			{
				session.MainWindow.Iconify();
			}

			return session;
		}
		finally
		{
			dispatcher.Release(connection);
		}
	}

	/// <inheritdoc />
	public void Logoff()
	{
		ThrowIfDisposed();
		SapGuiLog.ConnectionClosing(Context.Logger);
		InvokeOnConnection(SapGuiMembers.CLOSE_CONNECTION);
	}

	/// <inheritdoc />
	public void Close()
	{
		ThrowIfDisposed();
		SapGuiLog.SessionClosing(Context.Logger);
		InvokeOnConnection(SapGuiMembers.CLOSE_SESSION, Id);
	}

	private object? FindNewSession(object connection, HashSet<string> knownIds)
	{
		IComDispatcher dispatcher = Context.Dispatcher;
		List<object> children = dispatcher.GetChildren(connection);
		object? found = null;
		foreach (object child in children)
		{
			if (found is null && !knownIds.Contains(dispatcher.GetString(child, SapGuiMembers.ID)))
			{
				found = child;
			}
			else
			{
				dispatcher.Release(child);
			}
		}

		return found;
	}

	private void InvokeOnConnection(string member, params object?[] args)
	{
		IComDispatcher dispatcher = Context.Dispatcher;
		object connection = dispatcher.GetProperty(ComObject, SapGuiMembers.PARENT) ?? throw new SapGuiException("The session has no connection.") { MemberName = SapGuiMembers.PARENT };
		try
		{
			dispatcher.Invoke(connection, member, args);
		}
		finally
		{
			dispatcher.Release(connection);
		}
	}
}
