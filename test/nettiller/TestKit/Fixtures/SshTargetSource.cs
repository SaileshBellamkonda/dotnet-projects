// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// Where the SSH server of the T2 tests comes from.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "Part of the public surface of the SSH target fixture that xunit injects into public test classes.")]
public enum SshTargetSource
{
	/// <summary>A host the developer supplied with <c>NETTILLER_IT_HOST</c> and friends. Only read-only tests run against it unless <c>NETTILLER_IT_ALLOW_WRITES=1</c>.</summary>
	BringYourOwn = 0,

	/// <summary>A throwaway OpenSSH container started by Testcontainers.</summary>
	Container = 1,
}
