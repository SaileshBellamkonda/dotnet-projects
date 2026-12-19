// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices.ComTypes;

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Walks the Running Object Table through the ole32 P/Invokes of <c>WinNative</c> and wraps the pointers it finds.
/// </summary>
/// <remarks>
/// <para>
/// The ROT, the bind context, the enumerator, and the monikers are released with <see cref="Marshal.ReleaseComObject(object)"/>, never with a final release: the runtime shares
/// one wrapper per COM identity, and the ROT is a process-wide singleton, so a final release on one thread would invalidate the wrapper that a concurrent lookup is using. The
/// object that the lookup returns is shared in the same way, and the caller releases it with <see cref="Marshal.ReleaseComObject(object)"/>. The ROT is per logon session: the
/// process must run in the interactive user's session.
/// </para>
/// </remarks>
internal sealed class SapGuiRotAccessor : ISapGuiRotAccessor
{
	private const int RESULT_OK = 0;

	/// <inheritdoc />
	public object? TryGetObject(string displayName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(displayName);

		IRunningObjectTable? table = null;
		IBindCtx? bindContext = null;
		IEnumMoniker? enumerator = null;
		try
		{
			table = (IRunningObjectTable)WrapAndRelease(WinNativeMethods.GetRunningObjectTable(0, out nint tablePointer), tablePointer);
			bindContext = (IBindCtx)WrapAndRelease(WinNativeMethods.CreateBindCtx(0, out nint bindContextPointer), bindContextPointer);
			table.EnumRunning(out enumerator);

			return FindRunningObject(table, bindContext, enumerator, displayName);
		}
		finally
		{
			ReleasePlumbing(enumerator);
			ReleasePlumbing(bindContext);
			ReleasePlumbing(table);
		}
	}

	/// <summary>
	/// Returns the first running object of the enumeration that has the display name.
	/// </summary>
	/// <param name="table">The Running Object Table that holds the objects.</param>
	/// <param name="bindContext">The bind context for reading the display names.</param>
	/// <param name="enumerator">The monikers of the table.</param>
	/// <param name="displayName">The display name to match.</param>
	/// <returns>The object, which the caller releases, or <see langword="null"/> when no entry has that name.</returns>
	internal static object? FindRunningObject(IRunningObjectTable table, IBindCtx bindContext, IEnumMoniker enumerator, string displayName)
	{
		IMoniker[] monikers = new IMoniker[1];
		while (enumerator.Next(1, monikers, IntPtr.Zero) == RESULT_OK)
		{
			IMoniker moniker = monikers[0];
			try
			{
				moniker.GetDisplayName(bindContext, null!, out string name);
				if (string.Equals(name.TrimStart('!'), displayName, StringComparison.OrdinalIgnoreCase) && table.GetObject(moniker, out object running) == RESULT_OK)
				{
					return running;
				}
			}
			catch (COMException)
			{
				// A stale entry, such as one of a process that ended without revoking it, must not hide the entries after it.
			}
			finally
			{
				// A moniker of the real table is a COM wrapper; a managed stand-in has no reference to release.
				if (Marshal.IsComObject(moniker))
				{
					Marshal.ReleaseComObject(moniker);
				}
			}
		}

		return null;
	}

	private static object WrapAndRelease(int hresult, nint pointer)
	{
		Marshal.ThrowExceptionForHR(hresult, new IntPtr(-1));
		try
		{
			return Marshal.GetObjectForIUnknown(pointer);
		}
		finally
		{
			Marshal.Release(pointer);
		}
	}

	private static void ReleasePlumbing(object? comObject)
	{
		if (comObject is not null)
		{
			Marshal.ReleaseComObject(comObject);
		}
	}
}
