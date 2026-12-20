// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The late-bound <see cref="ISapGuiConnection"/>.
/// </summary>
/// <remarks>
/// <para>
/// Sessions that the connection hands out are adopted and released with it.
/// </para>
/// </remarks>
internal sealed class SapGuiConnection : SapGuiComObject, ISapGuiConnection
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SapGuiConnection"/> class.
	/// </summary>
	/// <param name="context">The shared collaborators.</param>
	/// <param name="connection">The <c>GuiConnection</c> COM object; the wrapper takes over the reference.</param>
	internal SapGuiConnection(SapGuiContext context, object connection)
		: base(context, connection)
	{
	}

	/// <inheritdoc />
	public string Description
	{
		get
		{
			ThrowIfDisposed();
			return Context.Dispatcher.GetString(ComObject, SapGuiMembers.DESCRIPTION);
		}
	}

	/// <inheritdoc />
	public bool IsScriptingDisabledByServer
	{
		get
		{
			ThrowIfDisposed();
			return Context.Dispatcher.GetBoolean(ComObject, SapGuiMembers.DISABLED_BY_SERVER);
		}
	}

	/// <inheritdoc />
	public IReadOnlyList<ISapGuiSession> Sessions
	{
		get
		{
			ThrowIfDisposed();
			List<object> children = Context.Dispatcher.GetChildren(ComObject);
			List<ISapGuiSession> sessions = new(children.Count);
			foreach (object child in children)
			{
				sessions.Add(Adopt(new SapGuiSession(Context, child, this)));
			}

			return sessions;
		}
	}

	/// <inheritdoc />
	public void Close()
	{
		ThrowIfDisposed();
		SapGuiLog.ConnectionClosing(Context.Logger);
		Context.Dispatcher.Invoke(ComObject, SapGuiMembers.CLOSE_CONNECTION);
	}
}
