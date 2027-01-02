// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api.Contracts;

/// <summary>What one call sent. Delivery is at least once.</summary>
public sealed record LogExportResponse
{
	/// <summary>Gets the number of entries a receiver accepted the batch of.</summary>
	/// <value>Rejected ones included.</value>
	public required int Sent { get; init; }

	/// <summary>Gets the batches with rejected entries.</summary>
	/// <value>Empty when none.</value>
	public IReadOnlyList<LogExportRejection> Rejections { get; init; } = [];

	/// <summary>Gets the entries left out because one alone exceeds the batch size.</summary>
	/// <value>Their ids.</value>
	public IReadOnlyList<Guid> TooLarge { get; init; } = [];

	/// <summary>Gets whether entries remain.</summary>
	/// <value><see langword="true"/> after a failure and when a call reached its bounds.</value>
	public required bool More { get; init; }

	/// <summary>Gets where to go on when <see cref="More"/>.</summary>
	/// <value><see langword="null"/> to start from the beginning again, or when nothing remains.</value>
	public string? Cursor { get; init; }

	/// <summary>Gets why the run stopped early.</summary>
	/// <value><see langword="null"/> when it did not.</value>
	public string? Failure { get; init; }
}
