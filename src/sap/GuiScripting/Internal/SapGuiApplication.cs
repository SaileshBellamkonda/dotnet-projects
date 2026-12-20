// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The late-bound <see cref="ISapGuiApplication"/>.
/// </summary>
/// <remarks>
/// <para>
/// Connections and sessions that the application hands out are adopted and released with it.
/// </para>
/// </remarks>
internal sealed class SapGuiApplication : SapGuiComObject, ISapGuiApplication
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SapGuiApplication"/> class.
	/// </summary>
	/// <param name="context">The shared collaborators.</param>
	/// <param name="application">The <c>GuiApplication</c> COM object; the wrapper takes over the reference.</param>
	/// <param name="version">The release that SAP GUI reported.</param>
	internal SapGuiApplication(SapGuiContext context, object application, SapGuiVersion version)
		: base(context, application)
	{
		Version = version;
	}

	/// <inheritdoc />
	public SapGuiVersion Version { get; }

	/// <inheritdoc />
	public ISapGuiCapabilities Capabilities { get; } = new SapGuiCapabilities();

	/// <inheritdoc />
	public IReadOnlyList<ISapGuiConnection> Connections
	{
		get
		{
			ThrowIfDisposed();
			List<object> children = Context.Dispatcher.GetChildren(ComObject);
			List<ISapGuiConnection> connections = new(children.Count);
			foreach (object child in children)
			{
				connections.Add(Adopt(new SapGuiConnection(Context, child)));
			}

			return connections;
		}
	}

	/// <inheritdoc />
	public ISapGuiSession? ActiveSession
	{
		get
		{
			ThrowIfDisposed();
			object? session = Context.Dispatcher.GetProperty(ComObject, SapGuiMembers.ACTIVE_SESSION);
			return session is null ? null : Adopt(new SapGuiSession(Context, session, this));
		}
	}

	/// <inheritdoc />
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "A non-matching session is disposed in the finally block; a matching one is adopted by the application.")]
	public ISapGuiSession? FindSession(Func<SapGuiSessionInfo, bool> predicate)
	{
		ArgumentNullException.ThrowIfNull(predicate);
		ThrowIfDisposed();

		IComDispatcher dispatcher = Context.Dispatcher;
		List<object> connections = dispatcher.GetChildren(ComObject);
		try
		{
			foreach (object connection in connections)
			{
				if (dispatcher.GetBoolean(connection, SapGuiMembers.DISABLED_BY_SERVER))
				{
					continue;
				}

				List<object> sessions = dispatcher.GetChildren(connection);
				int consumed = 0;
				try
				{
					while (consumed < sessions.Count)
					{
						SapGuiSession session = new(Context, sessions[consumed++], this);
						bool matched = false;
						try
						{
							matched = predicate(session.Info);
						}
						finally
						{
							if (!matched)
							{
								session.Dispose();
							}
						}

						if (matched)
						{
							return Adopt(session);
						}
					}
				}
				finally
				{
					dispatcher.ReleaseAll(sessions.Skip(consumed));
				}
			}

			return null;
		}
		finally
		{
			dispatcher.ReleaseAll(connections);
		}
	}

	/// <inheritdoc />
	public ISapGuiConnection OpenConnection(string logonEntry)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(logonEntry);
		ThrowIfDisposed();

		return Open(SapGuiMembers.OPEN_CONNECTION, logonEntry);
	}

	/// <inheritdoc />
	public ISapGuiConnection OpenConnectionByConnectionString(string connectionString)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
		ThrowIfDisposed();

		return Open(SapGuiMembers.OPEN_CONNECTION_BY_STRING, connectionString);
	}

	/// <inheritdoc />
	public SapGuiLogonResult Logon(string logonEntry, SapGuiLogonRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		return Logon(OpenConnection(logonEntry), request);
	}

	/// <inheritdoc />
	public SapGuiLogonResult LogonByConnectionString(string connectionString, SapGuiLogonRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		return Logon(OpenConnectionByConnectionString(connectionString), request);
	}

	/// <inheritdoc />
	public SapGuiLogonResult LogonWithSingleSignOn(string logonEntry, SapGuiMultipleLogonAction multipleLogon = SapGuiMultipleLogonAction.Fail) =>
		Logon(OpenConnection(logonEntry), session => ((SapGuiSession)session).LogonWithSingleSignOn(multipleLogon));

	/// <inheritdoc />
	public SapGuiLogonResult LogonWithSingleSignOnByConnectionString(string connectionString, SapGuiMultipleLogonAction multipleLogon = SapGuiMultipleLogonAction.Fail) =>
		Logon(OpenConnectionByConnectionString(connectionString), session => ((SapGuiSession)session).LogonWithSingleSignOn(multipleLogon));

	private SapGuiConnection Open(string member, string target)
	{
		object? connection = Context.Dispatcher.Invoke(ComObject, member, target, true, false);
		if (connection is null)
		{
			string errorText = Context.Dispatcher.GetString(ComObject, SapGuiMembers.CONNECTION_ERROR_TEXT);
			throw new SapGuiLogonException(string.IsNullOrEmpty(errorText) ? "SAP GUI could not open the connection." : $"SAP GUI could not open the connection: {errorText}")
			{
				ConnectionErrorText = errorText,
			};
		}

		SapGuiConnection opened = Adopt(new SapGuiConnection(Context, connection));
		if (Context.Options.IconifyNewWindows && !opened.IsScriptingDisabledByServer)
		{
			foreach (ISapGuiSession session in opened.Sessions)
			{
				session.MainWindow.Iconify();
			}
		}

		return opened;
	}

	private SapGuiLogonResult Logon(ISapGuiConnection connection, SapGuiLogonRequest request) => Logon(connection, session => session.Logon(request));

	private SapGuiLogonResult Logon(ISapGuiConnection connection, Func<ISapGuiSession, SapGuiLogonResult> logon)
	{
		bool loggedOn = false;
		try
		{
			IReadOnlyList<ISapGuiSession> sessions = connection.Sessions;
			ISapGuiSession session = sessions.Count > 0 ? sessions[0] : throw new SapGuiLogonException("The new connection has no session.");
			session.WaitReady();
			SapGuiLogonResult result = logon(session);
			loggedOn = result.Succeeded;
			return result;
		}
		finally
		{
			if (!loggedOn)
			{
				Abandon(connection);
			}
		}
	}

	private void Abandon(ISapGuiConnection connection)
	{
		try
		{
			connection.Close();
		}
		catch (SapGuiException)
		{
			// The server may have closed the connection already; the logon failure is what the caller must see.
		}

		DisposeChild(connection);
	}
}
