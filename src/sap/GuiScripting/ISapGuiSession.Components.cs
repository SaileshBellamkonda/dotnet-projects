// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

public partial interface ISapGuiSession : IDisposable
{
	/// <summary>
	/// Finds a component by ID.
	/// </summary>
	/// <param name="id">The component ID relative to the session, for example <c>wnd[0]/usr/txtRSYST-BNAME</c>.</param>
	/// <returns>The component, wrapped in the most specific interface that its type maps to; <see cref="ISapGuiComponent"/> for an unrecognized type.</returns>
	/// <remarks>
	/// <para>
	/// A missing component raises a <see cref="SapGuiComponentNotFoundException"/>.
	/// </para>
	/// </remarks>
	ISapGuiComponent FindById(string id);

	/// <summary>
	/// Finds a component by ID as a typed wrapper.
	/// </summary>
	/// <typeparam name="T">The typed interface to return, for example <see cref="ISapGuiTextField"/>.</typeparam>
	/// <param name="id">The component ID relative to the session.</param>
	/// <returns>The component as <typeparamref name="T"/>.</returns>
	/// <remarks>
	/// <para>
	/// A missing component raises a <see cref="SapGuiComponentNotFoundException"/>; a component of another type raises a <see cref="SapGuiComponentTypeMismatchException"/>.
	/// </para>
	/// </remarks>
	T FindById<T>(string id)
		where T : class, ISapGuiComponent;

	/// <summary>
	/// Finds a component by ID as a typed wrapper without raising when it is missing.
	/// </summary>
	/// <typeparam name="T">The typed interface to return.</typeparam>
	/// <param name="id">The component ID relative to the session.</param>
	/// <param name="component">When the method returns <see langword="true"/>, the component; otherwise, <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the component exists and is a <typeparamref name="T"/>; otherwise, <see langword="false"/>.</returns>
	bool TryFindById<T>(string id, [NotNullWhen(true)] out T? component)
		where T : class, ISapGuiComponent;

	/// <summary>
	/// Waits until a component of a given type exists and returns it.
	/// </summary>
	/// <typeparam name="T">The typed interface to return.</typeparam>
	/// <param name="id">The component ID relative to the session.</param>
	/// <param name="timeout">The longest time to wait, or <see langword="null"/> to use <see cref="SapGuiScriptingOptions.DefaultTimeout"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting.</param>
	/// <returns>The component as <typeparamref name="T"/>.</returns>
	/// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>
	/// <para>
	/// The wait raises a <see cref="SapGuiTimeoutException"/> when the timeout elapses.
	/// </para>
	/// </remarks>
	T WaitForComponent<T>(string id, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
		where T : class, ISapGuiComponent;

	/// <summary>
	/// Waits until a component no longer exists.
	/// </summary>
	/// <param name="id">The component ID relative to the session.</param>
	/// <param name="timeout">The longest time to wait, or <see langword="null"/> to use <see cref="SapGuiScriptingOptions.DefaultTimeout"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting.</param>
	/// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>
	/// <para>
	/// The wait raises a <see cref="SapGuiTimeoutException"/> when the timeout elapses.
	/// </para>
	/// </remarks>
	void WaitUntilGone(string id, TimeSpan? timeout = null, CancellationToken cancellationToken = default);

	/// <summary>
	/// Finds a component in the user area of the main window by the text of its label.
	/// </summary>
	/// <typeparam name="T">The typed interface of the component to return.</typeparam>
	/// <param name="label">The label text, in the logon language.</param>
	/// <returns>The component as <typeparamref name="T"/>.</returns>
	/// <remarks>
	/// <para>
	/// The component is the one nearest to the right of the label on the same line; a check box or radio button is also found by its own text. The label text is
	/// localized, so the lookup is only as stable as the logon language. Prefer <see cref="FindById{T}"/> where an ID is available.
	/// </para>
	/// </remarks>
	T FindByLabel<T>(string label)
		where T : class, ISapGuiComponent;

	/// <summary>
	/// Finds every component of a type below a container.
	/// </summary>
	/// <typeparam name="T">The typed interface of the components to return; <see cref="ISapGuiComponent"/> for all of them.</typeparam>
	/// <param name="name">The name that a component must have, such as <c>RSYST-BNAME</c>, compared without regard to case; <see langword="null"/> for any name.</param>
	/// <param name="rootId">The ID of the container to search; the whole main window by default, which includes docked controls such as a grid beside the user area.</param>
	/// <returns>The components, each container before its children; empty when none matches.</returns>
	IReadOnlyList<T> FindAll<T>(string? name = null, string rootId = "wnd[0]")
		where T : class, ISapGuiComponent;

	/// <summary>
	/// Gets the popup that is currently open.
	/// </summary>
	/// <returns>The popup, or <see langword="null"/> when the active window is the main window.</returns>
	/// <remarks>
	/// <para>
	/// A popup is recognized by the type of the active window, never by its title or text.
	/// </para>
	/// </remarks>
	ISapGuiPopup? GetPopup();
}
