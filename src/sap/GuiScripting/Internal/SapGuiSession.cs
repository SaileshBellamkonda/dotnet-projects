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
internal sealed partial class SapGuiSession : SapGuiComObject, ISapGuiSession
{
	private const string MAIN_WINDOW_ID = "wnd[0]";
	private const string USER_AREA_ID = "wnd[0]/usr";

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

	private void ReleaseAllTracked()
	{
		Context.Dispatcher.ReleaseAll(_tracked);
		_tracked.Clear();
	}
}
