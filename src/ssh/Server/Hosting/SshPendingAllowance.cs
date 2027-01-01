// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Hosting;

// The allowance of what a client asked for where the custom slot comes later than the judge that allowed it: recorded
// once, and not at all when the slot refuses, so that no allow event precedes the refusal of its request.
// Specification: none (GoldBull design).
internal sealed class SshPendingAllowance(Func<CancellationToken, ValueTask<bool>> record)
{
	private bool _settled;

	/// <summary>Gets an allowance that needs no record.</summary>
	public static SshPendingAllowance Settled => new(static _ => ValueTask.FromResult(true));

	/// <summary>Records the allowance, unless it was recorded or withheld.</summary>
	/// <returns><see langword="false"/> when it cannot be recorded, and so is not allowed.</returns>
	public async ValueTask<bool> RecordAsync(CancellationToken cancellationToken = default)
	{
		if (_settled)
		{
			return true;
		}

		_settled = true;

		return await record(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Leaves the allowance unrecorded, as what was asked for is refused.</summary>
	public void Withhold() => _settled = true;
}
