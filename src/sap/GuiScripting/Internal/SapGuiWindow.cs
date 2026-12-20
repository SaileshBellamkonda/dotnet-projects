// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The late-bound <see cref="ISapGuiWindow"/> for frame and main windows, and the base of the popup wrapper.
/// </summary>
internal class SapGuiWindow : SapGuiComponent, ISapGuiWindow
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SapGuiWindow"/> class.
	/// </summary>
	/// <param name="session">The session that tracks the COM object.</param>
	/// <param name="comObject">The component COM object.</param>
	/// <param name="componentType">The component type that SAP GUI reported.</param>
	internal SapGuiWindow(SapGuiSession session, object comObject, SapGuiComponentType componentType)
		: base(session, comObject, componentType)
	{
	}

	/// <inheritdoc />
	public string Title => Dispatcher.GetString(ComObject, SapGuiMembers.TEXT);

	/// <inheritdoc />
	public void SendVKey(SapGuiVKey key) => SendKey(Session, ComObject, key);

	/// <inheritdoc />
	public bool IsVKeyAllowed(SapGuiVKey key) => IsKeyAllowed(Dispatcher, ComObject, key);

	/// <inheritdoc />
	public void Maximize() => Dispatcher.Invoke(ComObject, SapGuiMembers.MAXIMIZE);

	/// <inheritdoc />
	public bool IsIconified => Dispatcher.GetBoolean(ComObject, SapGuiMembers.ICONIC);

	/// <inheritdoc />
	public void Iconify() => Dispatcher.Invoke(ComObject, SapGuiMembers.ICONIFY);

	/// <inheritdoc />
	public void Restore() => Dispatcher.Invoke(ComObject, SapGuiMembers.RESTORE);

	/// <inheritdoc />
	public void Close() => Dispatcher.Invoke(ComObject, SapGuiMembers.CLOSE);

	/// <inheritdoc />
	public byte[] HardCopy(SapGuiImageFormat format = SapGuiImageFormat.Png)
	{
		if (!Enum.IsDefined(format))
		{
			throw new ArgumentOutOfRangeException(nameof(format), format, "The image format is not defined.");
		}

		// A minimized window renders as a blank image.
		bool iconified = IsIconified;
		if (iconified)
		{
			Restore();
		}

		try
		{
			return Dispatcher.Invoke(ComObject, SapGuiMembers.HARD_COPY_TO_MEMORY, (int)format) switch
			{
				byte[] bytes => bytes,
				Array array => [.. array.Cast<object>().Select(static item => Convert.ToByte(item, CultureInfo.InvariantCulture))],
				_ => throw Session.Failed(new SapGuiException("SAP GUI returned no image data.") { MemberName = SapGuiMembers.HARD_COPY_TO_MEMORY }),
			};
		}
		finally
		{
			if (iconified)
			{
				Iconify();
			}
		}
	}

	/// <summary>
	/// Sends a virtual key to a window after it checks that the screen allows the key.
	/// </summary>
	/// <param name="session">The session that the window belongs to.</param>
	/// <param name="window">The window COM object.</param>
	/// <param name="key">The key to send.</param>
	/// <exception cref="SapGuiException">The active screen does not allow the key.</exception>
	internal static void SendKey(SapGuiSession session, object window, SapGuiVKey key)
	{
		IComDispatcher dispatcher = session.Dispatcher;
		if (!IsKeyAllowed(dispatcher, window, key))
		{
			throw session.Failed(new SapGuiException($"The virtual key {key} is not allowed on the active screen.") { MemberName = SapGuiMembers.SEND_V_KEY });
		}

		dispatcher.Invoke(window, SapGuiMembers.SEND_V_KEY, (int)key);
		session.WaitReady();
	}

	/// <summary>
	/// Determines whether a window currently allows a virtual key.
	/// </summary>
	/// <param name="dispatcher">The dispatcher.</param>
	/// <param name="window">The window COM object.</param>
	/// <param name="key">The key to test.</param>
	/// <returns><see langword="true"/> when the key is allowed; otherwise, <see langword="false"/>.</returns>
	internal static bool IsKeyAllowed(IComDispatcher dispatcher, object window, SapGuiVKey key)
	{
		object? allowed = dispatcher.Invoke(window, SapGuiMembers.IS_V_KEY_ALLOWED, (int)key);
		return allowed is not null && Convert.ToBoolean(allowed, CultureInfo.InvariantCulture);
	}
}
