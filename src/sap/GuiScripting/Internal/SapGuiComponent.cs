// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The late-bound <see cref="ISapGuiComponent"/> and the base of every typed component wrapper.
/// </summary>
/// <remarks>
/// <para>
/// The wrapper does not own its COM object: the session that handed it out tracks the object and releases it. A wrapper is invalid after
/// <see cref="ISapGuiSession.ReleaseComponents"/> or after the session is disposed.
/// </para>
/// </remarks>
internal class SapGuiComponent : ISapGuiComponent
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SapGuiComponent"/> class.
	/// </summary>
	/// <param name="session">The session that tracks the COM object.</param>
	/// <param name="comObject">The component COM object.</param>
	/// <param name="componentType">The component type that SAP GUI reported.</param>
	internal SapGuiComponent(SapGuiSession session, object comObject, SapGuiComponentType componentType)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(comObject);

		Session = session;
		ComObject = comObject;
		ComponentType = componentType;
	}

	/// <inheritdoc />
	public string Id => Dispatcher.GetString(ComObject, SapGuiMembers.ID);

	/// <inheritdoc />
	public string Name => Dispatcher.GetString(ComObject, SapGuiMembers.NAME);

	/// <inheritdoc />
	public string Type => Dispatcher.GetString(ComObject, SapGuiMembers.TYPE);

	/// <inheritdoc />
	public SapGuiComponentType ComponentType { get; }

	/// <inheritdoc />
	public virtual string Text
	{
		get => Dispatcher.GetString(ComObject, SapGuiMembers.TEXT);
		set => Dispatcher.SetProperty(ComObject, SapGuiMembers.TEXT, value);
	}

	/// <inheritdoc />
	public bool IsChangeable => Dispatcher.GetBoolean(ComObject, SapGuiMembers.CHANGEABLE);

	/// <summary>Gets the wrapped COM object.</summary>
	internal object ComObject { get; private protected set; }

	/// <summary>Gets the session that tracks the COM object.</summary>
	protected SapGuiSession Session { get; }

	/// <summary>Gets the dispatcher of the session, whose failures capture the screen when that is enabled.</summary>
	protected IComDispatcher Dispatcher => Session.Dispatcher;

	/// <summary>Gets the member of a shell control that opens its own context menu.</summary>
	private protected virtual string ContextMenuMember => SapGuiMembers.SHOW_CONTEXT_MENU;

	/// <inheritdoc />
	public void SetFocus() => Dispatcher.Invoke(ComObject, SapGuiMembers.SET_FOCUS);

	/// <inheritdoc />
	public void Highlight(bool enabled) => Dispatcher.Invoke(ComObject, SapGuiMembers.VISUALIZE, enabled);

	/// <inheritdoc />
	public ISapGuiContextMenu ShowContextMenu() => ShowMenu(ContextMenuMember);

	/// <summary>
	/// Calls the member that opens a context menu and reads the menu.
	/// </summary>
	/// <param name="member">The COM member.</param>
	/// <param name="args">Its arguments.</param>
	/// <returns>The open menu.</returns>
	private protected ISapGuiContextMenu ShowMenu(string member, params object?[] args)
	{
		string id = Id;
		Dispatcher.Invoke(ComObject, member, args);
		WaitReady();

		// A shell holds its own menu; the menu of any other control belongs to the user area of its window.
		return SapGuiContextMenu.Read(Session, ComponentType == SapGuiComponentType.Shell ? id : SapGuiContextMenu.UserAreaOf(id));
	}

	/// <summary>
	/// Waits until the session has finished the round-trip that an action started.
	/// </summary>
	protected void WaitReady() => Session.WaitReady();
}
