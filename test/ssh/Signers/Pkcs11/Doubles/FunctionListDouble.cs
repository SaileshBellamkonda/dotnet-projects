// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace GoldBull.Ssh.Signers.Pkcs11.Doubles;

/// <summary>
/// A <c>CK_FUNCTION_LIST</c> in memory that has <c>C_Initialize</c>, <c>C_Finalize</c> and <c>C_CloseSession</c> only. Its state is that of
/// the process, so one is used at a time.
/// </summary>
internal sealed unsafe class FunctionListDouble : IDisposable
{
	private static bool s_initialized;
	private static int s_finalizations;
	private static readonly List<ulong> s_closed = [];

	// The version, which takes the place of a pointer, and then the functions in order.
	private readonly nint* _list = (nint*)NativeMemory.AllocZeroed(15, (nuint)sizeof(nint));

	public FunctionListDouble()
	{
		s_initialized = false;
		s_finalizations = 0;
		s_closed.Clear();
		_list[1] = (nint)(delegate* unmanaged[Cdecl]<void*, CULong>)&Initialize;
		_list[2] = (nint)(delegate* unmanaged[Cdecl]<void*, CULong>)&FinalizeModule;
		_list[14] = (nint)(delegate* unmanaged[Cdecl]<CULong, CULong>)&CloseSession;
	}

	public nint Functions => (nint)_list;

	public static bool Initialized
	{
		get => s_initialized;
		set => s_initialized = value;
	}

	public static int Finalizations => s_finalizations;

	/// <summary>The sessions that were closed.</summary>
	public static IReadOnlyList<ulong> Closed => s_closed;

	public void Dispose() => NativeMemory.Free(_list);

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static CULong CloseSession(CULong session)
	{
		s_closed.Add(session.Value);

		return new CULong(0);
	}

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static CULong Initialize(void* arguments)
	{
		// CKR_CRYPTOKI_ALREADY_INITIALIZED.
		if (s_initialized)
		{
			return new CULong(0x191);
		}

		s_initialized = true;

		return new CULong(0);
	}

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static CULong FinalizeModule(void* reserved)
	{
		s_initialized = false;
		s_finalizations++;

		return new CULong(0);
	}
}
