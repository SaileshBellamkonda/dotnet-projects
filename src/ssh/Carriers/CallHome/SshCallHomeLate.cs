// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Carriers.CallHome;

/// <summary>What becomes of a call that was given up: whatever it still makes is closed.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class SshCallHomeLate
{
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Nothing observes this task.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "A call that failed has nothing to close.")]
	public static async Task CloseAsync<T>(Task<T> pending)
		where T : IAsyncDisposable
	{
		try
		{
			T made = await pending.ConfigureAwait(false);
			await made.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception)
		{
			// It failed, as it was told to.
		}
	}
}
