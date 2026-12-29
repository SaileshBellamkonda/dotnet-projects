// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Signers.Pkcs11.Doubles;

namespace GoldBull.Ssh.Signers.Pkcs11;

// Other signers, and other components of the process, can be using a module, and none of them can be seen from here. So
// disposing a module or a session never finalizes. These cases run SshPkcs11Library over a function list in memory: the
// loading of a real library and what a real module does with a login need a module, which is not installed here.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class Pkcs11SharedModuleTests : IDisposable
{
	private readonly FunctionListDouble _module = new();

	[Fact]
	[Trait("Case", "TC-SIGNER-031")]
	public void Module_IsNotFinalized_WhenWhatUsedItIsDisposed()
	{
		SshPkcs11NativeModule first = Module();
		SshPkcs11NativeModule second = Module();

		first.Dispose();
		second.Dispose();

		Assert.Equal(0, FunctionListDouble.Finalizations);
		Assert.True(FunctionListDouble.Initialized);
	}

	[Fact]
	[Trait("Case", "TC-SIGNER-031")]
	public void Module_SomeoneElseInitialized_IsUsed()
	{
		FunctionListDouble.Initialized = true;

		Module().Dispose();

		Assert.Equal(0, FunctionListDouble.Finalizations);
	}

	[Fact]
	[Trait("Case", "TC-SIGNER-029")]
	public void DisposedSession_IsClosedOnce()
	{
		SshPkcs11NativeSession session = new(Library(), 7);

		session.Dispose();
		session.Dispose();

		Assert.Equal([7UL], FunctionListDouble.Closed);
	}

	public void Dispose() => _module.Dispose();

	private SshPkcs11Library Library() => new(_module.Functions, packed: false);

	private SshPkcs11NativeModule Module() => new(Library());
}
