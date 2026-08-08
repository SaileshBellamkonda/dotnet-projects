// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The late-bound <see cref="ISapGuiSession"/>.
/// </summary>
/// <remarks>
/// <para>
/// The session tracks every component COM object that it hands out and releases each of them once, on <see cref="ReleaseComponents"/> or on disposal. Helpers never match
/// localized texts: popups are found by the type of the active window, and status checks use the message type.
/// </para>
/// </remarks>
internal sealed class SapGuiSession : SapGuiComObject, ISapGuiSession
{
	private const string MAIN_WINDOW_ID = "wnd[0]";
	private const string STATUS_BAR_ID = "wnd[0]/sbar";
	private const string USER_AREA_ID = "wnd[0]/usr";
	private const string LOGON_CLIENT_ID = "wnd[0]/usr/txtRSYST-MANDT";
	private const string LOGON_USER_ID = "wnd[0]/usr/txtRSYST-BNAME";
	private const string LOGON_PASSWORD_ID = "wnd[0]/usr/pwdRSYST-BCODE";
	private const string LOGON_LANGUAGE_ID = "wnd[0]/usr/txtRSYST-LANGU";
	private const string MULTI_LOGON_CONTINUE_ID = "wnd[1]/usr/radMULTI_LOGON_OPT1";
	private const string MULTI_LOGON_END_OTHERS_ID = "wnd[1]/usr/radMULTI_LOGON_OPT2";
	private const string MULTI_LOGON_TERMINATE_ID = "wnd[1]/usr/radMULTI_LOGON_OPT3";
	private const int MAX_MESSAGE_PARAMETERS = 4;

	private readonly List<object> _tracked = [];
	private readonly SapGuiComObject? _owner;

	/// <summary>
	/// Initializes a new instance of the <see cref="SapGuiSession"/> class.
	/// </summary>
	/// <param name="context">The shared collaborators.</param>
	/// <param name="session">The <c>GuiSession</c> COM object; the wrapper takes over the reference.</param>
	/// <param name="owner">The wrapper that adopts sessions that this session creates, or <see langword="null"/>.</param>
	internal SapGuiSession(SapGuiContext context, object session, SapGuiComObject? owner)
		: base(context, session)
	{
		_owner = owner;
	}

	/// <inheritdoc />
	public string Id
	{
		get
		{
			ThrowIfDisposed();
			return Context.Dispatcher.GetString(ComObject, SapGuiMembers.ID);
		}
	}

	/// <inheritdoc />
	public SapGuiSessionInfo Info
	{
		get
		{
			ThrowIfDisposed();
			IComDispatcher dispatcher = Context.Dispatcher;
			object info = dispatcher.GetProperty(ComObject, SapGuiMembers.INFO) ?? throw new SapGuiException("The session reports no information.") { MemberName = SapGuiMembers.INFO };
			try
			{
				return new SapGuiSessionInfo
				{
					SystemName = dispatcher.GetString(info, SapGuiMembers.SYSTEM_NAME),
					Client = dispatcher.GetString(info, SapGuiMembers.CLIENT),
					User = dispatcher.GetString(info, SapGuiMembers.USER),
					Language = dispatcher.GetString(info, SapGuiMembers.LANGUAGE),
					Transaction = dispatcher.GetString(info, SapGuiMembers.TRANSACTION),
					Program = dispatcher.GetString(info, SapGuiMembers.PROGRAM),
					ScreenNumber = dispatcher.GetInt32(info, SapGuiMembers.SCREEN_NUMBER),
					SessionNumber = dispatcher.GetInt32(info, SapGuiMembers.SESSION_NUMBER),
				};
			}
			finally
			{
				dispatcher.Release(info);
			}
		}
	}

	/// <inheritdoc />
	public bool IsBusy
	{
		get
		{
			ThrowIfDisposed();
			return Context.Dispatcher.GetBoolean(ComObject, SapGuiMembers.BUSY);
		}
	}

	/// <inheritdoc />
	public SapGuiStatusMessage StatusBar
	{
		get
		{
			ThrowIfDisposed();
			IComDispatcher dispatcher = Context.Dispatcher;
			object? bar = dispatcher.Invoke(ComObject, SapGuiMembers.FIND_BY_ID, STATUS_BAR_ID, false);
			if (bar is null)
			{
				return ReadStatusMessage(dispatcher, null);
			}

			try
			{
				return ReadStatusMessage(dispatcher, bar);
			}
			finally
			{
				dispatcher.Release(bar);
			}
		}
	}

	/// <inheritdoc />
	public ISapGuiWindow MainWindow => FindById<ISapGuiWindow>(MAIN_WINDOW_ID);

