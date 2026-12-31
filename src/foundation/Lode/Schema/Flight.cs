// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Schema;

/// <summary>
/// One request that is under way, which every caller of the same address and size limit waits for.
/// </summary>
/// <remarks>
/// <para>
/// It is cancelled when the last caller leaves, so no caller can end it for the others.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The source has no timer, and it is cancelled by one caller while the request still uses its token.")]
internal sealed class Flight
{
	private readonly CancellationTokenSource _cancellation = new();

	/// <summary>Gets the token of the request.</summary>
	/// <value>Cancelled by <see cref="Cancel"/>.</value>
	public CancellationToken Token => _cancellation.Token;

	/// <summary>Gets or sets the request.</summary>
	/// <value>Set once, when the flight is made.</value>
	public Task<LodeSchemaResolveResult> Answer { get; set; } = Task.FromResult(LodeSchemaResolveResult.NotFound);

	/// <summary>Gets or sets the number of callers that wait.</summary>
	/// <value>Changed under the lock of the owner.</value>
	public int Waiting { get; set; }

	/// <summary>Ends the request.</summary>
	public void Cancel()
		=> _cancellation.Cancel();
}
