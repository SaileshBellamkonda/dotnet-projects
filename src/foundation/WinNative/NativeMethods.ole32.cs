// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.WinNative;

/// <summary>
/// Provides P/Invoke declarations for Windows OLE32.DLL functions.
/// This partial class contains functions for accessing the COM Running Object Table (ROT).
/// </summary>
/// <remarks>
/// <para>
/// The Running Object Table is a per-logon-session registry of COM objects that are currently running.
/// Interface pointers are returned as raw <see cref="nint"/> values; the caller owns the reference and must
/// release it (for example with <see cref="Marshal.Release(nint)"/>) or wrap it with
/// <see cref="Marshal.GetObjectForIUnknown(nint)"/>.
/// </para>
/// <para>
/// Both functions return an HRESULT; a negative value indicates failure.
/// </para>
/// </remarks>
/// <seealso href="https://learn.microsoft.com/windows/win32/api/objidl/nf-objidl-getrunningobjecttable">GetRunningObjectTable</seealso>
/// <seealso href="https://learn.microsoft.com/windows/win32/api/objbase/nf-objbase-createbindctx">CreateBindCtx</seealso>
public static partial class NativeMethods
{
	// Constants
	private const string OLE32 = "ole32.dll";

	/// <summary>
	/// Retrieves a pointer to the <c>IRunningObjectTable</c> interface on the local Running Object Table.
	/// </summary>
	/// <param name="reserved">Reserved; must be zero.</param>
	/// <param name="prot">Receives the <c>IRunningObjectTable</c> interface pointer. The caller must release it.</param>
	/// <returns>An HRESULT; <c>S_OK</c> (zero) on success.</returns>
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[LibraryImport(OLE32, EntryPoint = "GetRunningObjectTable")]
	public static partial int GetRunningObjectTable(uint reserved, out nint prot);

	/// <summary>
	/// Returns a pointer to an implementation of <c>IBindCtx</c> (a bind context object).
	/// </summary>
	/// <param name="reserved">Reserved; must be zero.</param>
	/// <param name="ppbc">Receives the <c>IBindCtx</c> interface pointer. The caller must release it.</param>
	/// <returns>An HRESULT; <c>S_OK</c> (zero) on success.</returns>
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[LibraryImport(OLE32, EntryPoint = "CreateBindCtx")]
	public static partial int CreateBindCtx(uint reserved, out nint ppbc);
}