	/// <inheritdoc />
	public ISapGuiWindow ActiveWindow
	{
		get
		{
			ThrowIfDisposed();
			object window = Context.Dispatcher.GetProperty(ComObject, SapGuiMembers.ACTIVE_WINDOW) ?? throw new SapGuiException("The session has no active window.") { MemberName = SapGuiMembers.ACTIVE_WINDOW };
			Track(window);
			return Wrap(window) as ISapGuiWindow ?? throw new SapGuiException("The active window of the session is not a window component.");
		}
	}

	/// <inheritdoc />
	public void WaitReady(TimeSpan? timeout = null, CancellationToken cancellationToken = default)
	{
		ThrowIfDisposed();
		Context.Waiter.Until(() => !IsBusy, timeout, "the session to become ready", cancellationToken);
	}

	/// <inheritdoc />
	public void StartTransaction(string transactionCode)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(transactionCode);
		ThrowIfDisposed();

		string code = NormalizeTransactionCode(transactionCode);
		SapGuiLog.TransactionStarted(Context.Logger, code);
		Context.Dispatcher.Invoke(ComObject, SapGuiMembers.START_TRANSACTION, code);
		WaitReady();
	}

	/// <inheritdoc />
	public void EndTransaction()
	{
		ThrowIfDisposed();
		SapGuiLog.TransactionEnded(Context.Logger);
		Context.Dispatcher.Invoke(ComObject, SapGuiMembers.END_TRANSACTION);
		WaitReady();
	}

	/// <inheritdoc />
	public void SendCommand(string command)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(command);
		ThrowIfDisposed();

		SapGuiLog.CommandSent(Context.Logger);
		Context.Dispatcher.Invoke(ComObject, SapGuiMembers.SEND_COMMAND, command);
		WaitReady();
	}

	/// <inheritdoc />
	public void SendVKey(SapGuiVKey key)
	{
		ThrowIfDisposed();

		object window = Context.Dispatcher.GetProperty(ComObject, SapGuiMembers.ACTIVE_WINDOW) ?? throw new SapGuiException("The session has no active window.") { MemberName = SapGuiMembers.ACTIVE_WINDOW };
		try
		{
			SapGuiWindow.SendKey(this, window, key);
		}
		finally
		{
			Context.Dispatcher.Release(window);
		}
	}

	/// <inheritdoc />
	public void PressEnter() => SendVKey(SapGuiVKey.Enter);

	/// <inheritdoc />
	public void PressBack() => SendVKey(SapGuiVKey.F3);

	/// <inheritdoc />
	public void PressExecute() => SendVKey(SapGuiVKey.F8);

	/// <inheritdoc />
	public void PressSave() => SendVKey(SapGuiVKey.CtrlS);

	/// <inheritdoc />
	public void PressCancel() => SendVKey(SapGuiVKey.F12);

	/// <inheritdoc />
	public void ThrowIfStatusError()
	{
		SapGuiStatusMessage status = StatusBar;
		if (status.IsError)
		{
			throw new SapGuiStatusMessageException(string.Create(CultureInfo.InvariantCulture, $"SAP reported a {status.Type} message {status.MessageId} {status.MessageNumber}: {status.Text}"))
			{
				StatusMessage = status,
			};
		}
	}

	/// <inheritdoc />
	public ISapGuiComponent FindById(string id)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ThrowIfDisposed();

		return Wrap(Acquire(id));
	}

	/// <inheritdoc />
	public T FindById<T>(string id)
		where T : class, ISapGuiComponent
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ThrowIfDisposed();

		object com = Acquire(id);
		ISapGuiComponent component = Wrap(com);
		if (component is T typed)
		{
			return typed;
		}

		ReleaseTracked(com);
		throw new SapGuiComponentTypeMismatchException(string.Create(CultureInfo.InvariantCulture, $"Component '{id}' is a {component.ComponentType}, not a {typeof(T).Name}."))
		{
			ComponentId = id,
			ExpectedType = typeof(T),
			ActualType = component.ComponentType,
		};
	}

	/// <inheritdoc />
	public bool TryFindById<T>(string id, [NotNullWhen(true)] out T? component)
		where T : class, ISapGuiComponent
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ThrowIfDisposed();

		object? com = TryAcquire(id);
		if (com is not null)
		{
			if (Wrap(com) is T typed)
			{
				component = typed;
				return true;
			}

			ReleaseTracked(com);
		}

		component = null;
		return false;
	}

	/// <inheritdoc />
	public T WaitForComponent<T>(string id, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
		where T : class, ISapGuiComponent
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ThrowIfDisposed();

		return Context.Waiter.For(() => TryFindById(id, out T? component) ? component : null, timeout, $"component '{id}' to exist", cancellationToken);
	}

	/// <inheritdoc />
	public void WaitUntilGone(string id, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ThrowIfDisposed();

		Context.Waiter.Until(
			() =>
			{
				object? com = TryAcquire(id);
				if (com is null)
				{
					return true;
				}

				ReleaseTracked(com);
				return false;
			},
			timeout,
			$"component '{id}' to disappear",
			cancellationToken);
	}

	/// <inheritdoc />
	public T FindByLabel<T>(string label)
		where T : class, ISapGuiComponent
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(label);
		ThrowIfDisposed();

		IComDispatcher dispatcher = Context.Dispatcher;
		object userArea = Acquire(USER_AREA_ID);
		foreach (string typeName in SapGuiComponentFactory.GetLabelLookupTypeNames(typeof(T)))
		{
			object? com;
			try
			{
				com = dispatcher.Invoke(userArea, SapGuiMembers.FIND_BY_LABEL, label, typeName);
			}
			catch (SapGuiException ex) when (ComHResults.IsComponentNotFound(ex))
			{
				continue;
			}

			if (com is null)
			{
				continue;
			}

			Track(com);
			if (Wrap(com) is T typed)
			{
				return typed;
			}

			ReleaseTracked(com);
		}

		throw new SapGuiComponentNotFoundException($"No {typeof(T).Name} with the label '{label}' was found.") { ComponentId = USER_AREA_ID };
	}

	/// <inheritdoc />
	public ISapGuiPopup? GetPopup()
	{
		ThrowIfDisposed();

		object? window = Context.Dispatcher.GetProperty(ComObject, SapGuiMembers.ACTIVE_WINDOW);
		if (window is null)
		{
			return null;
		}

		SapGuiComponentType type = SapGuiComponentFactory.ReadType(Context.Dispatcher, window);
		if (type is SapGuiComponentType.ModalWindow or SapGuiComponentType.MessageWindow)
		{
			Track(window);
			SapGuiLog.PopupOpen(Context.Logger, type);
			return Wrap(window) as ISapGuiPopup;
		}

		Context.Dispatcher.Release(window);
		return null;
	}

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
			dispatcher.Invoke(ComObject, SapGuiMembers.CREATE_SESSION);

			object created = Context.Waiter.For(() => FindNewSession(connection, knownIds), timeout, "the new session to appear");
			SapGuiSession session = new(Context, created, _owner);
			_owner?.Adopt(session);

			session.WaitReady(timeout);
			return session;
		}
		finally
		{
			dispatcher.Release(connection);
		}
	}

	/// <inheritdoc />
	public void Logon(SapGuiLogonRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);
		ThrowIfDisposed();

		SapGuiLog.LogonStarted(Context.Logger);
		try
		{
			FindById<ISapGuiTextField>(LOGON_CLIENT_ID).Text = request.Client;
			FindById<ISapGuiTextField>(LOGON_USER_ID).Text = request.User;
			FindById<ISapGuiTextField>(LOGON_PASSWORD_ID).Text = request.Password;
			if (!string.IsNullOrEmpty(request.Language))
			{
				FindById<ISapGuiTextField>(LOGON_LANGUAGE_ID).Text = request.Language;
			}
		}
		catch (SapGuiComponentNotFoundException ex)
		{
			throw new SapGuiLogonException("The logon screen is not displayed.", ex);
		}

		PressEnter();
		AnswerMultipleLogonDialog(request.MultipleLogon);

		SapGuiStatusMessage status = StatusBar;
		if (status.IsError)
		{
			throw new SapGuiLogonException($"Logon failed: {status.Text}") { StatusMessage = status };
		}
	}

	/// <inheritdoc />
	public string GetObjectTree(string id = MAIN_WINDOW_ID)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ThrowIfDisposed();

		return Convert.ToString(Context.Dispatcher.Invoke(ComObject, SapGuiMembers.GET_OBJECT_TREE, id), CultureInfo.InvariantCulture) ?? string.Empty;
	}

	/// <inheritdoc />
	public void ReleaseComponents()
	{
		ThrowIfDisposed();
		ReleaseAllTracked();
	}

	/// <summary>
	/// Removes a leading <c>/n</c> or <c>/N</c> from a transaction code.
	/// </summary>
	/// <param name="transactionCode">The code as the caller wrote it.</param>
	/// <returns>The bare transaction code.</returns>
	/// <exception cref="ArgumentException">The code is empty after the prefix is removed.</exception>
	internal static string NormalizeTransactionCode(string transactionCode)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(transactionCode);

		string code = transactionCode.Trim();
		if (code.StartsWith("/n", StringComparison.OrdinalIgnoreCase))
		{
			code = code[2..].Trim();
		}

		ArgumentException.ThrowIfNullOrEmpty(code, nameof(transactionCode));
		return code;
	}

	/// <summary>
	/// Registers a component COM object so that the session releases it.
	/// </summary>
	/// <param name="comObject">The COM object.</param>
	internal void Track(object comObject) => _tracked.Add(comObject);

	/// <summary>
	/// Releases a tracked component COM object early.
	/// </summary>
	/// <param name="comObject">The COM object.</param>
	internal void ReleaseTracked(object comObject)
	{
		if (_tracked.Remove(comObject))
		{
			Context.Dispatcher.Release(comObject);
		}
	}

	/// <summary>
	/// Wraps a tracked component COM object in the wrapper that its type maps to.
	/// </summary>
	/// <param name="comObject">The COM object.</param>
	/// <returns>The wrapper.</returns>
	internal ISapGuiComponent Wrap(object comObject) => SapGuiComponentFactory.Create(this, comObject);

	/// <inheritdoc />
	protected override void OnDisposing() => ReleaseAllTracked();

	private static SapGuiStatusMessage ReadStatusMessage(IComDispatcher dispatcher, object? bar)
	{
		if (bar is null)
		{
			return new SapGuiStatusMessage
			{
				Type = SapGuiMessageType.None,
				Text = string.Empty,
				MessageId = string.Empty,
				MessageNumber = string.Empty,
				Parameters = [],
				IsPopup = false,
			};
		}

		List<string> parameters = [];
		for (int index = 0; index < MAX_MESSAGE_PARAMETERS; index++)
		{
			try
			{
				parameters.Add(dispatcher.GetString(bar, SapGuiMembers.MESSAGE_PARAMETER, index));
			}
			catch (SapGuiException)
			{
				break;
			}
		}

		while (parameters.Count > 0 && parameters[^1].Length == 0)
		{
			parameters.RemoveAt(parameters.Count - 1);
		}

		return new SapGuiStatusMessage
		{
			Type = MapMessageType(dispatcher.GetString(bar, SapGuiMembers.MESSAGE_TYPE)),
			Text = dispatcher.GetString(bar, SapGuiMembers.TEXT),
			MessageId = dispatcher.GetString(bar, SapGuiMembers.MESSAGE_ID),
			MessageNumber = dispatcher.GetString(bar, SapGuiMembers.MESSAGE_NUMBER),
			Parameters = parameters,
			IsPopup = dispatcher.GetBoolean(bar, SapGuiMembers.MESSAGE_AS_POPUP),
		};
	}

	private static SapGuiMessageType MapMessageType(string messageType) => messageType.Trim().ToUpperInvariant() switch
	{
		"S" => SapGuiMessageType.Success,
		"W" => SapGuiMessageType.Warning,
		"E" => SapGuiMessageType.Error,
		"I" => SapGuiMessageType.Information,
		"A" => SapGuiMessageType.Abort,
		_ => SapGuiMessageType.None,
	};

	private object? TryAcquire(string id)
	{
		SapGuiLog.ComponentLookup(Context.Logger, id);
		object? com = Context.Dispatcher.Invoke(ComObject, SapGuiMembers.FIND_BY_ID, id, false);
		if (com is not null)
		{
			Track(com);
		}

		return com;
	}

	private object Acquire(string id) => TryAcquire(id) ?? throw new SapGuiComponentNotFoundException($"No component with the ID '{id}' exists.") { ComponentId = id };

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

	private void AnswerMultipleLogonDialog(SapGuiMultipleLogonAction action)
	{
		if (!TryFindById(MULTI_LOGON_CONTINUE_ID, out ISapGuiRadioButton? _))
		{
			return;
		}

		SapGuiLog.MultipleLogonAnswered(Context.Logger, action);
		string optionId = action switch
		{
			SapGuiMultipleLogonAction.EndOtherLogons => MULTI_LOGON_END_OTHERS_ID,
			SapGuiMultipleLogonAction.ContinueWithoutEnding => MULTI_LOGON_CONTINUE_ID,
			_ => MULTI_LOGON_TERMINATE_ID,
		};
		FindById<ISapGuiRadioButton>(optionId).Select();
		PressEnter();

		if (action == SapGuiMultipleLogonAction.Fail)
		{
			throw new SapGuiLogonException("Logon stopped because the user is already logged on to the system.");
		}
	}

	private void ReleaseAllTracked()
	{
		Context.Dispatcher.ReleaseAll(_tracked);
		_tracked.Clear();
	}
}
