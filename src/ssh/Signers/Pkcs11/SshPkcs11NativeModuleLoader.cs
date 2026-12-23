// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace GoldBull.Ssh.Signers.Pkcs11;

/// <summary>
/// The loader used unless another is set. It loads the native library of the path and calls its PKCS#11 functions,
/// without any package.
/// </summary>
/// <remarks>
/// <para>
/// A module runs in this process with all its rights, so the path has to be a full one: a bare name would be looked
/// for in the places the system searches.
/// </para>
/// <para>
/// A module is initialized once in a process and finalized by whoever did it. Signers that use the same module should
/// share one loader, so that disposing one signer does not finalize the module under another.
/// </para>
/// <para>
/// Specification: <see href="https://docs.oasis-open.org/pkcs11/pkcs11-base/v2.40/pkcs11-base-v2.40.html">OASIS PKCS#11
/// Base v2.40</see>, sections 2 and 5.4: a library is entered through <c>C_GetFunctionList</c> and started with
/// <c>C_Initialize</c>.
/// </para>
/// </remarks>
public sealed class SshPkcs11NativeModuleLoader : ISshPkcs11ModuleLoader
{
	private readonly Lock _gate = new();
	private readonly Dictionary<string, SshPkcs11Library> _loaded = new(StringComparer.Ordinal);

	/// <summary>Gets a value indicating whether the module's structures have no padding between their members.</summary>
	/// <value>
	/// The default is <see langword="true"/> on Windows and <see langword="false"/> elsewhere, as modules are usually
	/// built. The specification asks for packing on every platform; set it for a module that does that.
	/// </value>
	public bool PackedStructures { get; init; } = OperatingSystem.IsWindows();

	/// <inheritdoc />
	public ISshPkcs11Module Load(string modulePath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(modulePath);

		if (!Path.IsPathFullyQualified(modulePath) || !File.Exists(modulePath))
		{
			throw Unavailable(modulePath, "is not the full path of a file");
		}

		lock (_gate)
		{
			if (_loaded.TryGetValue(modulePath, out SshPkcs11Library? library) && library.TryHold())
			{
				return new SshPkcs11NativeModule(library);
			}

			library = Open(modulePath);
			_loaded[modulePath] = library;

			return new SshPkcs11NativeModule(library);
		}
	}

	private static SshKeyException Unavailable(string modulePath, string why, Exception? cause = null) =>
		new($"The PKCS#11 module '{modulePath}' {why}.", cause) { Failure = SshKeyFailure.DeviceUnavailable };

	[SuppressMessage("Maintainability", "CA1508:Avoid dead conditional code", Justification = "The module writes the address through the pointer, which the analyzer does not follow.")]
	private unsafe SshPkcs11Library Open(string modulePath)
	{
		nint handle;

		try
		{
			handle = NativeLibrary.Load(modulePath);
		}
		catch (Exception exception) when (exception is DllNotFoundException or BadImageFormatException)
		{
			throw Unavailable(modulePath, "cannot be loaded as a library", exception);
		}

		try
		{
			if (!NativeLibrary.TryGetExport(handle, "C_GetFunctionList", out nint entry))
			{
				throw Unavailable(modulePath, "has no C_GetFunctionList, so it is not a PKCS#11 module");
			}

			nint functions = 0;
			CULong result = ((delegate* unmanaged[Cdecl]<nint*, CULong>)entry)(&functions);

			if (result.Value != 0 || functions == 0)
			{
				throw Unavailable(modulePath, $"gave no function list, with PKCS#11 error 0x{(ulong)result.Value:X8}");
			}

			return new SshPkcs11Library(functions, PackedStructures, _gate, () => NativeLibrary.Free(handle));
		}
		catch (SshKeyException exception)
		{
			NativeLibrary.Free(handle);

			throw exception.Failure == SshKeyFailure.DeviceUnavailable ? exception : Unavailable(modulePath, "does not initialize", exception);
		}
	}
}
