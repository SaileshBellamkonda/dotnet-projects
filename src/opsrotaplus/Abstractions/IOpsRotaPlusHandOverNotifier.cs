// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>Tells people about a change of who is on call.</summary>
public interface IOpsRotaPlusHandOverNotifier
{
	/// <summary>Sees to it that the people of a notice are told. Asking again for the same override does nothing.</summary>
	/// <param name="notice">The override and whom to tell.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the notice is accepted, which is before anything is sent.</returns>
	Task NotifyAsync(HandOverNotice notice, CancellationToken cancellationToken = default);
}
