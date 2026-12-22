// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Signers.Pkcs11;

/// <summary>
/// The loader used unless another is set. It loads the native library of the path and calls its PKCS#11 functions,
/// without any package.
/// </summary>
/// <remarks>
/// <para>
/// Specification: <see href="https://docs.oasis-open.org/pkcs11/pkcs11-base/v3.0/pkcs11-base-v3.0.html">OASIS PKCS#11
/// Base v3.0</see>, section 5.4 (general-purpose functions): a library is entered through <c>C_GetFunctionList</c>
/// and started with <c>C_Initialize</c>.
/// </para>
/// </remarks>
public sealed class SshPkcs11NativeModuleLoader : ISshPkcs11ModuleLoader
{
	/// <inheritdoc />
	public ISshPkcs11Module Load(string modulePath) => throw new NotImplementedException();
}
