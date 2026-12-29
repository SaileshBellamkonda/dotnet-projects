// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Algorithms.Experimental.Cnsa2;

/// <summary>The options whose check at start reports a platform that cannot run the profile.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The options factory makes it.")]
internal sealed class SshCnsa2Options;

/// <summary>
/// Fails the start where the platform lacks what the profile cannot do without. The profile has nothing to fall back on,
/// so its algorithms are never left out as those of the other verbs of this package are.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container makes it.")]
internal sealed class SshCnsa2Startup(ISshPostQuantumPlatform platform) : IValidateOptions<SshCnsa2Options>
{
	public ValidateOptionsResult Validate(string? name, SshCnsa2Options options)
	{
		string[] missing =
		[
			.. platform.IsMlDsaSupported ? Array.Empty<string>() : ["ML-DSA"],
			.. platform.IsMlKemSupported ? Array.Empty<string>() : ["ML-KEM"],
		];

		return missing.Length == 0
			? ValidateOptionsResult.Success
			: ValidateOptionsResult.Fail($"The CNSA 2.0 profile needs {string.Join(" and ", missing)}, which the platform does not offer.");
	}
}
